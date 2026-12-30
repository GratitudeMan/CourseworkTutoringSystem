using HomeworkTutor.Application.Chat;
using HomeworkTutor.Domain.Entities;
using HomeworkTutor.Infrastructure.Analysis;
using Microsoft.Extensions.Options;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Services;

public class ChatService(
    ISqlSugarClient db,
    ITutorLlmService tutor,
    ISpeechToTextService stt,
    IOptions<StorageOptions> storageOptions) : IChatService
{
    private const byte RoleUser = 1;
    private const byte RoleAssistant = 2;

    public async Task<ChatSessionDto> CreateSessionAsync(
        long studentId,
        CreateChatSessionRequest request,
        CancellationToken ct)
    {
        if (request.TrainingItemId is > 0)
            return await CreateForTrainingItemAsync(studentId, request.TrainingItemId.Value, ct);

        if (request.QuestionId is > 0)
            return await CreateForHomeworkQuestionAsync(studentId, request.QuestionId.Value, ct);

        throw new ArgumentException("questionId or trainingItemId required");
    }

    private async Task<ChatSessionDto> CreateForHomeworkQuestionAsync(long studentId, long questionId, CancellationToken ct)
    {
        var qRows = await db.Queryable<Question, Homework>(
                (q, h) => new JoinQueryInfos(JoinType.Inner, q.HomeworkId == h.Id))
            .Where((q, h) => q.Id == questionId && h.StudentId == studentId)
            .Select((q, h) => q)
            .Take(1)
            .ToListAsync(ct);
        if (qRows.Count == 0)
            throw new ArgumentException("Question not found");

        var question = qRows[0];
        var existing = await db.Queryable<ChatSession>()
            .Where(s => s.StudentId == studentId && s.QuestionId == question.Id && s.Status == 1)
            .OrderByDescending(s => s.Id)
            .Take(1)
            .ToListAsync(ct);
        if (existing.Count > 0)
            return (await GetSessionAsync(studentId, existing[0].Id, ct))!;

        var now = AppClock.ChinaNow;
        var sid = await db.Insertable(new ChatSession
        {
            QuestionId = question.Id,
            TrainingPlanItemId = null,
            StudentId = studentId,
            RoundCount = 0,
            MaxRounds = 10,
            Status = 1,
            CreatedAt = now,
            UpdatedAt = now,
        }).ExecuteReturnIdentityAsync(ct);

        await db.Insertable(new ChatMessage
        {
            SessionId = sid,
            Role = RoleAssistant,
            Content = BuildGreeting(question.StudentAnswer),
            CreatedAt = now,
        }).ExecuteCommandAsync(ct);

        return (await GetSessionAsync(studentId, sid, ct))!;
    }

    private async Task<ChatSessionDto> CreateForTrainingItemAsync(long studentId, long trainingItemId, CancellationToken ct)
    {
        var rows = await db.Queryable<TrainingPlanItem, TrainingPlan, QuestionBankItem>(
                (i, p, q) => new JoinQueryInfos(
                    JoinType.Inner, i.TrainingPlanId == p.Id,
                    JoinType.Inner, i.QuestionBankId == q.Id))
            .Where((i, p, q) => i.Id == trainingItemId && p.StudentId == studentId)
            .Select((i, p, q) => new { Item = i, Bank = q })
            .Take(1)
            .ToListAsync(ct);
        if (rows.Count == 0)
            throw new ArgumentException("Training item not found");

        var item = rows[0].Item;
        var bank = rows[0].Bank;

        var existing = await db.Queryable<ChatSession>()
            .Where(s => s.StudentId == studentId && s.TrainingPlanItemId == item.Id && s.Status == 1)
            .OrderByDescending(s => s.Id)
            .Take(1)
            .ToListAsync(ct);
        if (existing.Count > 0)
            return (await GetSessionAsync(studentId, existing[0].Id, ct))!;

        var now = AppClock.ChinaNow;
        var studentAns = item.AnsweredAt.HasValue
            ? (item.IsCorrect == true ? "\u9009\u5bf9\u4e86" : "\u9009\u9519\u4e86/\u672a\u7b54\u5bf9")
            : null;

        var sid = await db.Insertable(new ChatSession
        {
            QuestionId = null,
            TrainingPlanItemId = item.Id,
            StudentId = studentId,
            RoundCount = 0,
            MaxRounds = 10,
            Status = 1,
            CreatedAt = now,
            UpdatedAt = now,
        }).ExecuteReturnIdentityAsync(ct);

        await db.Insertable(new ChatMessage
        {
            SessionId = sid,
            Role = RoleAssistant,
            Content = BuildGreeting(studentAns, isTraining: true),
            CreatedAt = now,
        }).ExecuteCommandAsync(ct);

        _ = bank; // reserved for future greeting customization
        return (await GetSessionAsync(studentId, sid, ct))!;
    }

    public async Task<ChatSessionDto?> GetSessionAsync(long studentId, long sessionId, CancellationToken ct)
    {
        var sessions = await db.Queryable<ChatSession>()
            .Where(s => s.Id == sessionId && s.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (sessions.Count == 0) return null;
        return await MapSessionAsync(sessions[0], ct);
    }

    public async Task<SendChatMessageResponse?> SendTextAsync(
        long studentId,
        long sessionId,
        SendChatMessageRequest request,
        CancellationToken ct)
    {
        var content = (request.Content ?? "").Trim();
        if (string.IsNullOrWhiteSpace(content))
            throw new ArgumentException("Empty message");
        return await SendCoreAsync(studentId, sessionId, content, request.InputType ?? "text", ct);
    }

    public async Task<SendChatMessageResponse?> SendVoiceAsync(
        long studentId,
        long sessionId,
        Stream audio,
        string fileName,
        string contentType,
        string? clientTranscript,
        CancellationToken ct)
    {
        var root = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            storageOptions.Value.LocalRoot ?? "../../test-data",
            "chat-audio",
            studentId.ToString()));
        Directory.CreateDirectory(root);
        var safeName = $"{AppClock.ChinaNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}{Path.GetExtension(fileName)}";
        if (string.IsNullOrWhiteSpace(Path.GetExtension(safeName)))
            safeName += ".webm";
        var path = Path.Combine(root, safeName);
        await using (var fs = File.Create(path))
            await audio.CopyToAsync(fs, ct);

        string? text = null;
        if (!string.IsNullOrWhiteSpace(clientTranscript))
            text = clientTranscript.Trim();
        else
        {
            await using var read = File.OpenRead(path);
            text = await stt.TranscribeAsync(read, fileName, contentType, ct);
        }

        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException(
                "Voice transcription unavailable. Type your question, or enable browser speech / SpeechToText ApiKey.");

        return await SendCoreAsync(studentId, sessionId, text.Trim(), "voice", ct);
    }

    public async Task<ChatSessionDto?> CloseAsync(long studentId, long sessionId, CancellationToken ct)
    {
        var sessions = await db.Queryable<ChatSession>()
            .Where(s => s.Id == sessionId && s.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (sessions.Count == 0) return null;
        var s = sessions[0];
        s.Status = 2;
        s.UpdatedAt = AppClock.ChinaNow;
        await db.Updateable(s).UpdateColumns(x => new { x.Status, x.UpdatedAt }).ExecuteCommandAsync(ct);
        return await MapSessionAsync(s, ct);
    }

    private async Task<SendChatMessageResponse?> SendCoreAsync(
        long studentId,
        long sessionId,
        string userText,
        string inputType,
        CancellationToken ct)
    {
        var sessions = await db.Queryable<ChatSession>()
            .Where(s => s.Id == sessionId && s.StudentId == studentId)
            .Take(1)
            .ToListAsync(ct);
        if (sessions.Count == 0) return null;
        var session = sessions[0];
        if (session.Status != 1)
            throw new InvalidOperationException("Session closed");
        if (session.RoundCount >= session.MaxRounds)
            throw new InvalidOperationException("Max rounds reached");

        var now = AppClock.ChinaNow;
        var displayUser = inputType == "voice" ? $"[\u8bed\u97f3] {userText}" : userText;

        await db.Insertable(new ChatMessage
        {
            SessionId = sessionId,
            Role = RoleUser,
            Content = displayUser,
            CreatedAt = now,
        }).ExecuteCommandAsync(ct);

        var tutorCtx = await BuildTutorContextAsync(session, sessionId, ct);
        var tutorResult = await tutor.ReplyAsync(studentId, tutorCtx, userText, ct);

        var aid = await db.Insertable(new ChatMessage
        {
            SessionId = sessionId,
            Role = RoleAssistant,
            Content = tutorResult.Content,
            CreatedAt = AppClock.ChinaNow,
        }).ExecuteReturnIdentityAsync(ct);

        session.RoundCount += 1;
        session.UpdatedAt = AppClock.ChinaNow;
        if (session.RoundCount >= session.MaxRounds)
            session.Status = 2;
        await db.Updateable(session)
            .UpdateColumns(x => new { x.RoundCount, x.UpdatedAt, x.Status })
            .ExecuteCommandAsync(ct);

        return new SendChatMessageResponse(
            aid,
            "assistant",
            tutorResult.Content,
            session.RoundCount,
            Math.Max(0, session.MaxRounds - session.RoundCount),
            displayUser,
            tutorResult.Provider,
            tutorResult.UsedFallback);
    }

    private async Task<TutorContext> BuildTutorContextAsync(ChatSession session, long sessionId, CancellationToken ct)
    {
        var history = await db.Queryable<ChatMessage>()
            .Where(m => m.SessionId == sessionId)
            .OrderBy(m => m.Id)
            .ToListAsync(ct);
        var hist = history.Select(m => (
            m.Role == RoleAssistant ? "assistant" : "user",
            m.Content)).ToList();

        if (session.TrainingPlanItemId is > 0)
        {
            var rows = await db.Queryable<TrainingPlanItem, QuestionBankItem>(
                    (i, q) => new JoinQueryInfos(JoinType.Inner, i.QuestionBankId == q.Id))
                .Where((i, q) => i.Id == session.TrainingPlanItemId.Value)
                .Select((i, q) => new { Item = i, Bank = q })
                .Take(1)
                .ToListAsync(ct);
            if (rows.Count == 0)
                return new TutorContext("(training item missing)", null, null, null, hist);

            var row = rows[0];
            var studentAns = row.Item.AnsweredAt.HasValue
                ? (row.Item.IsCorrect == true
                    ? $"\u5df2\u9009\u6b63\u786e\uff08\u6807\u51c6\uff1a{row.Bank.StandardAnswer}\uff09"
                    : $"\u4f5c\u7b54\u4e0d\u6b63\u786e\u6216\u672a\u5b8c\u6210\uff1b\u6807\u51c6\u7b54\u6848\u4f9b\u53c2\u8003\uff1a{row.Bank.StandardAnswer}")
                : null;

            return new TutorContext(
                CleanStem(row.Bank.Stem),
                studentAns,
                row.Bank.StandardAnswer,
                row.Bank.AnswerKeyPoints,
                hist);
        }

        if (session.QuestionId is > 0)
        {
            var qRows = await db.Queryable<Question>()
                .Where(q => q.Id == session.QuestionId.Value)
                .Take(1)
                .ToListAsync(ct);
            var question = qRows[0];
            var diag = await db.Queryable<Diagnosis>()
                .Where(d => d.QuestionId == question.Id)
                .Take(1)
                .ToListAsync(ct);
            IReadOnlyList<string>? imageKeys = null;
            var cropKey = QuestionImageRegion.TryGetCropKey(question.ImageRegionJson);
            if (!string.IsNullOrWhiteSpace(cropKey))
            {
                imageKeys = [cropKey];
            }
            else if (AnalysisJsonParser.LooksLikeDiagramQuestion(question.Stem))
            {
                imageKeys = await db.Queryable<HomeworkImage>()
                    .Where(i => i.HomeworkId == question.HomeworkId)
                    .OrderBy(i => i.SortOrder)
                    .Select(i => i.OssKey)
                    .ToListAsync(ct);
            }

            return new TutorContext(
                question.Stem,
                question.StudentAnswer,
                question.StandardAnswer,
                diag.Count > 0 ? diag[0].Summary : null,
                hist,
                imageKeys is { Count: > 0 } ? imageKeys : null);
        }

        return new TutorContext("(unknown question)", null, null, null, hist);
    }

    private async Task<ChatSessionDto> MapSessionAsync(ChatSession session, CancellationToken ct)
    {
        var stem = "";
        if (session.TrainingPlanItemId is > 0)
        {
            var rows = await db.Queryable<TrainingPlanItem, QuestionBankItem>(
                    (i, q) => new JoinQueryInfos(JoinType.Inner, i.QuestionBankId == q.Id))
                .Where((i, q) => i.Id == session.TrainingPlanItemId.Value)
                .Select((i, q) => q.Stem)
                .Take(1)
                .ToListAsync(ct);
            stem = rows.Count > 0 ? CleanStem(rows[0]) : "";
        }
        else if (session.QuestionId is > 0)
        {
            var qRows = await db.Queryable<Question>()
                .Where(q => q.Id == session.QuestionId.Value)
                .Take(1)
                .ToListAsync(ct);
            stem = qRows.Count > 0 ? qRows[0].Stem : "";
        }

        var brief = stem.Length > 48 ? stem[..48] + "\u2026" : stem;
        var msgs = await db.Queryable<ChatMessage>()
            .Where(m => m.SessionId == session.Id)
            .OrderBy(m => m.Id)
            .ToListAsync(ct);

        return new ChatSessionDto(
            session.Id,
            session.QuestionId,
            session.TrainingPlanItemId,
            session.Status,
            session.Status == 1 ? "\u8fdb\u884c\u4e2d" : "\u5df2\u7ed3\u675f",
            session.RoundCount,
            session.MaxRounds,
            Math.Max(0, session.MaxRounds - session.RoundCount),
            brief,
            msgs.Select(m => new ChatMessageDto(
                m.Id,
                m.Role switch { RoleUser => "user", RoleAssistant => "assistant", _ => "system" },
                m.Content,
                m.Content.StartsWith("[\u8bed\u97f3]", StringComparison.Ordinal) ? "voice" : "text",
                m.CreatedAt)).ToList());
    }

    private static string CleanStem(string stem) =>
        stem.StartsWith("[SEED]", StringComparison.Ordinal) ? stem["[SEED]".Length..].TrimStart() : stem;

    private static string BuildGreeting(string? studentAnswer, bool isTraining = false)
    {
        var prefix = isTraining ? "\u8fd9\u662f\u8bad\u7ec3\u9898\u3002" : "";
        var ans = string.IsNullOrWhiteSpace(studentAnswer)
            ? "\u4f60\u53ef\u4ee5\u5148\u8bf4\u8bf4\u54ea\u4e00\u6b65\u4e0d\u61c2"
            : $"\u5173\u4e8e\u4f60\u7684\u4f5c\u7b54\uff08{studentAnswer}\uff09";
        return $"{prefix}{ans}\u3002\u6211\u4eec\u4e00\u8d77\u770b\u8fd9\u9053\u9898\u3002\u4f60\u60f3\u5148\u4ece\u54ea\u4e00\u6b65\u5f00\u59cb\uff1f\u4e5f\u53ef\u4ee5\u7528\u8bed\u97f3\u95ee\u6211\u3002";
    }
}
