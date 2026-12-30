namespace HomeworkTutor.Application.Homework;



public record ConfirmQuestionRequest(bool IsCorrect);



public record ConfirmQuestionResponse(

    long QuestionId,

    bool IsCorrect,

    bool ManualConfirmed,

    byte JudgeMode);



public interface IQuestionService

{

    Task<QuestionResultDto?> GetAsync(long questionId, long studentId, CancellationToken ct);



    Task<ConfirmQuestionResponse?> ConfirmAsync(

        long questionId,

        long studentId,

        ConfirmQuestionRequest request,

        CancellationToken ct);

}

