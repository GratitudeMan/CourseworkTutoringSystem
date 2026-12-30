using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Training;

public sealed class TrainingVariantPrepService(
    ISqlSugarClient db,
    IWrongVariantTrainingGenerator variantGenerator,
    LocalNumberMorphVariantGenerator localMorph,
    IErrorTypedQuestionRetrieval retrieval,
    ILogger<TrainingVariantPrepService> logger) : ITrainingVariantPrepService
{
    private const byte GeneratedSourceType = 3;

    public async Task EnsureQueuedOrRunAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var latest = await LatestJobAsync(homeworkId, studentId, ct);
        if (latest is { Status: 1 })
            return;
        if (latest is { Status: 2 } && latest.ReadyCount >= latest.NeededCount && latest.NeededCount > 0)
            return;
        if (latest is { Status: 0 })
            return;

        var now = AppClock.ChinaNow;
        var job = new TrainingVariantPrepJob
        {
            HomeworkId = homeworkId,
            StudentId = studentId,
            Status = 0,
            Progress = 0,
            Stage = "queued",
            NeededCount = 0,
            ReadyCount = 0,
            CreatedAt = now,
            UpdatedAt = now
        };
        await db.Insertable(job).ExecuteCommandAsync(ct);
        logger.LogInformation("变式预生成已入队 homeworkId={HomeworkId}", homeworkId);
    }

    public async Task<VariantPrepStatusDto> GetStatusAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var hw = await db.Queryable<Homework>()
            .Where(h => h.Id == homeworkId && h.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (hw.Count == 0)
            throw new ArgumentException("Homework not found");

        var job = await LatestJobAsync(homeworkId, studentId, ct);
        if (job is null)
        {
            // 无任务时若作业已分析完，自动入队
            if (hw[0].Status == 2)
                await EnsureQueuedOrRunAsync(homeworkId, studentId, ct);
            job = await LatestJobAsync(homeworkId, studentId, ct);
        }

        if (job is null)
        {
            return new VariantPrepStatusDto(
                homeworkId, "none", 0, null, 0, 0, null, false);
        }

        var status = job.Status switch
        {
            0 => "queued",
            1 => "running",
            2 => "done",
            3 => "failed",
            _ => "unknown"
        };
        var ready = job.Status == 2 && job.ReadyCount > 0;
        return new VariantPrepStatusDto(
            homeworkId,
            status,
            job.Progress,
            job.Stage,
            job.NeededCount,
            job.ReadyCount,
            job.ErrorMessage,
            ready);
    }

    public async Task RunAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var jobs = await db.Queryable<TrainingVariantPrepJob>()
            .Where(j => j.HomeworkId == homeworkId && j.StudentId == studentId && j.Status == 0)
            .OrderByDescending(j => j.Id)
            .Take(1)
            .ToListAsync(ct);

        TrainingVariantPrepJob job;
        if (jobs.Count == 0)
        {
            // 允许直接跑：先确保有一条 running
            var now0 = AppClock.ChinaNow;
            job = new TrainingVariantPrepJob
            {
                HomeworkId = homeworkId,
                StudentId = studentId,
                Status = 1,
                Progress = 5,
                Stage = "loading",
                CreatedAt = now0,
                UpdatedAt = now0
            };
            job.Id = await db.Insertable(job).ExecuteReturnBigIdentityAsync(ct);
        }
        else
        {
            job = jobs[0];
            job.Status = 1;
            job.Progress = 5;
            job.Stage = "loading";
            job.UpdatedAt = AppClock.ChinaNow;
            job.ErrorMessage = null;
            await db.Updateable(job)
                .UpdateColumns(x => new { x.Status, x.Progress, x.Stage, x.UpdatedAt, x.ErrorMessage })
                .ExecuteCommandAsync(ct);
        }

        try
        {
            var seeds = await LoadSeedsAsync(homeworkId, studentId, ct);
            if (seeds.Count == 0)
            {
                await CompleteJobAsync(job, 0, 0, "done", ct);
                return;
            }

            job.NeededCount = seeds.Count;
            job.ReadyCount = 0;
            job.Stage = "resolving";
            job.Progress = 15;
            job.UpdatedAt = AppClock.ChinaNow;
            await db.Updateable(job)
                .UpdateColumns(x => new { x.NeededCount, x.ReadyCount, x.Stage, x.Progress, x.UpdatedAt })
                .ExecuteCommandAsync(ct);

            var homework = (await db.Queryable<Homework>()
                .Where(h => h.Id == homeworkId)
                .Take(1)
                .ToListAsync(ct))[0];
            var grade = await ResolveGradeAsync(studentId, ct);
            var subject = string.IsNullOrWhiteSpace(homework.Subject) ? "数学" : homework.Subject.Trim();

            var usedBankIds = new HashSet<long>();
            var resolved = new Dictionary<int, QuestionBankItem>();
            var needLlm = new List<WrongSeedDto>();

            for (var i = 0; i < seeds.Count; i++)
            {
                var seed = seeds[i];
                var item = await ResolveOneWithoutLlmAsync(seed, grade, subject, usedBankIds, ct);
                if (item is not null)
                {
                    resolved[seed.SourceIndex] = item;
                    job.ReadyCount = resolved.Count;
                    job.Progress = (byte)Math.Clamp(15 + resolved.Count * 60 / seeds.Count, 15, 75);
                    job.Stage = "cache_or_local";
                    job.UpdatedAt = AppClock.ChinaNow;
                    await db.Updateable(job)
                        .UpdateColumns(x => new { x.ReadyCount, x.Progress, x.Stage, x.UpdatedAt })
                        .ExecuteCommandAsync(ct);
                }
                else
                {
                    needLlm.Add(seed);
                }
            }

            if (needLlm.Count > 0)
            {
                job.Stage = "llm";
                job.Progress = 80;
                job.UpdatedAt = AppClock.ChinaNow;
                await db.Updateable(job)
                    .UpdateColumns(x => new { x.Stage, x.Progress, x.UpdatedAt })
                    .ExecuteCommandAsync(ct);

                try
                {
                    var variants = await variantGenerator.GenerateAsync(grade, subject, needLlm, ct, studentId);
                    foreach (var v in variants)
                    {
                        var seed = needLlm.First(s => s.SourceIndex == v.SourceIndex);
                        var bank = await InsertGeneratedAsync(seed, v, grade, subject, ct);
                        resolved[seed.SourceIndex] = bank;
                        usedBankIds.Add(bank.Id);
                    }
                }
                catch (Exception llmEx)
                {
                    logger.LogWarning(llmEx, "变式 LLM 失败，保留已就绪 {Ready}/{Needed}", resolved.Count, seeds.Count);
                }

                // 仍缺的再用本地换数补齐（含计算/填空）
                foreach (var seed in needLlm.Where(s => !resolved.ContainsKey(s.SourceIndex)))
                {
                    var local = localMorph.TryMorph(seed);
                    if (local is null) continue;
                    var bank = await InsertGeneratedAsync(seed, local, grade, subject, ct);
                    resolved[seed.SourceIndex] = bank;
                    usedBankIds.Add(bank.Id);
                }

                job.ReadyCount = resolved.Count;
                job.UpdatedAt = AppClock.ChinaNow;
                await db.Updateable(job)
                    .UpdateColumns(x => new { x.ReadyCount, x.UpdatedAt })
                    .ExecuteCommandAsync(ct);
            }

            await CompleteJobAsync(job, seeds.Count, resolved.Count, "done", ct);
            logger.LogInformation(
                "变式预生成完成 homeworkId={HomeworkId} ready={Ready}/{Needed}",
                homeworkId, resolved.Count, seeds.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "变式预生成失败 homeworkId={HomeworkId}", homeworkId);
            job.Status = 3;
            job.Stage = "failed";
            job.Progress = 100;
            job.ErrorMessage = Truncate(ex.Message, 500);
            job.UpdatedAt = AppClock.ChinaNow;
            job.CompletedAt = AppClock.ChinaNow;
            await db.Updateable(job)
                .UpdateColumns(x => new
                {
                    x.Status, x.Stage, x.Progress, x.ErrorMessage, x.UpdatedAt, x.CompletedAt
                })
                .ExecuteCommandAsync(CancellationToken.None);
        }
    }

    /// <summary>为组训练包挑选已预生成/缓存的题库题；缺口返回仍缺的种子。</summary>
    public async Task<(List<QuestionBankItem> Picked, List<WrongSeedDto> Missing)> TakePreparedAsync(
        IReadOnlyList<WrongSeedDto> seeds,
        byte grade,
        string subject,
        CancellationToken ct)
    {
        var used = new HashSet<long>();
        var picked = new List<QuestionBankItem>();
        var missing = new List<WrongSeedDto>();

        foreach (var seed in seeds)
        {
            var item = await FindCachedBankAsync(seed, grade, subject, used, ct);
            if (item is not null)
            {
                used.Add(item.Id);
                picked.Add(item);
            }
            else
            {
                missing.Add(seed);
            }
        }

        return (picked, missing);
    }

    private async Task<QuestionBankItem?> ResolveOneWithoutLlmAsync(
        WrongSeedDto seed,
        byte grade,
        string subject,
        HashSet<long> usedBankIds,
        CancellationToken ct)
    {
        var cached = await FindCachedBankAsync(seed, grade, subject, usedBankIds, ct);
        if (cached is not null)
        {
            usedBankIds.Add(cached.Id);
            return cached;
        }

        // TODO(RAG): 向量检索接入后在此命中公共/校本题库
        var ragIds = await retrieval.FindCandidateBankIdsAsync(seed, grade, subject, 5, ct);
        if (ragIds.Count > 0)
        {
            var ragItems = await db.Queryable<QuestionBankItem>()
                .Where(q => ragIds.Contains(q.Id) && q.ReviewStatus == 1)
                .ToListAsync(ct);
            var hit = ragItems.FirstOrDefault(q => usedBankIds.Add(q.Id));
            if (hit is not null)
                return hit;
        }

        var local = localMorph.TryMorph(seed);
        if (local is null)
            return null;

        var inserted = await InsertGeneratedAsync(seed, local, grade, subject, ct);
        usedBankIds.Add(inserted.Id);
        return inserted;
    }

    private async Task<QuestionBankItem?> FindCachedBankAsync(
        WrongSeedDto seed,
        byte grade,
        string subject,
        HashSet<long> usedBankIds,
        CancellationToken ct)
    {
        var subjectNorm = string.IsNullOrWhiteSpace(subject) ? "数学" : subject.Trim();
        var key = VariantFingerprint.Compute(seed.QuestionType, seed.ErrorType, seed.Stem);

        // 1) 同原题已生成的变式（优先）
        var bySource = await db.Queryable<QuestionBankItem>()
            .Where(q => q.SourceQuestionId == seed.QuestionId
                        && q.SourceType == GeneratedSourceType
                        && q.ReviewStatus == 1
                        && q.Stem != seed.Stem)
            .OrderByDescending(q => q.Id)
            .Take(20)
            .ToListAsync(ct);
        var hit = bySource.FirstOrDefault(q => !usedBankIds.Contains(q.Id));
        if (hit is not null)
            return hit;

        // 2) 同指纹结构缓存
        var byKey = await db.Queryable<QuestionBankItem>()
            .Where(q => q.VariantKey == key
                        && q.ReviewStatus == 1
                        && q.Subject == subjectNorm
                        && (q.Grade == grade || q.Grade == 5)
                        && q.Stem != seed.Stem)
            .OrderByDescending(q => q.Id)
            .Take(20)
            .ToListAsync(ct);
        return byKey.FirstOrDefault(q => !usedBankIds.Contains(q.Id));
    }

    private async Task<QuestionBankItem> InsertGeneratedAsync(
        WrongSeedDto seed,
        GeneratedVariantDto v,
        byte grade,
        string subject,
        CancellationToken ct)
    {
        var now = AppClock.ChinaNow;
        var subjectNorm = string.IsNullOrWhiteSpace(subject) ? "数学" : subject.Trim();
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

    private async Task<List<WrongSeedDto>> LoadSeedsAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var hw = await db.Queryable<Homework>()
            .Where(h => h.Id == homeworkId && h.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (hw.Count == 0)
            throw new ArgumentException("Homework not found");

        var questions = await db.Queryable<Question>()
            .Where(q => q.HomeworkId == homeworkId)
            .ToListAsync(ct);
        var wrongs = questions.Where(q => q.IsCorrect == false).ToList();
        if (wrongs.Count == 0)
            return [];

        var qIds = wrongs.Select(q => q.Id).ToList();
        var diagnoses = await db.Queryable<Diagnosis>()
            .Where(d => qIds.Contains(d.QuestionId) && d.ErrorType > 0)
            .ToListAsync(ct);
        var diagByQ = diagnoses
            .GroupBy(d => d.QuestionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Id).First());

        return WrongSeedPlanner.BuildSeeds(questions, diagByQ);
    }

    private async Task<byte> ResolveGradeAsync(long studentId, CancellationToken ct)
    {
        var rows = await db.Queryable<Student>()
            .Where(s => s.Id == studentId)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count > 0 && rows[0].Grade > 0 ? rows[0].Grade : (byte)5;
    }

    private async Task<TrainingVariantPrepJob?> LatestJobAsync(long homeworkId, long studentId, CancellationToken ct)
    {
        var rows = await db.Queryable<TrainingVariantPrepJob>()
            .Where(j => j.HomeworkId == homeworkId && j.StudentId == studentId)
            .OrderByDescending(j => j.Id)
            .Take(1)
            .ToListAsync(ct);
        return rows.Count == 0 ? null : rows[0];
    }

    private async Task CompleteJobAsync(
        TrainingVariantPrepJob job,
        int needed,
        int ready,
        string stage,
        CancellationToken ct)
    {
        job.Status = 2;
        job.NeededCount = needed;
        job.ReadyCount = ready;
        job.Progress = 100;
        job.Stage = stage;
        job.UpdatedAt = AppClock.ChinaNow;
        job.CompletedAt = AppClock.ChinaNow;
        await db.Updateable(job)
            .UpdateColumns(x => new
            {
                x.Status, x.NeededCount, x.ReadyCount, x.Progress, x.Stage, x.UpdatedAt, x.CompletedAt
            })
            .ExecuteCommandAsync(ct);
    }

    private static string Truncate(string message, int max)
        => message.Length <= max ? message : message[..max];
}
