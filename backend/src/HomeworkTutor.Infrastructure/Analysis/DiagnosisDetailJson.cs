using System.Text.Json;
using HomeworkTutor.Application.Homework;

namespace HomeworkTutor.Infrastructure.Analysis;

internal static class DiagnosisDetailJson
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    internal static string? Serialize(AnalyzedQuestionDto sample)
        => Serialize(
            sample.SolutionSteps,
            sample.SolutionExplanation,
            sample.SolutionSetup,
            sample.SolutionFinalFormula,
            sample.SolutionContentFormat);

    internal static string? Serialize(
        IReadOnlyList<SolutionStepDto>? steps,
        string? explanation,
        string? setup = null,
        string? finalFormula = null,
        string? contentFormat = null)
    {
        if ((steps is null || steps.Count == 0)
            && string.IsNullOrWhiteSpace(explanation)
            && string.IsNullOrWhiteSpace(setup)
            && string.IsNullOrWhiteSpace(finalFormula))
            return null;

        return JsonSerializer.Serialize(new
        {
            setup,
            steps = steps?.Select(s => new { s.StepNo, s.Title, s.Content, s.Formula }),
            finalFormula,
            explanation,
            contentFormat
        }, JsonOptions);
    }

    internal static QuestionSolutionDto? Parse(string? detailJson)
    {
        if (string.IsNullOrWhiteSpace(detailJson))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(detailJson);
            var root = doc.RootElement;

            var steps = new List<SolutionStepDto>();
            if (root.TryGetProperty("steps", out var stepsElement) && stepsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var step in stepsElement.EnumerateArray())
                {
                    steps.Add(new SolutionStepDto(
                        step.TryGetProperty("stepNo", out var stepNo) ? stepNo.GetInt32() : steps.Count + 1,
                        step.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "",
                        step.TryGetProperty("content", out var content) ? content.GetString() ?? "" : "",
                        step.TryGetProperty("formula", out var formula) && formula.ValueKind != JsonValueKind.Null
                            ? formula.GetString()
                            : null));
                }
            }

            var setup = root.TryGetProperty("setup", out var setupEl) && setupEl.ValueKind != JsonValueKind.Null
                ? setupEl.GetString()
                : null;
            var finalFormula = root.TryGetProperty("finalFormula", out var finalEl) && finalEl.ValueKind != JsonValueKind.Null
                ? finalEl.GetString()
                : null;
            var explanation = root.TryGetProperty("explanation", out var exp) && exp.ValueKind != JsonValueKind.Null
                ? exp.GetString() ?? ""
                : "";
            var contentFormat = root.TryGetProperty("contentFormat", out var formatEl) && formatEl.ValueKind == JsonValueKind.String
                ? formatEl.GetString() ?? SolutionContentFormats.Plain
                : SolutionContentFormats.Plain;

            if (steps.Count == 0 && string.IsNullOrWhiteSpace(explanation)
                && string.IsNullOrWhiteSpace(setup) && string.IsNullOrWhiteSpace(finalFormula))
                return null;

            return new QuestionSolutionDto(steps, explanation, setup, finalFormula, contentFormat);
        }
        catch
        {
            return null;
        }
    }
}
