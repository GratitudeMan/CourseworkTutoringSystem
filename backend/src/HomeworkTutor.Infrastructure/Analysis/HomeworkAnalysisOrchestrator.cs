using HomeworkTutor.Application.Homework;
using HomeworkTutor.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SqlSugar;
using HomeworkTutor.Domain;

namespace HomeworkTutor.Infrastructure.Analysis;

public class HomeworkAnalysisOrchestrator(
    CursorCloudAnalysisService cursorService,
    IOptions<CursorOptions> options,
    ILogger<HomeworkAnalysisOrchestrator> logger) : IHomeworkAnalysisService
{
    public async Task<HomeworkAnalysisResult> AnalyzeAsync(HomeworkAnalysisContext context, CancellationToken ct)
    {
        var cfg = options.Value;
        try
        {
            logger.LogInformation(
                "开始作业分析 homeworkId={HomeworkId} studentId={StudentId} imageCount={Count} cursorKeyLen={Len}",
                context.HomeworkId,
                context.StudentId,
                context.Images.Count,
                cfg.ApiKey?.Length ?? 0);
            return await cursorService.AnalyzeAsync(context, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "作业分析失败 homeworkId={HomeworkId}", context.HomeworkId);
            var detail = GetUsefulMessage(ex);
            throw new InvalidOperationException($"分析失败，请重试（{detail}）", ex);
        }
    }

    private static string GetUsefulMessage(Exception ex)
    {
        var cur = ex;
        while (cur.InnerException is not null)
            cur = cur.InnerException;
        var msg = cur.Message?.Trim() ?? ex.Message;
        if (msg.Length > 180)
            msg = msg[..180] + "…";
        return msg;
    }
}

public static class HomeworkResultPersister
{
    public static async Task PersistAsync(
        ISqlSugarClient db,
        long homeworkId,
        long studentId,
        HomeworkAnalysisResult result,
        CancellationToken ct)
    {
        var now = AppClock.ChinaNow;
        var questions = result.Questions;
        var correctCount = questions.Count(x => x.IsCorrect);
        var wrongCount = questions.Count - correctCount;

        foreach (var sample in questions)
        {
            var question = new Question
            {
                HomeworkId = homeworkId,
                QuestionNo = sample.QuestionNo,
                QuestionType = sample.QuestionType,
                Stem = sample.Stem,
                StudentAnswer = sample.StudentAnswer,
                StandardAnswer = sample.StandardAnswer,
                IsCorrect = sample.IsCorrect,
                JudgeConfidence = sample.JudgeConfidence,
                JudgeMode = 1,
                ManualConfirmed = false,
                ImageRegionJson = sample.ImageRegionJson,
                ContributeStatus = 0,
                CreatedAt = now
            };

            var questionId = await db.Insertable(question).ExecuteReturnBigIdentityAsync();

            var detailJson = DiagnosisDetailJson.Serialize(
                sample.SolutionSteps,
                sample.SolutionExplanation,
                sample.SolutionSetup,
                sample.SolutionFinalFormula,
                sample.SolutionContentFormat ?? result.SolutionContentFormat);
            var isApplication = sample.QuestionType == 4;

            if (!sample.IsCorrect && sample.ErrorType.HasValue)
            {
                await db.Insertable(new Diagnosis
                {
                    QuestionId = questionId,
                    ErrorType = sample.ErrorType.Value,
                    Summary = sample.DiagnosisSummary ?? "需进一步巩固",
                    DetailJson = detailJson,
                    Confidence = sample.DiagnosisConfidence,
                    CreatedAt = now
                }).ExecuteCommandAsync(ct);

                await db.Insertable(new WrongQuestion
                {
                    StudentId = studentId,
                    QuestionId = questionId,
                    HomeworkId = homeworkId,
                    ReviewStatus = 0,
                    NextReviewAt = now.AddDays(1),
                    CreatedAt = now
                }).ExecuteCommandAsync(ct);
            }
            else if (isApplication && detailJson is not null)
            {
                // 答对也保留解法 JSON，ErrorType=0 表示「解法讲解」而非错因
                await db.Insertable(new Diagnosis
                {
                    QuestionId = questionId,
                    ErrorType = 0,
                    Summary = "标准解法讲解",
                    DetailJson = detailJson,
                    Confidence = sample.DiagnosisConfidence,
                    CreatedAt = now
                }).ExecuteCommandAsync(ct);
            }
        }

        await db.Updateable<Homework>()
            .SetColumns(x => new Homework
            {
                TotalQuestions = questions.Count,
                CorrectCount = correctCount,
                WrongCount = wrongCount,
                Status = 2,
                CompletedAt = now
            })
            .Where(x => x.Id == homeworkId)
            .ExecuteCommandAsync(ct);
    }
}
