using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Llm;
using HomeworkTutor.Application.Vector;
using HomeworkTutor.Infrastructure.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Analysis;

public class CursorCloudAnalysisService(
    HttpClient httpClient,
    IOptions<CursorOptions> options,
    ILocalHomeworkImageStore imageStore,
    IServiceScopeFactory scopeFactory,
    IQuestionSimilaritySearch similaritySearch,
    ILogger<CursorCloudAnalysisService> logger) : IHomeworkAnalysisService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Cursor 单次最多 5 张；每批越少，sourceImageIndex / 切题框越准。
    /// 取 1：一页一分析，显著降低「图题错位」。
    /// </summary>
    private const int MaxImagesPerRequest = 1;

    public async Task<HomeworkAnalysisResult> AnalyzeAsync(HomeworkAnalysisContext context, CancellationToken ct)
    {
        var cfg = options.Value;
        // 裁剪侧按 SortOrder 对齐；送模型前过滤无效图时必须保留 SourceImageIndex，否则会配错页
        var orderedKeys = context.Images.OrderBy(x => x.SortOrder).Select(x => x.OssKey).ToList();
        var material = await imageStore.LoadMaterialAsync(orderedKeys, ct);
        if (material.TotalFileCount == 0)
            throw new InvalidOperationException("未找到可分析的上传文件");

        // 过滤异常过小文件（多选时常混入无效图）；SourceImageIndex 仍指向作业全局图序
        var images = material.Images
            .Where(x => !string.IsNullOrWhiteSpace(x.Base64Data) && x.Base64Data.Length > 800)
            .ToList();
        if (images.Count == 0 && material.Documents.Count == 0)
        {
            var tiny = material.Images.Count > 0;
            throw new InvalidOperationException(tiny
                ? "上传图片过小或已损坏，请重新拍摄清晰卷面后再分析"
                : "未找到可分析的上传文件");
        }

        if (images.Count == 0)
        {
            var similarityPrefixEmpty = await BuildSimilarityPrefixAsync(context, material.Documents, ct);
            using var scope = scopeFactory.CreateScope();
            return await AnalyzeBatchAsync(
                context,
                new HomeworkMaterialSet(Array.Empty<LocalImagePayload>(), material.Documents),
                batchNo: 1,
                similarityPrefixEmpty,
                scope.ServiceProvider.GetRequiredService<IPersonalLlmGateway>(),
                scope.ServiceProvider.GetRequiredService<ILlmUsageLogger>(),
                ct);
        }

        // 仍一页一请求（保切题框），多页并行以缩短总等待
        var batches = new List<(int BatchNo, List<LocalImagePayload> Slice)>();
        var batchIndex = 0;
        for (var offset = 0; offset < images.Count; offset += MaxImagesPerRequest)
        {
            batchIndex++;
            batches.Add((batchIndex, images.Skip(offset).Take(MaxImagesPerRequest).ToList()));
        }

        var parallel = Math.Clamp(cfg.MaxParallelPages, 1, 4);
        logger.LogInformation(
            "并行分批分析 homeworkId={HomeworkId} pages={Pages} parallelism={Parallel}",
            context.HomeworkId, batches.Count, parallel);

        if (context.ReportProgress is not null)
        {
            await context.ReportProgress(
                new AnalysisProgressReport($"page:0/{batches.Count}", 22), ct);
        }

        var bag = new System.Collections.Concurrent.ConcurrentDictionary<int, (HomeworkAnalysisResult Result, List<LocalImagePayload> Slice)>();
        var completed = 0;

        // 相似题检索只做一次（避免并行批次抢同一 SqlSugar 连接）；按同学科全库，不限学生
        var similarityPrefix = await BuildSimilarityPrefixAsync(context, material.Documents, ct);

        // SqlSugar / SqlClient 连接非线程安全：并行页会触发
        // Unable to cast DbConnectionClosedConnecting → SqlInternalConnection。
        // HTTP 调用可并行，但每批必须用独立 DI Scope 拿 DB 相关服务。
        await Parallel.ForEachAsync(
            batches,
            new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = ct },
            async (batch, token) =>
            {
                var docs = batch.BatchNo == 1
                    ? material.Documents
                    : Array.Empty<HomeworkDocumentText>();
                var batchMaterial = new HomeworkMaterialSet(batch.Slice, docs);
                logger.LogInformation(
                    "分批分析 homeworkId={HomeworkId} batch={Batch} images={Count}/{Total}",
                    context.HomeworkId,
                    batch.BatchNo,
                    batch.Slice.Count,
                    images.Count);

                using var scope = scopeFactory.CreateScope();
                var batchPersonal = scope.ServiceProvider.GetRequiredService<IPersonalLlmGateway>();
                var batchUsage = scope.ServiceProvider.GetRequiredService<ILlmUsageLogger>();

                var batchResult = await AnalyzeBatchAsync(
                    context,
                    batchMaterial,
                    batch.BatchNo,
                    similarityPrefix,
                    batchPersonal,
                    batchUsage,
                    token);
                bag[batch.BatchNo] = (batchResult, batch.Slice);

                var done = Interlocked.Increment(ref completed);
                if (context.ReportProgress is not null)
                {
                    var pct = (byte)Math.Clamp(22 + done * 68 / Math.Max(1, batches.Count), 22, 90);
                    await context.ReportProgress(
                        new AnalysisProgressReport($"page:{done}/{batches.Count}", pct),
                        token);
                }
            });

        var allQuestions = new List<AnalyzedQuestionDto>();
        string? contentFormat = null;
        string? provider = null;
        foreach (var batchNo in Enumerable.Range(1, batches.Count))
        {
            if (!bag.TryGetValue(batchNo, out var item))
                continue;
            contentFormat ??= item.Result.SolutionContentFormat;
            provider ??= item.Result.Provider;
            foreach (var q in item.Result.Questions)
            {
                var region = RemapRegionToGlobal(q.ImageRegion, item.Slice);
                allQuestions.Add(q with
                {
                    QuestionNo = allQuestions.Count + 1,
                    ImageRegion = region
                });
            }
        }

        if (allQuestions.Count == 0)
            throw new InvalidOperationException("分析结果为空");

        return new HomeworkAnalysisResult(
            allQuestions,
            provider ?? "unknown",
            contentFormat ?? Subjects.GetContentFormat(context.Subject));
    }

    private async Task<HomeworkAnalysisResult> AnalyzeBatchAsync(
        HomeworkAnalysisContext context,
        HomeworkMaterialSet material,
        int batchNo,
        string? similarityPrefix,
        IPersonalLlmGateway personalLlm,
        ILlmUsageLogger usageLogger,
        CancellationToken ct)
    {
        var cfg = options.Value;
        var modelId = string.IsNullOrWhiteSpace(cfg.ModelId) ? "default" : cfg.ModelId;
        var prompt = BuildPromptCore(
            context,
            material,
            string.IsNullOrEmpty(similarityPrefix) ? null : new StringBuilder(similarityPrefix));
        if (batchNo > 1)
        {
            prompt += "\n本批为续批材料，仅分析本批图片中的题目，不要复述前批内容。\n";
            prompt += "本批 imageRegion.sourceImageIndex 从 0 起，仅对本批附带图片编号（勿沿用前批序号）。\n";
        }

        var imagePayload = material.Images
            .Select(x => (x.MimeType, x.Base64Data))
            .ToList();

        var vectorSimplified = !string.IsNullOrWhiteSpace(similarityPrefix);
        if (vectorSimplified)
        {
            logger.LogInformation(
                "作业分析使用向量简化提示词 homeworkId={HomeworkId} batch={Batch} promptChars={Chars}",
                context.HomeworkId, batchNo, prompt.Length);
        }

        // 入队时已定引擎：禁止跨引擎回退
        if (context.Engine == AnalysisEngine.Personal)
        {
            var personal = await personalLlm.TryCompleteAsync(
                context.UserId,
                context.StudentId > 0 ? context.StudentId : null,
                LlmUsageFeatures.HomeworkAnalysis,
                "你是小学作业分析助手。只输出合法 JSON，不要 markdown 代码块。",
                prompt,
                imagePayload.Count > 0 ? imagePayload : null,
                forceImages: false,
                temperature: 0.2,
                maxTokens: 16384,
                timeoutSeconds: Math.Clamp(cfg.TimeoutSeconds > 0 ? cfg.TimeoutSeconds : 300, 120, 600),
                LlmUsageRefTypes.Homework,
                context.HomeworkId,
                ct,
                vectorSimplified,
                vectorSimplified ? prompt : null);

            if (personal is { Ok: true } && !string.IsNullOrWhiteSpace(personal.Content))
            {
                try
                {
                    var parsed = AnalysisJsonParser.ParseQuestions(
                        personal.Content,
                        personal.Provider,
                        Subjects.GetContentFormat(context.Subject));
                    if (parsed.Questions.Count > 0)
                    {
                        logger.LogInformation(
                            "作业分析使用个人模型 {Provider}/{Model} homeworkId={HomeworkId} batch={Batch}",
                            personal.Provider, personal.Model, context.HomeworkId, batchNo);
                        return parsed;
                    }

                    throw new InvalidOperationException(
                        "个人模型返回无法解析的结果。请检查模型/Key 后重试");
                }
                catch (InvalidOperationException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        "个人模型分析失败。请检查模型设置后重试", ex);
                }
            }

            var detail = personal is null
                ? "未能调用个人模型"
                : (string.IsNullOrWhiteSpace(personal.Message) ? "个人模型调用失败" : personal.Message);
            throw new InvalidOperationException(
                $"{detail}。请检查模型设置、额度或网络后重试");
        }

        // Cursor 引擎：不走个人模型
        if (string.IsNullOrWhiteSpace(cfg.ApiKey))
            throw new InvalidOperationException("未配置 Cursor ApiKey");
        // composer-2.5 等指定模型在额度受限时常返回无明细 ERROR；default 更稳。
        var modelCandidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(modelId))
            modelCandidates.Add(modelId);
        if (!modelCandidates.Exists(m => string.Equals(m, "default", StringComparison.OrdinalIgnoreCase)))
            modelCandidates.Add("default");

        Exception? lastCursorEx = null;
        foreach (var tryModel in modelCandidates)
        {
            try
            {
                return await RunCursorBatchAsync(
                    context, material, batchNo, prompt, tryModel, usageLogger, vectorSimplified, ct);
            }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
            {
                lastCursorEx = ex;
                logger.LogWarning(ex,
                    "Cursor 分析失败 model={Model} homeworkId={HomeworkId} batch={Batch}，尝试下一模型",
                    tryModel, context.HomeworkId, batchNo);
            }
        }

        throw lastCursorEx ?? new InvalidOperationException("Cursor 分析失败");
    }

    private async Task<HomeworkAnalysisResult> RunCursorBatchAsync(
        HomeworkAnalysisContext context,
        HomeworkMaterialSet material,
        int batchNo,
        string prompt,
        string modelId,
        ILlmUsageLogger usageLogger,
        bool vectorSimplified,
        CancellationToken ct)
    {
        var cfg = options.Value;
        var createBody = new
        {
            name = $"homework-{context.HomeworkId}-b{batchNo}",
            prompt = new
            {
                text = prompt,
                images = material.Images.Select(x => new { data = x.Base64Data, mimeType = x.MimeType }).ToArray()
            },
            model = new { id = modelId }
        };

        var sw = Stopwatch.StartNew();
        string? externalId = null;
        var usageLogged = false;
        try
        {
            using var createRequest = new HttpRequestMessage(HttpMethod.Post, $"{cfg.BaseUrl.TrimEnd('/')}/v1/agents")
            {
                Content = JsonContent.Create(createBody, options: JsonOptions)
            };
            createRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);

            using var createResponse = await httpClient.SendAsync(createRequest, ct);
            if (!createResponse.IsSuccessStatusCode)
            {
                var errBody = await createResponse.Content.ReadAsStringAsync(ct);
                logger.LogError(
                    "Cursor 创建 Agent 失败 status={Status} body={Body}",
                    (int)createResponse.StatusCode,
                    errBody.Length > 800 ? errBody[..800] : errBody);
                throw new InvalidOperationException(
                    $"Cursor 创建失败 HTTP {(int)createResponse.StatusCode}: {Truncate(errBody, 200)}");
            }

            var createPayload = await createResponse.Content.ReadFromJsonAsync<CursorCreateResponse>(JsonOptions, ct)
                                ?? throw new InvalidOperationException("Cursor 创建 Agent 响应为空");

            var agentId = createPayload.Agent?.Id ?? throw new InvalidOperationException("Cursor 未返回 agent.id");
            var runId = createPayload.Run?.Id ?? throw new InvalidOperationException("Cursor 未返回 run.id");
            externalId = $"{agentId}/{runId}";

            logger.LogInformation(
                "Cursor agent 已创建 agentId={AgentId} runId={RunId} model={Model} homeworkId={HomeworkId} batch={Batch}",
                agentId, runId, modelId, context.HomeworkId, batchNo);

            var deadline = DateTime.UtcNow.AddSeconds(cfg.TimeoutSeconds);
            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(TimeSpan.FromSeconds(cfg.PollIntervalSeconds), ct);

                using var runRequest = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"{cfg.BaseUrl.TrimEnd('/')}/v1/agents/{agentId}/runs/{runId}");
                runRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);

                using var runResponse = await httpClient.SendAsync(runRequest, ct);
                if (!runResponse.IsSuccessStatusCode)
                {
                    var errBody = await runResponse.Content.ReadAsStringAsync(ct);
                    throw new InvalidOperationException(
                        $"Cursor 轮询失败 HTTP {(int)runResponse.StatusCode}: {Truncate(errBody, 160)}");
                }

                var runPayload = await runResponse.Content.ReadFromJsonAsync<CursorRunResponse>(JsonOptions, ct)
                    ?? throw new InvalidOperationException("Cursor run 响应为空");

                logger.LogInformation("Cursor run 状态 runId={RunId} status={Status}", runId, runPayload.Status);

                switch (runPayload.Status?.ToUpperInvariant())
                {
                    case "FINISHED":
                        if (string.IsNullOrWhiteSpace(runPayload.Result))
                            throw new InvalidOperationException("Cursor run 已完成但 result 为空");
                        sw.Stop();
                        await LogUsageAsync(
                            usageLogger, context, modelId, true, (int)sw.ElapsedMilliseconds, null, externalId,
                            vectorSimplified, vectorSimplified ? prompt : null, ct);
                        usageLogged = true;
                        return AnalysisJsonParser.ParseQuestions(
                            runPayload.Result,
                            "cursor-cloud",
                            Subjects.GetContentFormat(context.Subject));

                    case "ERROR":
                    case "CANCELLED":
                    case "EXPIRED":
                        throw new InvalidOperationException($"Cursor run 失败: {runPayload.Status}");
                }
            }

            throw new TimeoutException($"Cursor run 超时 ({cfg.TimeoutSeconds}s)");
        }
        catch (Exception ex)
        {
            if (sw.IsRunning) sw.Stop();
            if (!usageLogged)
            {
                await LogUsageAsync(
                    usageLogger, context, modelId, false, (int)sw.ElapsedMilliseconds, Truncate(ex.Message, 200),
                    externalId, vectorSimplified, vectorSimplified ? prompt : null, ct);
            }
            throw;
        }
    }

    private static Task LogUsageAsync(
        ILlmUsageLogger usageLogger,
        HomeworkAnalysisContext context,
        string modelId,
        bool success,
        int latencyMs,
        string? error,
        string? externalId,
        bool vectorSimplified,
        string? promptText,
        CancellationToken ct) =>
        usageLogger.LogAsync(new LlmUsageEvent(
            Feature: LlmUsageFeatures.HomeworkAnalysis,
            Provider: "cursor",
            Model: modelId,
            LatencyMs: latencyMs,
            Success: success,
            ErrorMessage: error,
            UserId: context.UserId,
            StudentId: context.StudentId > 0 ? context.StudentId : null,
            RefType: LlmUsageRefTypes.Homework,
            RefId: context.HomeworkId,
            ExternalId: externalId,
            VectorSimplified: vectorSimplified,
            PromptText: promptText), ct);

    /// <summary>串行检索相似题前缀，供各并行批次复用（避免抢同一 DB 连接）。</summary>
    private async Task<string> BuildSimilarityPrefixAsync(
        HomeworkAnalysisContext context,
        IReadOnlyList<HomeworkDocumentText> documents,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        try
        {
            var queryHint = string.Join(
                "\n",
                documents
                    .Select(d => d.Text?.Trim())
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t!.Length > 400 ? t[..400] : t)
                    .Take(3));

            var imageHashes = new List<string>();
            foreach (var img in context.Images.OrderBy(x => x.SortOrder))
            {
                var path = imageStore.ResolveFullPath(img.OssKey);
                if (path is null || !File.Exists(path)) continue;
                imageHashes.Add(await Sha256FileAsync(path, ct));
            }

            var hits = await similaritySearch.SearchForHomeworkAnalysisAsync(
                context.HomeworkId,
                context.Title,
                context.Grade,
                context.Subject,
                string.IsNullOrWhiteSpace(queryHint) ? null : queryHint,
                imageHashes.Count > 0 ? imageHashes : null,
                topK: 5,
                ct);
            // 同学科向量 / 卷面哈希命中通常 ≥0.72 才有参考价值
            var useful = hits.Where(h => h.Score >= 0.72f).Take(3).ToList();
            if (useful.Count > 0)
            {
                var top = useful[0].Score;
                if (top >= 0.92f)
                {
                    sb.AppendLine("【检索档位=high】已命中高相似历史题：explanation 最多 2 句；steps 最多 3 条；错因只给 errorType + 一句话 summary。以本题图片为准，勿照抄参考题数字。");
                }
                else
                {
                    sb.AppendLine("【检索档位=mid】相似题参考（仅供考点参考，以本题图片为准，禁止照抄数字）：");
                }
                var i = 1;
                foreach (var h in useful)
                {
                    var preview = h.ContentText.Length > 180 ? h.ContentText[..180] + "…" : h.ContentText;
                    sb.AppendLine($"#{i} 相似度{h.Score:F2} | {preview}");
                    i++;
                }
                sb.AppendLine();
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "分析前相似题检索跳过 homeworkId={HomeworkId}", context.HomeworkId);
        }

        return sb.ToString();
    }

    private static string BuildPromptCore(
        HomeworkAnalysisContext context,
        HomeworkMaterialSet material,
        StringBuilder? prefix = null)
    {
        var sb = prefix ?? new StringBuilder();
        sb.AppendLine("你是小学作业分析助手。请识别上传材料中的题目，完成切题、OCR/阅读、判题和错因诊断。");
        sb.AppendLine($"年级：{context.Grade} 年级（{HomeworkTutor.Application.Students.StudentSemester.Label(context.Semester)}）");
        if (!string.IsNullOrWhiteSpace(context.Title))
            sb.AppendLine($"作业标题：{context.Title}");
        sb.AppendLine($"图片数量：{material.Images.Count}；文档数量：{material.Documents.Count}");
        sb.AppendLine();
        sb.AppendLine("【严格】只输出上传材料中实际出现的题目：材料里有几道就返回几道。");
        sb.AppendLine("严禁补充、编造、套用未出现在材料中的样例题；不要把提示词里的示例当成作业内容。");
        sb.AppendLine();
        sb.AppendLine("【完整切题 — 禁止漏题，极重要】");
        sb.AppendLine("- 必须覆盖卷面全部大题与小题：解方程每一空、填空每一问、判断每一句、应用题每一道、成语每一序号等。");
        sb.AppendLine("- 同一大题下的 (1)(2)(3) / ①②③ / A~H 等，宁可拆成多条 questions，也不可合并漏掉。");
        sb.AppendLine("- 输出前自检：对照卷面题号/小节，确认 questions 条数与卷面小题数一致；发现遗漏必须补全后再输出。");
        sb.AppendLine("- 题密、字小、手写多时：优先保证「不漏题 + 判对错」，讲解可从简。");
        sb.AppendLine("- 照片可能横拍/旋转：先按文字方向阅读整页（含页边与页脚），再切题；勿因旋转只识别一半。");
        sb.AppendLine("- 若某区域实在看不清：仍须为该题建题，studentAnswer 填「作答未识别成功」，不要整页放弃。");
        sb.AppendLine();
        sb.AppendLine("【讲解语言 — 强制中文】");
        sb.AppendLine("- 无论数学/语文/英语，solutionExplanation、solutionSteps.content、diagnosisSummary、solutionSetup 必须用中文。");
        sb.AppendLine("- 英语作业可保留英文题干与正确答案，但解析、错因、步骤说明一律中文。");
        sb.AppendLine();
        sb.AppendLine("【墨迹分层 — 极重要，违反视为错误】");
        sb.AppendLine("- 印刷黑字 → stem；你自己算出的正确解法 → standardAnswer / solution*；二者绝不写入 studentAnswer。");
        sb.AppendLine("- studentAnswer：只能逐字誊写学生本人手写（蓝/黑笔），哪怕算错、涂改、不完整也要如实转录；禁止「美化成正解」、禁止用标准答案回填。");
        sb.AppendLine("- 【禁止联想作答】看不清、笔画残缺、模糊、被遮挡、吃不准写的是什么时：studentAnswer 必须填「作答未识别成功」，studentAnswerConfidence≤0.4，isCorrect=false；禁止猜测、补全、脑补、用推算结果或标准答案冒充。");
        sb.AppendLine("- 只有你能看清卷面手写内容时，才填写具体 studentAnswer，并给 studentAnswerConfidence（0~1，表示誊写把握）。");
        sb.AppendLine("- 红笔（√、×、扣分 -1/-2/-5、老师订正过程/最终答案）：不得写入 studentAnswer；通过 teacherMark / teacherDeduction 记录。");
        sb.AppendLine("- teacherMark 取值：none | tick | cross | deduct；有红叉或扣分数字时用 cross/deduct，且 isCorrect 必须为 false。");
        sb.AppendLine("- teacherDeduction：卷面扣分数字（如 -2 则填 -2）；无则 null。");
        sb.AppendLine("- 判题：拿「誊写的学生原作答」与 standardAnswer 比对；不得因你算出了正解就判对；若 studentAnswer 为「作答未识别成功」则 isCorrect 必须为 false。");
        sb.AppendLine("- 若红笔已订正出正确答案，那是老师的字，仍须用学生订正前的原作答判错；学生原作答看不清则填「作答未识别成功」，不要抄红笔订正。");
        sb.AppendLine();
        sb.AppendLine("【输出篇幅 — 提速，必须遵守】");
        sb.AppendLine("- isCorrect=true：diagnosisSummary 一句话或空；solutionSteps 最多 2 条；solutionExplanation 最多 1 句；勿写长错因。");
        sb.AppendLine("- isCorrect=false：可写错因与步骤，solutionExplanation ≤4 句，solutionSteps ≤5 条。");
        sb.AppendLine("- 所有题目优先保证 stem / studentAnswer / standardAnswer / isCorrect 准确，讲解从简。");
        sb.AppendLine();
        sb.AppendLine("【配图规则 — 极重要】");
        sb.AppendLine("- 默认不配图。imageRegion 默认 null。");
        sb.AppendLine("- 凡题干提到图形/如图/图中/示意图，或含 △∠ 三角形/圆/扇形等需看图的几何题，必须配图；");
        sb.AppendLine("  「看图写数/比一比/数一数」等低年级数一数题禁止配图。");
        sb.AppendLine("- 纯计算/填空/代数题（无图形、无如图）禁止配图，即使邻题有图。");
        sb.AppendLine("- 【图形必须完整】imageRegion 必须框住本题全部示意图：所有顶点、底边、圆弧、阴影、角度/边长标注都要在框内；");
        sb.AppendLine("  上下左右各留少量空白边距；严禁只裁到三角形上半截、圆的一半、缺底边/缺顶点。");
        sb.AppendLine("- 【宁下勿上】优先向下扩全图形底边；勿把卷头大标题/分数栏扩进框内。");
        sb.AppendLine("- 【上下题禁止串图】纵向相邻两道看图题必须两个独立框；上题底边必须停在下题图形顶边之上；");
        sb.AppendLine("  若题下有「第 N 题图」字样，框底最多到该行下方一点点，绝不可再框到下一题示意图。");
        sb.AppendLine("- 【并排题】同一行左右两小题必须各自独立窄框（约半栏宽），禁止一个宽框同时罩住左右两题。");
        sb.AppendLine("- 可含本题题号与紧邻题干一行，但禁止框到卷头分数栏、上一题、下一题题号或另一道题正文。");
        sb.AppendLine("- 一页多题时：每题独立框；多图页单框高度常见 h 约 0.14~0.32（最多不超过 0.36）；");
        sb.AppendLine("  禁止把两道题裁进同一个 imageRegion。");
        sb.AppendLine("- sourceImageIndex 从 0 起对应本批图片。");
        sb.AppendLine();
        sb.AppendLine("【答案字段格式 — 极重要】");
        sb.AppendLine("- standardAnswer：只写最终标准答案（填空/选择/计算最终结果），不要写「解：」全过程。");
        sb.AppendLine("- studentAnswer：誊写学生卷面最终作答；看不清则固定写「作答未识别成功」，不要空字符串、不要瞎猜。");
        sb.AppendLine("- studentAnswerConfidence：对学生手写誊写把握（0~1）；看不清/不确定时 ≤0.4。");
        sb.AppendLine("- 数学符号统一用 LaTeX：$45^{\\circ}$、$\\sqrt{2}$、$\\frac{10^{12}-1}{3}$；禁止写 45^o、sqrt2、裸 frac。");
        sb.AppendLine("- 角度单位用 $^{\\circ}$；根号用 $\\sqrt{\\cdots}$；分数用 $\\frac{a}{b}$。");
        sb.AppendLine("- 语文/英语：standardAnswer 与 studentAnswer 用该学科自然语言，勿套数学 LaTeX。");
        sb.AppendLine("- 英语解析字段（explanation/steps.content/diagnosisSummary）必须中文，禁止整段英文讲解。");
        sb.AppendLine();

        if (material.Documents.Count > 0)
        {
            sb.AppendLine("【已抽取的文档文本】（以文本内容为主进行切题）");
            foreach (var doc in material.Documents)
            {
                sb.AppendLine($"--- 文件: {doc.FileName} ({doc.Kind}) ---");
                sb.AppendLine(doc.Text);
                sb.AppendLine("--- 结束 ---");
            }
            sb.AppendLine();
        }

        var contentFormat = SubjectPromptBuilder.AppendFormatRules(sb, context.Subject);

        sb.AppendLine("必须只返回 JSON，不要 markdown，不要表格，不要解释文字。");
        sb.AppendLine("JSON 格式（以下仅为字段示例，不是作业题目）：");
        if (contentFormat == SolutionContentFormats.Latex)
        {
            sb.AppendLine("""
            {
              "solutionContentFormat": "latex",
              "questions": [
                {
                  "questionNo": 1,
                  "questionType": 4,
                  "stem": "材料中的原题干（含必要几何条件摘要）",
                  "diagramDescription": "无图可空字符串；有图则描述阴影/半径/圆心角等",
                  "imageRegion": { "sourceImageIndex": 0, "x": 0.45, "y": 0.10, "w": 0.5, "h": 0.28 },
                  "studentAnswer": "仅学生手写原文（看不清则写：作答未识别成功）",
                  "studentAnswerConfidence": 0.9,
                  "standardAnswer": "标准答案（模型推算或卷面印刷）",
                  "teacherMark": "deduct",
                  "teacherDeduction": -2,
                  "isCorrect": false,
                  "errorType": 2,
                  "diagnosisSummary": "计算错误（卷面有扣分）",
                  "solutionSetup": "设全长为 $x$ 米",
                  "solutionSteps": [
                    { "stepNo": 1, "title": "步骤", "content": "说明", "formula": "$\\frac{1}{4}x$" }
                  ],
                  "solutionFinalFormula": "$x = 120$",
                  "solutionExplanation": "讲题话术",
                  "judgeConfidence": 0.92,
                  "diagnosisConfidence": 0.88
                }
              ]
            }
            """);
        }
        else
        {
            sb.AppendLine($$"""
            {
              "solutionContentFormat": "{{contentFormat}}",
              "questions": [
                {
                  "questionNo": 1,
                  "questionType": 4,
                  "stem": "材料中的原题干",
                  "diagramDescription": "无图可空；有图则描述图意",
                  "imageRegion": { "sourceImageIndex": 0, "x": 0.1, "y": 0.2, "w": 0.4, "h": 0.25 },
                  "studentAnswer": "仅学生手写原文（看不清则写：作答未识别成功）",
                  "studentAnswerConfidence": 0.9,
                  "standardAnswer": "标准答案",
                  "teacherMark": "none",
                  "teacherDeduction": null,
                  "isCorrect": false,
                  "errorType": 5,
                  "diagnosisSummary": "错因一句话",
                  "solutionSetup": "审题要点",
                  "solutionSteps": [
                    { "stepNo": 1, "title": "步骤标题", "content": "步骤说明", "formula": "要点" }
                  ],
                  "solutionFinalFormula": "最终结论",
                  "solutionExplanation": "讲解话术",
                  "judgeConfidence": 0.92,
                  "diagnosisConfidence": 0.88
                }
              ]
            }
            """);
        }

        sb.AppendLine("questionType: 1选择 2填空 3计算 4应用 5证明开放");
        sb.AppendLine("errorType: 1概念 2计算 3审题 4方法 5步骤 6粗心 7混淆；答对题为 null");
        sb.AppendLine("应用题(questionType=4)必须提供 solutionSetup、solutionSteps（含 formula）、solutionFinalFormula、solutionExplanation");
        sb.AppendLine("凡提到图形/如图/△∠ 几何附图的题必须提供完整 imageRegion+diagramDescription；其余题二者均为空/null");
        sb.AppendLine("imageRegion 以图形完整为第一原则：不得裁掉底边、顶点、圆弧或角度标注");
        sb.AppendLine("每题必须填 teacherMark；有红叉/扣分则 isCorrect=false，且 studentAnswer 不得写成与 standardAnswer 相同的正解");
        sb.AppendLine("每题必须填 studentAnswerConfidence；看不清手写时 studentAnswer=「作答未识别成功」且 isCorrect=false，禁止联想填答");
        sb.AppendLine("isCorrect 无法判断时可填 null 并降低 judgeConfidence（仍须区分学生原作答与正解；看不清作答应标「作答未识别成功」）");
        sb.AppendLine("禁止漏题：输出前核对卷面全部小题均已进入 questions；英语题讲解字段必须中文");
        return sb.ToString();
    }

    private sealed class CursorCreateResponse
    {
        public CursorAgentRef? Agent { get; set; }
        public CursorRunRef? Run { get; set; }
    }

    /// <summary>
    /// 将本批相对索引映射为作业全局 SourceImageIndex（与 HomeworkImages.SortOrder 对齐）。
    /// </summary>
    private static ImageRegionDto? RemapRegionToGlobal(
        ImageRegionDto? region,
        IReadOnlyList<LocalImagePayload> batchSlice)
    {
        if (region is null || batchSlice.Count == 0)
            return null;

        var local = region.SourceImageIndex;
        if (local < 0 || local >= batchSlice.Count)
            local = 0;

        return region with { SourceImageIndex = batchSlice[local].SourceImageIndex };
    }

    private static string Truncate(string? text, int max)
    {
        var t = text?.Trim() ?? "";
        if (t.Length <= max) return t;
        return t[..max] + "…";
    }

    private static async Task<string> Sha256FileAsync(string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private sealed class CursorAgentRef
    {
        public string? Id { get; set; }
    }

    private sealed class CursorRunRef
    {
        public string? Id { get; set; }
        public string? Status { get; set; }
    }

    private sealed class CursorRunResponse
    {
        public string? Status { get; set; }
        public string? Result { get; set; }
    }
}
