namespace HomeworkTutor.Application.Training;

public record WrongSeedDto(
    int SourceIndex,
    long QuestionId,
    byte QuestionType,
    byte ErrorType,
    string ErrorTypeName,
    string Stem,
    string? StudentAnswer,
    string? StandardAnswer,
    string? DiagnosisSummary);

public record GeneratedVariantDto(
    int SourceIndex,
    byte QuestionType,
    byte ErrorType,
    string Stem,
    string? OptionsJson,
    string StandardAnswer,
    string? Explanation);

public interface IWrongVariantTrainingGenerator
{
    /// <summary>根据错题种子生成变式题（更换数字/叙述，覆盖对应错因）。</summary>
    Task<IReadOnlyList<GeneratedVariantDto>> GenerateAsync(
        byte grade,
        string subject,
        IReadOnlyList<WrongSeedDto> seeds,
        CancellationToken ct,
        long studentId = 0);
}
