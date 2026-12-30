using HomeworkTutor.Application.Homework;

using HomeworkTutor.Domain.Entities;

using HomeworkTutor.Infrastructure.Analysis;

using SqlSugar;
using HomeworkTutor.Domain;



namespace HomeworkTutor.Infrastructure.Services;



public class WrongQuestionService(ISqlSugarClient db, Microsoft.Extensions.Options.IOptions<StorageOptions> storageOptions) : IWrongQuestionService

{

    public async Task<WrongQuestionListResponse> ListAsync(

        long studentId,

        int page,

        int pageSize,

        byte? reviewStatus,

        string? subject,

        byte? questionType,

        CancellationToken ct)

    {

        page = page < 1 ? 1 : page;

        pageSize = pageSize is < 1 or > 100 ? 20 : pageSize;



        var normalizedSubject = string.IsNullOrWhiteSpace(subject)

            ? null

            : Subjects.Normalize(subject);



        var query = db.Queryable<WrongQuestion, Question, Homework, Diagnosis>(

                (w, q, h, d) => new JoinQueryInfos(

                    JoinType.Inner, w.QuestionId == q.Id,

                    JoinType.Inner, w.HomeworkId == h.Id,

                    JoinType.Left, d.QuestionId == q.Id))

            .Where((w, q, h, d) => w.StudentId == studentId);



        if (reviewStatus.HasValue)

            query = query.Where((w, q, h, d) => w.ReviewStatus == reviewStatus.Value);



        if (normalizedSubject is not null)

            query = query.Where((w, q, h, d) => h.Subject == normalizedSubject);



        if (questionType.HasValue)

            query = query.Where((w, q, h, d) => q.QuestionType == questionType.Value);



        RefAsync<int> total = 0;

        var rows = await query

            .OrderBy((w, q, h, d) => w.CreatedAt, OrderByType.Desc)

            .Select((w, q, h, d) => new

            {

                w.Id,

                w.QuestionId,

                w.HomeworkId,

                HomeworkTitle = h.Title,

                h.Subject,

                q.QuestionNo,

                q.QuestionType,

                q.Stem,

                ErrorType = (byte?)d.ErrorType,

                DiagnosisSummary = d.Summary,

                w.ReviewStatus,

                w.NextReviewAt,

                w.CreatedAt

            })

            .ToPageListAsync(page, pageSize, total, ct);



        var items = rows.Select(x => new WrongQuestionListItemDto(

            x.Id,

            x.QuestionId,

            x.HomeworkId,

            x.HomeworkTitle,

            x.Subject,

            x.QuestionNo,

            x.QuestionType,

            HomeworkLookupNames.MapQuestionType(x.QuestionType),

            x.Stem,

            x.ErrorType,

            x.ErrorType.HasValue ? HomeworkLookupNames.MapErrorType(x.ErrorType.Value) : null,

            x.DiagnosisSummary,

            x.ReviewStatus,

            HomeworkLookupNames.MapReviewStatus(x.ReviewStatus),

            x.NextReviewAt,

            x.CreatedAt)).ToList();



        return new WrongQuestionListResponse(items, page, pageSize, total);

    }



    public async Task<WrongQuestionDetailResponse?> GetDetailAsync(long id, long studentId, CancellationToken ct)

    {

        var wrongs = await db.Queryable<WrongQuestion>()

            .Where(x => x.Id == id && x.StudentId == studentId)

            .Take(1)

            .ToListAsync(ct);



        if (wrongs.Count == 0) return null;

        var wrong = wrongs[0];



        var questions = await db.Queryable<Question>()

            .Where(x => x.Id == wrong.QuestionId)

            .Take(1)

            .ToListAsync(ct);

        if (questions.Count == 0) return null;

        var question = questions[0];



        var homeworks = await db.Queryable<Homework>()

            .Where(x => x.Id == wrong.HomeworkId)

            .Take(1)

            .ToListAsync(ct);

        if (homeworks.Count == 0) return null;

        var homework = homeworks[0];



        var diagnoses = await db.Queryable<Diagnosis>()

            .Where(x => x.QuestionId == question.Id)

            .Take(1)

            .ToListAsync(ct);

        var diagnosis = diagnoses.FirstOrDefault();

        var solution = DiagnosisDetailJson.Parse(diagnosis?.DetailJson);



        DiagnosisDto? diagnosisDto = diagnosis is null

            ? null

            : new DiagnosisDto(

                diagnosis.ErrorType,

                HomeworkLookupNames.MapErrorType(diagnosis.ErrorType),

                diagnosis.Summary,

                diagnosis.Confidence,

                solution);



        return new WrongQuestionDetailResponse(

            wrong.Id,

            wrong.ReviewStatus,

            HomeworkLookupNames.MapReviewStatus(wrong.ReviewStatus),

            wrong.NextReviewAt,

            wrong.CreatedAt,

            new WrongQuestionHomeworkBriefDto(

                homework.Id,

                homework.Title,

                homework.Subject,

                homework.SubmittedAt),

            new QuestionResultDto(

                question.Id,

                question.QuestionNo,

                question.QuestionType,

                question.Stem,

                question.StudentAnswer,

                question.StandardAnswer,

                question.IsCorrect,

                question.JudgeMode,

                diagnosisDto,

                solution,

                question.ManualConfirmed,

                QuestionImageRegion.ToPublicUrl(question.ImageRegionJson, storageOptions.Value.PublicUrlPrefix)));

    }



    public async Task<UpdateWrongQuestionReviewResponse?> UpdateReviewAsync(

        long id,

        long studentId,

        UpdateWrongQuestionReviewRequest request,

        CancellationToken ct)

    {

        if (request.ReviewStatus is not (1 or 2))

            throw new ArgumentException("reviewStatus 仅支持 1=已复习 或 2=已掌握");



        var wrongs = await db.Queryable<WrongQuestion>()

            .Where(x => x.Id == id && x.StudentId == studentId)

            .Take(1)

            .ToListAsync(ct);



        if (wrongs.Count == 0) return null;

        var wrong = wrongs[0];



        wrong.ReviewStatus = request.ReviewStatus;

        wrong.NextReviewAt = request.ReviewStatus switch

        {

            1 => AppClock.ChinaNow.AddDays(3),

            2 => null,

            _ => wrong.NextReviewAt

        };



        await db.Updateable(wrong)

            .UpdateColumns(x => new { x.ReviewStatus, x.NextReviewAt })

            .ExecuteCommandAsync(ct);



        return new UpdateWrongQuestionReviewResponse(

            wrong.Id,

            wrong.ReviewStatus,

            HomeworkLookupNames.MapReviewStatus(wrong.ReviewStatus),

            wrong.NextReviewAt);

    }

}

