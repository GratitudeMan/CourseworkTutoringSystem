using HomeworkTutor.Application.Homework;

using HomeworkTutor.Domain.Entities;

using HomeworkTutor.Infrastructure.Analysis;

using Microsoft.Extensions.Options;

using SqlSugar;
using HomeworkTutor.Domain;



namespace HomeworkTutor.Infrastructure.Services;



public class QuestionService(ISqlSugarClient db, IOptions<StorageOptions> storageOptions) : IQuestionService

{

    public async Task<QuestionResultDto?> GetAsync(long questionId, long studentId, CancellationToken ct)

    {

        var rows = await db.Queryable<Question, Homework>(

                (q, h) => new JoinQueryInfos(JoinType.Inner, q.HomeworkId == h.Id))

            .Where((q, h) => q.Id == questionId && h.StudentId == studentId)

            .Select((q, h) => q)

            .Take(1)

            .ToListAsync(ct);



        if (rows.Count == 0) return null;

        return await MapQuestionAsync(rows[0], ct);

    }



    public async Task<ConfirmQuestionResponse?> ConfirmAsync(

        long questionId,

        long studentId,

        ConfirmQuestionRequest request,

        CancellationToken ct)

    {

        var rows = await db.Queryable<Question, Homework>(

                (q, h) => new JoinQueryInfos(JoinType.Inner, q.HomeworkId == h.Id))

            .Where((q, h) => q.Id == questionId && h.StudentId == studentId)

            .Select((q, h) => new { Question = q, Homework = h })

            .Take(1)

            .ToListAsync(ct);



        if (rows.Count == 0) return null;



        var question = rows[0].Question;

        var homework = rows[0].Homework;

        var wasWrong = question.IsCorrect == false;

        var nowWrong = !request.IsCorrect;



        question.IsCorrect = request.IsCorrect;

        question.ManualConfirmed = true;

        question.JudgeMode = 3;



        await db.Updateable(question)

            .UpdateColumns(x => new { x.IsCorrect, x.ManualConfirmed, x.JudgeMode })

            .ExecuteCommandAsync(ct);



        if (nowWrong)

        {

            var existingWrong = await db.Queryable<WrongQuestion>()

                .Where(x => x.QuestionId == question.Id && x.StudentId == studentId)

                .Take(1)

                .ToListAsync(ct);



            if (existingWrong.Count == 0)

            {

                await db.Insertable(new WrongQuestion

                {

                    StudentId = studentId,

                    QuestionId = question.Id,

                    HomeworkId = homework.Id,

                    ReviewStatus = 0,

                    NextReviewAt = AppClock.ChinaNow.AddDays(1),

                    CreatedAt = AppClock.ChinaNow

                }).ExecuteCommandAsync(ct);

            }

        }

        else if (wasWrong)

        {

            await db.Deleteable<WrongQuestion>()

                .Where(x => x.QuestionId == question.Id && x.StudentId == studentId)

                .ExecuteCommandAsync(ct);

        }



        // 重算作业对错统计

        var all = await db.Queryable<Question>()

            .Where(x => x.HomeworkId == homework.Id)

            .ToListAsync(ct);

        var correct = all.Count(x => x.IsCorrect == true);

        var wrong = all.Count(x => x.IsCorrect == false);

        await db.Updateable<Homework>()

            .SetColumns(x => new Homework

            {

                CorrectCount = correct,

                WrongCount = wrong

            })

            .Where(x => x.Id == homework.Id)

            .ExecuteCommandAsync(ct);



        return new ConfirmQuestionResponse(question.Id, request.IsCorrect, true, question.JudgeMode);

    }



    private async Task<QuestionResultDto> MapQuestionAsync(Question q, CancellationToken ct)

    {

        var diagnoses = await db.Queryable<Diagnosis>()

            .Where(x => x.QuestionId == q.Id)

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



        return new QuestionResultDto(

            q.Id,

            q.QuestionNo,

            q.QuestionType,

            q.Stem,

            q.StudentAnswer,

            q.StandardAnswer,

            q.IsCorrect,

            q.JudgeMode,

            diagnosisDto,

            solution,

            q.ManualConfirmed,

            QuestionImageRegion.ToPublicUrl(q.ImageRegionJson, storageOptions.Value.PublicUrlPrefix));

    }

}

