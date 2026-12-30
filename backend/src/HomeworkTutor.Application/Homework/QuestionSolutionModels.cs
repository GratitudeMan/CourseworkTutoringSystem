namespace HomeworkTutor.Application.Homework;

public record SolutionStepDto(int StepNo, string Title, string Content, string? Formula = null);

public record QuestionSolutionDto(
    IReadOnlyList<SolutionStepDto> Steps,
    string Explanation,
    string? Setup = null,
    string? FinalFormula = null,
    string ContentFormat = SolutionContentFormats.Plain);