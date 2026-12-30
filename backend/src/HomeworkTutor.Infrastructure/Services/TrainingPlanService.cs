using System.Text.Json;
using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Analysis;
using HomeworkTutor.Infrastructure.Training;
using Microsoft.Extensions.Options;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Services;

public class TrainingPlanService(
    ISqlSugarClient db,
    IWrongVariantTrainingGenerator variantGenerator,
    ITrainingVariantPrepService variantPrep,
    LocalNumberMorphVariantGenerator localMorph,
    ITrainingPhotoAnswerJudge photoJudge,
    ILocalHomeworkImageStore imageStore,
    IOptions<StorageOptions> storageOptions)
    : ITrainingPlanService
{
    private const int DefaultPlanSize = 5;
    private const byte GeneratedSourceType = 3; // AI 变式
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public async Task<TrainingPlanDto> GenerateAsync(
        long studentId,
        GenerateTrainingPlanRequest request,
        CancellationToken ct)
    {
        var homeworkRows = await db.Queryable<Homework>()
            .Where(h => h.Id == request.HomeworkId && h.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (homeworkRows.Count == 0)
            throw new ArgumentException("Homework not found");

        var homework = homeworkRows[0];

        var existingRows = await db.Queryable<TrainingPlan>()
            .Where(p => p.StudentId == studentId
                        && p.HomeworkId == request.HomeworkId
                        && p.Status < 2)
            .OrderByDescending(p => p.Id)
            .Take(1)
            .ToListAsync(ct);

        if (existingRows.Count > 0)
        {
            if (!request.ForceNew)
                return (await GetByIdAsync(studentId, existingRows[0].Id, ct))!;

            var old = existingRows[0];
            old.Status = 3;
            old.CompletedAt = null;
            await db.Updateable(old)
                .UpdateColumns(x => new { x.Status, x.CompletedAt })
                .ExecuteCommandAsync(ct);
        }

        var questions = await db.Queryable<Question>()
            .Where(q => q.HomeworkId == homework.Id)
            .ToListAsync(ct);

        var studentRows = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Take(1)
            .ToListAsync(ct);
        var grade = studentRows.Count > 0 && studentRows[0].Grade > 0
            ? studentRows[0].Grade
            : (byte)5;

        List<QuestionBankItem> picked;
        List<string> targetLabels;

        // fromWrongs：不传题型 → 按错因覆盖生成变式题
        if (request.QuestionTypes is null)
        {
            (picked, targetLabels) = await GenerateVariantsFromWrongsAsync(
                studentId, questions, grade, homework.Subject, ct);
        }
        else
        {
            var typeNeeds = ResolveTypeNeeds(questions, request.QuestionTypes);
            picked = await PickBankQuestionsAsync(typeNeeds, grade, homework.Subject, DefaultPlanSize, ct);
            if (picked.Count == 0)
                throw new InvalidOperationException(
                    "题库为空，请先导入题库或使用「按错题训练」生成变式题。");
            targetLabels = typeNeeds
                .Select(HomeworkLookupNames.MapQuestionType)
                .Distinct()
                .ToList();
        }

        var baseTitle = string.IsNullOrWhiteSpace(homework.Title) ? homework.Subject : homework.Title.Trim();
        var title = $"{baseTitle} - training";

        var now = AppClock.ChinaNow;
        var plan = new TrainingPlan
        {
            StudentId = studentId,
            HomeworkId = homework.Id,
            Title = title,
            TargetKnowledgePointsJson = JsonSerializer.Serialize(targetLabels),
            QuestionCount = picked.Count,
            CompletedCount = 0,
            Status = 0,
            CreatedAt = now,
        };

        var planId = await db.Insertable(plan).ExecuteReturnIdentityAsync(ct);
        plan.Id = planId;

        var cnTitle = BuildChineseTitle(baseTitle);
        await db.Ado.ExecuteCommandAsync(
            "UPDATE TrainingPlans SET Title=@title WHERE Id=@id",
            new SugarParameter("@title", cnTitle),
            new SugarParameter("@id", planId));

        var items = picked.Select((q, i) => new TrainingPlanItem
        {
            TrainingPlanId = planId,
            QuestionBankId = q.Id,
            SortOrder = i + 1,
        }).ToList();

        await db.Insertable(items).ExecuteCommandAsync(ct);
        return (await GetByIdAsync(studentId, planId, ct))!;
    }

    /// <summary>
    /// 按错因组训练包：优先取预生成/指纹缓存/本地换数，缺口再同步调 LLM。
    /// </summary>
    private async Task<(List<QuestionBankItem> Picked, List<string> Labels)> GenerateVariantsFromWrongsAsync(
        long studentId,
        List<Question> questions,
        byte grade,
        string subject,
        CancellationToken ct)
    {
        var wrongs = questions.Where(q => q.IsCorrect == false).ToList();
        if (wrongs.Count == 0)
            throw new InvalidOperationException("该作业没有错题，无法按错因生成训练。");

        var qIds = wrongs.Select(q => q.Id).ToList();
        var diagnoses = await db.Queryable<Diagnosis>()
            .Where(d => qIds.Contains(d.QuestionId) && d.ErrorType > 0)
            .ToListAsync(ct);
        var diagByQ = diagnoses
            .GroupBy(d => d.QuestionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First());

        var seeds = WrongSeedPlanner.BuildSeeds(questions, diagByQ);
        if (seeds.Count == 0)
            throw new InvalidOperationException("无法从错题构建训练种子。");

        var subjectNorm = string.IsNullOrWhiteSpace(subject) ? "数学" : subject.Trim();
        var (picked, missing) = await variantPrep.TakePreparedAsync(seeds, grade, subjectNorm, ct);

        // 缺口：先本地换数
        var stillNeedLlm = new List<WrongSeedDto>();
        foreach (var seed in missing)
        {
            var local = localMorph.TryMorph(seed);
            if (local is null)
            {
                stillNeedLlm.Add(seed);
                continue;
            }

            picked.Add(await InsertBankVariantAsync(seed, local, grade, subjectNorm, ct));
        }

        if (stillNeedLlm.Count > 0)
        {
            try
            {
                var variants = await variantGenerator.GenerateAsync(grade, subjectNorm, stillNeedLlm, ct, studentId);
                foreach (var v in variants)
                {
                    var seed = stillNeedLlm.First(s => s.SourceIndex == v.SourceIndex);
                    picked.Add(await InsertBankVariantAsync(seed, v, grade, subjectNorm, ct));
                }
            }
            catch (Exception)
            {
                // LLM/软改写已在 generator 内尽量回退；此处仍失败则保留已有题
            }
        }

        if (picked.Count == 0)
            throw new InvalidOperationException("变式题生成失败，请稍后重试。");

        // 按种子顺序输出（能对齐的优先）
        var ordered = new List<QuestionBankItem>();
        var used = new HashSet<long>();
        foreach (var seed in seeds)
        {
            var match = picked.FirstOrDefault(p =>
                !used.Contains(p.Id) && p.SourceQuestionId == seed.QuestionId);
            if (match is null)
                match = picked.FirstOrDefault(p => !used.Contains(p.Id));
            if (match is null) continue;
            used.Add(match.Id);
            ordered.Add(match);
        }

        foreach (var p in picked.Where(p => used.Add(p.Id)))
            ordered.Add(p);

        var labels = seeds.Select(s => s.ErrorTypeName).Distinct().ToList();
        return (ordered, labels);
    }

    private async Task<QuestionBankItem> InsertBankVariantAsync(
        WrongSeedDto seed,
        GeneratedVariantDto v,
        byte grade,
        string subjectNorm,
        CancellationToken ct)
    {
        var now = AppClock.ChinaNow;
        var key = VariantFingerprint.Compute(seed.QuestionType, seed.ErrorType, seed.Stem);
        var item = new QuestionBankItem
        {
            Subject = subjectNorm,
            Grade = grade,
            QuestionType = v.QuestionType,
            Stem = v.Stem.Trim(),
            OptionsJson = v.OptionsJson,
            StandardAnswer = v.StandardAnswer.Trim(),
            AnswerKeyPoints = string.IsNullOrWhiteSpace(v.Explanation)
                ? $"针对错因：{seed.ErrorTypeName}"
                : v.Explanation.Trim(),
            Difficulty = 3,
            SourceType = GeneratedSourceType,
            SourceQuestionId = seed.QuestionId,
            VariantKey = key,
            ReviewStatus = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        item.Id = await db.Insertable(item).ExecuteReturnBigIdentityAsync(ct);
        return item;
    }

    public async Task<TrainingPlanDto?> GetCurrentAsync(long studentId, CancellationToken ct)
    {
        var rows = await db.Queryable<TrainingPlan>()
            .Where(p => p.StudentId == studentId && p.Status < 2)
            .OrderByDescending(p => p.Id)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 ? null : await GetByIdAsync(studentId, rows[0].Id, ct);
    }

    public async Task<TrainingPlanDto?> GetByIdAsync(long studentId, long planId, CancellationToken ct)
    {
        var planRows = await db.Queryable<TrainingPlan>()
            .Where(p => p.Id == planId && p.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (planRows.Count == 0) return null;
        var plan = planRows[0];

        var rows = await db.Queryable<TrainingPlanItem, QuestionBankItem>(
                (i, q) => new JoinQueryInfos(JoinType.Inner, i.QuestionBankId == q.Id))
            .Where((i, q) => i.TrainingPlanId == planId)
            .OrderBy((i, q) => i.SortOrder)
            .Select((i, q) => new
            {
                i.Id,
                i.SortOrder,
                i.IsCorrect,
                i.AnsweredAt,
                i.AnswerImageKeysJson,
                q.QuestionType,
                q.Stem,
                q.OptionsJson,
                q.StandardAnswer,
                q.AnswerKeyPoints,
                q.SourceQuestionId,
            })
            .ToListAsync(ct);

        var sourceIds = rows
            .Where(r => r.SourceQuestionId is > 0)
            .Select(r => r.SourceQuestionId!.Value)
            .Distinct()
            .ToList();
        // 变式题复用原错题裁剪图；磁盘上没有文件时不返回 URL，避免前端 404 空框
        var cropUrlBySource = new Dictionary<long, string>();
        if (sourceIds.Count > 0)
        {
            var sources = await db.Queryable<Question>()
                .Where(q => sourceIds.Contains(q.Id))
                .Select(q => new { q.Id, q.ImageRegionJson })
                .ToListAsync(ct);
            var prefix = storageOptions.Value.PublicUrlPrefix;
            foreach (var s in sources)
            {
                var cropKey = QuestionImageRegion.TryGetCropKey(s.ImageRegionJson);
                if (string.IsNullOrWhiteSpace(cropKey)) continue;
                if (imageStore.ResolveFullPath(cropKey) is null) continue;
                var url = QuestionImageRegion.ToPublicUrl(s.ImageRegionJson, prefix);
                if (!string.IsNullOrWhiteSpace(url))
                    cropUrlBySource[s.Id] = url;
            }
        }

        var items = rows.Select(r =>
        {
            var answered = r.AnsweredAt.HasValue;
            var options = ParseOptions(r.OptionsJson);
            var requiresPhoto = r.QuestionType == 4 && (options is null || options.Count == 0);
            var explanation = answered
                ? (ExtractStoredExplanation(r.AnswerImageKeysJson) ?? r.AnswerKeyPoints)
                : null;
            string? cropUrl = null;
            if (r.SourceQuestionId is > 0)
                cropUrlBySource.TryGetValue(r.SourceQuestionId.Value, out cropUrl);
            var stem = CleanStem(r.Stem);
            // 仅当裁剪图真实存在时去掉【图形】长描述；否则保留文字示意图说明
            if (!string.IsNullOrWhiteSpace(cropUrl))
                stem = StripDiagramTextBlock(stem);
            return new TrainingItemDto(
                r.Id,
                r.SortOrder,
                r.QuestionType,
                HomeworkLookupNames.MapQuestionType(r.QuestionType),
                stem,
                options,
                r.IsCorrect,
                answered,
                answered ? r.StandardAnswer : null,
                explanation,
                requiresPhoto,
                cropUrl);
        }).ToList();

        return MapPlan(plan, items);
    }

    public async Task<TrainingPlanDto?> BatchSubmitAsync(
        long studentId,
        long planId,
        BatchSubmitTrainingRequest request,
        CancellationToken ct)
    {
        var planRows = await db.Queryable<TrainingPlan>()
            .Where(p => p.Id == planId && p.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (planRows.Count == 0) return null;
        var plan = planRows[0];
        if (plan.Status == 2)
            throw new InvalidOperationException("Training plan already completed");
        if (plan.Status == 3)
            throw new InvalidOperationException("Training plan already abandoned");

        var answers = request.Answers ?? [];
        if (answers.Count == 0)
            throw new ArgumentException("请提交全部题目的作答");

        var items = await db.Queryable<TrainingPlanItem>()
            .Where(i => i.TrainingPlanId == planId)
            .ToListAsync(ct);
        if (items.Count == 0)
            throw new InvalidOperationException("训练包无题目");

        var unanswered = items.Where(i => i.AnsweredAt == null).ToList();
        var answerByItem = answers.GroupBy(a => a.ItemId).ToDictionary(g => g.Key, g => g.Last());
        foreach (var item in unanswered)
        {
            if (!answerByItem.ContainsKey(item.Id))
                throw new ArgumentException($"第 {item.SortOrder} 题尚未作答");
        }

        var bankIds = items.Select(i => i.QuestionBankId).Distinct().ToList();
        var banks = await db.Queryable<QuestionBankItem>()
            .Where(q => bankIds.Contains(q.Id))
            .ToListAsync(ct);
        var bankById = banks.ToDictionary(b => b.Id);
        var now = AppClock.ChinaNow;

        foreach (var item in unanswered)
        {
            var ans = answerByItem[item.Id];
            if (!bankById.TryGetValue(item.QuestionBankId, out var bank))
                throw new InvalidOperationException("Bank question not found");

            var options = ParseOptions(bank.OptionsJson);
            var requiresPhoto = bank.QuestionType == 4 && (options is null || options.Count == 0);
            var imageKeys = (ans.ImageKeys ?? [])
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => k.Trim())
                .Distinct(StringComparer.Ordinal)
                .Take(3)
                .ToList();

            bool correct;
            string? explanation = bank.AnswerKeyPoints;
            if (requiresPhoto)
            {
                if (imageKeys.Count == 0)
                    throw new ArgumentException($"第 {item.SortOrder} 题请拍照上传解题步骤");
                var judge = await photoJudge.JudgeAsync(
                    CleanStem(bank.Stem), bank.StandardAnswer, imageKeys, ct, studentId);
                correct = judge.IsCorrect;
                explanation = judge.Explanation;
                item.AnswerImageKeysJson = JsonSerializer.Serialize(new { keys = imageKeys, explanation });
                item.StudentAnswer = ans.Answer?.Trim();
            }
            else
            {
                var text = ans.Answer?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(text))
                    throw new ArgumentException($"第 {item.SortOrder} 题尚未作答");
                correct = AnswersMatch(text, bank.StandardAnswer, bank.OptionsJson);
                item.StudentAnswer = text;
            }

            item.IsCorrect = correct;
            item.AnsweredAt = now;
            await db.Updateable(item)
                .UpdateColumns(x => new
                {
                    x.IsCorrect,
                    x.AnsweredAt,
                    x.StudentAnswer,
                    x.AnswerImageKeysJson
                })
                .ExecuteCommandAsync(ct);
        }

        var completed = await db.Queryable<TrainingPlanItem>()
            .Where(i => i.TrainingPlanId == planId && i.AnsweredAt != null)
            .CountAsync(ct);
        plan.CompletedCount = completed;
        plan.Status = 2;
        plan.CompletedAt = now;
        await db.Updateable(plan)
            .UpdateColumns(x => new { x.CompletedCount, x.Status, x.CompletedAt })
            .ExecuteCommandAsync(ct);

        return await GetByIdAsync(studentId, planId, ct);
    }

    private static string? ExtractStoredExplanation(string? answerImageKeysJson)
    {
        if (string.IsNullOrWhiteSpace(answerImageKeysJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(answerImageKeysJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("explanation", out var exp))
                return exp.GetString();
        }
        catch
        {
            // ignore plain string arrays
        }

        return null;
    }

    public async Task<SubmitTrainingAnswerResponse?> SubmitAsync(
        long studentId,
        long planId,
        SubmitTrainingAnswerRequest request,
        CancellationToken ct)
    {
        var planRows = await db.Queryable<TrainingPlan>()
            .Where(p => p.Id == planId && p.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (planRows.Count == 0) return null;
        var plan = planRows[0];
        if (plan.Status == 2)
            throw new InvalidOperationException("Training plan already completed");
        if (plan.Status == 3)
            throw new InvalidOperationException("Training plan already abandoned");

        var itemRows = await db.Queryable<TrainingPlanItem>()
            .Where(i => i.Id == request.ItemId && i.TrainingPlanId == planId)
            .Take(1)
            .ToListAsync(ct);
        if (itemRows.Count == 0)
            throw new ArgumentException("Item not found");
        var item = itemRows[0];

        if (item.AnsweredAt.HasValue)
            throw new InvalidOperationException("Item already answered");

        var bankRows = await db.Queryable<QuestionBankItem>()
            .Where(q => q.Id == item.QuestionBankId)
            .Take(1)
            .ToListAsync(ct);
        if (bankRows.Count == 0)
            throw new InvalidOperationException("Bank question not found");
        var bank = bankRows[0];

        var correct = AnswersMatch(request.Answer, bank.StandardAnswer, bank.OptionsJson);
        var now = AppClock.ChinaNow;
        item.IsCorrect = correct;
        item.AnsweredAt = now;
        await db.Updateable(item)
            .UpdateColumns(x => new { x.IsCorrect, x.AnsweredAt })
            .ExecuteCommandAsync(ct);

        var completed = await db.Queryable<TrainingPlanItem>()
            .Where(i => i.TrainingPlanId == planId && i.AnsweredAt != null)
            .CountAsync(ct);

        plan.CompletedCount = completed;
        if (plan.Status == 0) plan.Status = 1;
        var finished = completed >= plan.QuestionCount;
        if (finished)
        {
            plan.Status = 2;
            plan.CompletedAt = now;
        }

        await db.Updateable(plan)
            .UpdateColumns(x => new { x.CompletedCount, x.Status, x.CompletedAt })
            .ExecuteCommandAsync(ct);

        return new SubmitTrainingAnswerResponse(
            item.Id,
            correct,
            bank.StandardAnswer,
            bank.AnswerKeyPoints,
            completed,
            plan.QuestionCount,
            finished);
    }

    public async Task<TrainingPlanDto?> CompleteAsync(long studentId, long planId, CancellationToken ct)
    {
        var planRows = await db.Queryable<TrainingPlan>()
            .Where(p => p.Id == planId && p.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (planRows.Count == 0) return null;
        var plan = planRows[0];
        if (plan.Status == 3)
            throw new InvalidOperationException("Training plan already abandoned");

        if (plan.Status != 2)
        {
            plan.Status = 2;
            plan.CompletedAt = AppClock.ChinaNow;
            var completed = await db.Queryable<TrainingPlanItem>()
                .Where(i => i.TrainingPlanId == planId && i.AnsweredAt != null)
                .CountAsync(ct);
            plan.CompletedCount = completed;
            await db.Updateable(plan)
                .UpdateColumns(x => new { x.Status, x.CompletedAt, x.CompletedCount })
                .ExecuteCommandAsync(ct);
        }

        return await GetByIdAsync(studentId, planId, ct);
    }

    public async Task<TrainingPlanListResponse> ListAsync(
        long studentId,
        string statusGroup,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        page = page < 1 ? 1 : page;
        pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;
        var finished = string.Equals(statusGroup, "finished", StringComparison.OrdinalIgnoreCase);

        var query = db.Queryable<TrainingPlan>().Where(p => p.StudentId == studentId);
        query = finished
            ? query.Where(p => p.Status == 2)
            : query.Where(p => p.Status < 2);

        RefAsync<int> total = 0;
        List<TrainingPlan> rows;
        if (finished)
        {
            rows = await query
                .OrderBy(p => p.CompletedAt, OrderByType.Desc)
                .OrderBy(p => p.Id, OrderByType.Desc)
                .ToPageListAsync(page, pageSize, total, ct);
        }
        else
        {
            rows = await query
                .OrderBy(p => p.CreatedAt, OrderByType.Desc)
                .ToPageListAsync(page, pageSize, total, ct);
        }

        var planIds = rows.Select(r => r.Id).ToList();
        var correctMap = new Dictionary<long, int>();
        if (planIds.Count > 0)
        {
            var corrects = await db.Queryable<TrainingPlanItem>()
                .Where(i => planIds.Contains(i.TrainingPlanId) && i.IsCorrect == true)
                .GroupBy(i => i.TrainingPlanId)
                .Select(i => new { PlanId = i.TrainingPlanId, Cnt = SqlFunc.AggregateCount(i.Id) })
                .ToListAsync(ct);
            foreach (var c in corrects)
                correctMap[c.PlanId] = c.Cnt;
        }

        var items = rows.Select(p =>
        {
            correctMap.TryGetValue(p.Id, out var correctCount);
            var dto = MapPlan(p, []);
            return new TrainingPlanListItemDto(
                dto.Id,
                dto.HomeworkId,
                dto.Title,
                dto.Status,
                dto.StatusName,
                dto.QuestionCount,
                dto.CompletedCount,
                correctCount,
                dto.TargetTypes,
                dto.CreatedAt,
                dto.CompletedAt);
        }).ToList();

        return new TrainingPlanListResponse(items, page, pageSize, total);
    }

    public async Task<TrainingPlanDto?> AbandonAsync(long studentId, long planId, CancellationToken ct)
    {
        var planRows = await db.Queryable<TrainingPlan>()
            .Where(p => p.Id == planId && p.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (planRows.Count == 0) return null;
        var plan = planRows[0];
        if (plan.Status == 2)
            throw new InvalidOperationException("Completed plan cannot be abandoned");
        if (plan.Status == 3)
            return await GetByIdAsync(studentId, planId, ct);

        plan.Status = 3;
        plan.CompletedAt = null;
        await db.Updateable(plan)
            .UpdateColumns(x => new { x.Status, x.CompletedAt })
            .ExecuteCommandAsync(ct);
        return await GetByIdAsync(studentId, planId, ct);
    }

    /// <summary>
    /// Prefer client-selected types; otherwise derive from wrongs. Proof(5) -> application(4).
    /// Empty/null QuestionTypes => all trainable types 1-4.
    /// </summary>
    private static List<byte> ResolveTypeNeeds(List<Question> questions, IReadOnlyList<byte>? selectedTypes)
    {
        if (selectedTypes is { Count: > 0 })
        {
            var picked = selectedTypes
                .Select(MapTrainableType)
                .Where(t => t is >= 1 and <= 4)
                .Distinct()
                .ToList();
            if (picked.Count == 0)
                return [1, 2, 3, 4];
            // Expand to quotas: duplicate each type so PickBank gets a balanced mix
            return ExpandTypesForQuota(picked);
        }

        // null/empty from client means "all types"
        if (selectedTypes is not null && selectedTypes.Count == 0)
            return ExpandTypesForQuota([1, 2, 3, 4]);

        var wrongs = questions.Where(q => q.IsCorrect == false).ToList();
        var source = wrongs.Count > 0
            ? wrongs
            : questions.Where(q => q.IsCorrect != true).ToList();
        if (source.Count == 0)
            source = questions;

        var types = source
            .Select(q => MapTrainableType(q.QuestionType))
            .Where(t => t is >= 1 and <= 4)
            .ToList();

        if (types.Count == 0)
            types = [1, 2, 3, 4];

        return types;
    }

    private static List<byte> ExpandTypesForQuota(List<byte> distinct)
    {
        // Repeat so AllocateQuotas can distribute 5 slots across selected types
        var list = new List<byte>();
        foreach (var t in distinct)
        {
            list.Add(t);
            list.Add(t);
        }
        return list;
    }

    private static byte MapTrainableType(byte questionType) => questionType switch
    {
        5 => 4,
        _ => questionType,
    };

    private async Task<List<QuestionBankItem>> PickBankQuestionsAsync(
        List<byte> typeNeeds,
        byte grade,
        string subject,
        int total,
        CancellationToken ct)
    {
        var subjectNorm = string.IsNullOrWhiteSpace(subject) ? "\u6570\u5b66" : subject.Trim();
        var typeOrder = typeNeeds
            .GroupBy(t => t)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();

        var quotas = AllocateQuotas(typeOrder, total);
        var picked = new List<QuestionBankItem>();
        var usedIds = new HashSet<long>();

        foreach (var (type, quota) in quotas)
        {
            if (quota <= 0) continue;
            var pool = await db.Queryable<QuestionBankItem>()
                .Where(q => q.ReviewStatus == 1
                            && q.Subject == subjectNorm
                            && q.QuestionType == type
                            && (q.Grade == grade || q.Grade == 5))
                .ToListAsync(ct);

            foreach (var q in Shuffle(pool).Where(q => usedIds.Add(q.Id)).Take(quota))
                picked.Add(q);
        }

        if (picked.Count < total)
        {
            var filler = await db.Queryable<QuestionBankItem>()
                .Where(q => q.ReviewStatus == 1
                            && q.Subject == subjectNorm
                            && q.QuestionType >= 1
                            && q.QuestionType <= 4
                            && (q.Grade == grade || q.Grade == 5))
                .ToListAsync(ct);

            foreach (var q in Shuffle(filler).Where(q => usedIds.Add(q.Id)))
            {
                picked.Add(q);
                if (picked.Count >= total) break;
            }
        }

        return Shuffle(picked).Take(total).ToList();
    }

    private static Dictionary<byte, int> AllocateQuotas(List<byte> typeOrder, int total)
    {
        var quotas = typeOrder.ToDictionary(t => t, _ => 0);
        var remaining = total;

        if (typeOrder.Count <= total)
        {
            foreach (var t in typeOrder)
            {
                quotas[t] = 1;
                remaining--;
            }
        }

        var idx = 0;
        while (remaining > 0 && typeOrder.Count > 0)
        {
            quotas[typeOrder[idx % typeOrder.Count]]++;
            remaining--;
            idx++;
        }

        return quotas;
    }

    private static List<T> Shuffle<T>(List<T> source)
    {
        var list = source.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = Random.Shared.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    private static IReadOnlyList<TrainingOptionDto>? ParseOptions(string? optionsJson)
    {
        if (string.IsNullOrWhiteSpace(optionsJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(optionsJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
            var keys = new[] { "A", "B", "C", "D", "E", "F" };
            var list = new List<TrainingOptionDto>();
            var i = 0;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (i >= keys.Length) break;
                if (el.ValueKind == JsonValueKind.String)
                    list.Add(new TrainingOptionDto(keys[i], el.GetString() ?? ""));
                else if (el.ValueKind == JsonValueKind.Object)
                {
                    var key = el.TryGetProperty("key", out var k) ? k.GetString() : keys[i];
                    var text = el.TryGetProperty("text", out var t) ? t.GetString() : el.ToString();
                    list.Add(new TrainingOptionDto(key ?? keys[i], text ?? ""));
                }
                i++;
            }
            return list;
        }
        catch
        {
            return null;
        }
    }

    internal static bool AnswersMatch(string? studentAnswer, string? standardAnswer, string? optionsJson)
    {
        if (string.IsNullOrWhiteSpace(studentAnswer) || string.IsNullOrWhiteSpace(standardAnswer))
            return false;

        var student = NormalizeAnswer(studentAnswer);
        var standard = NormalizeAnswer(standardAnswer);
        if (student == standard) return true;

        var options = ParseOptions(optionsJson);
        if (options is null || options.Count == 0) return false;

        var stdOpt = options.FirstOrDefault(o => NormalizeAnswer(o.Key) == standard);
        if (stdOpt is not null)
        {
            if (student == NormalizeAnswer(stdOpt.Key)) return true;
            if (student == NormalizeAnswer(stdOpt.Text)) return true;
        }

        var byText = options.FirstOrDefault(o => NormalizeAnswer(o.Text) == standard);
        if (byText is not null)
        {
            if (student == NormalizeAnswer(byText.Key)) return true;
            if (student == NormalizeAnswer(byText.Text)) return true;
        }

        var stuOpt = options.FirstOrDefault(o => NormalizeAnswer(o.Key) == student);
        if (stuOpt is not null && NormalizeAnswer(stuOpt.Text) == standard) return true;

        return false;
    }

    private static string CleanStem(string stem) =>
        stem.StartsWith("[SEED]", StringComparison.Ordinal)
            ? stem["[SEED]".Length..].TrimStart()
            : stem;

    private static string StripDiagramTextBlock(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem)) return stem;
        var markers = new[] { "\n【图形】", "\n[图形]", "【图形】" };
        foreach (var m in markers)
        {
            var idx = stem.IndexOf(m, StringComparison.Ordinal);
            if (idx < 0) continue;
            // 保留「【图形】」之前；若整段以【图形】开头则只留题干空字不砍光——至少留「如图」提示
            var head = stem[..idx].Trim();
            return string.IsNullOrWhiteSpace(head) ? "如图，请看示意图。" : head;
        }

        return stem;
    }

    private static string NormalizeAnswer(string input)
    {
        var s = input.Trim()
            .Replace(" ", "", StringComparison.Ordinal)
            .Replace("$", "", StringComparison.Ordinal)
            .Replace("\\triangle", "\u25b3", StringComparison.OrdinalIgnoreCase)
            .Replace("\\bigtriangleup", "\u25b3", StringComparison.OrdinalIgnoreCase)
            .Replace("\\circ", "\u25cb", StringComparison.OrdinalIgnoreCase)
            .Replace("\\varstar", "\u2605", StringComparison.OrdinalIgnoreCase)
            .Replace("\\bigstar", "\u2605", StringComparison.OrdinalIgnoreCase)
            .Replace("\\star", "\u2605", StringComparison.OrdinalIgnoreCase)
            .Replace("\\square", "\u25a1", StringComparison.OrdinalIgnoreCase)
            .Replace("\u2606", "\u2605", StringComparison.Ordinal) // ☆ → ★
            .Replace("\uff0c", "\u3001", StringComparison.Ordinal) // ，→、
            .Replace(",", "\u3001", StringComparison.Ordinal)
            .Replace(";", "\u3001", StringComparison.Ordinal)
            .Replace("\uff1b", "\u3001", StringComparison.Ordinal) // ；
            .Replace("|", "\u3001", StringComparison.Ordinal)
            .Replace("\uff0f", "/", StringComparison.Ordinal) // fullwidth slash
            .Replace("\u00f7", "/", StringComparison.Ordinal) // division sign
            .ToLowerInvariant();
        // strip common units: 米 / 元
        if (s.EndsWith("\u7c73", StringComparison.Ordinal) || s.EndsWith("\u5143", StringComparison.Ordinal))
            s = s[..^1];
        return s;
    }

    private static string BuildChineseTitle(string baseTitle)
    {
        // Unicode escapes so file encoding cannot corrupt the suffix
        return baseTitle + " \u00b7 \u9776\u5411\u8bad\u7ec3"; // � ????
    }

    private static TrainingPlanDto MapPlan(TrainingPlan plan, IReadOnlyList<TrainingItemDto> items)
    {
        var targets = new List<string>();
        if (!string.IsNullOrWhiteSpace(plan.TargetKnowledgePointsJson))
        {
            try
            {
                targets = JsonSerializer.Deserialize<List<string>>(plan.TargetKnowledgePointsJson, JsonOpts) ?? [];
            }
            catch
            {
                // ignore
            }
        }

        var statusName = plan.Status switch
        {
            0 => "\u5f85\u505a",         // 待做
            1 => "\u8fdb\u884c\u4e2d",   // 进行中
            2 => "\u5df2\u5b8c\u6210",   // 已完成
            3 => "\u5df2\u653e\u5f03",   // 已放弃
            _ => "\u672a\u77e5",
        };

        // Repair titles that were stored as corrupted question marks
        var title = plan.Title;
        if (string.IsNullOrWhiteSpace(title) || title.Contains('?'))
        {
            var baseTitle = title?.Split('?')[0].Trim() ?? "";
            if (string.IsNullOrWhiteSpace(baseTitle))
                baseTitle = "\u8bad\u7ec3"; // ??
            title = BuildChineseTitle(baseTitle);
        }

        return new TrainingPlanDto(
            plan.Id,
            plan.HomeworkId,
            title,
            plan.Status,
            statusName,
            plan.QuestionCount,
            plan.CompletedCount,
            targets,
            items,
            plan.CreatedAt,
            plan.CompletedAt);
    }
}
