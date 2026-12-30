using HomeworkTutor.Application.Homework;
using HomeworkTutor.Application.Training;
using HomeworkTutor.Domain.Entities;

namespace HomeworkTutor.Infrastructure.Training;

internal static class WrongSeedPlanner
{
    public const int DefaultPlanSize = 5;
    public const int MaxPlanSize = 8;

    public static List<WrongSeedDto> BuildSeeds(
        IReadOnlyList<Question> questions,
        IReadOnlyDictionary<long, Diagnosis> diagnoses)
    {
        var wrongs = questions.Where(q => q.IsCorrect == false).ToList();
        if (wrongs.Count == 0)
            return [];

        var enriched = wrongs.Select(q =>
        {
            diagnoses.TryGetValue(q.Id, out var d);
            var err = d?.ErrorType is > 0 and <= 7 ? d.ErrorType : (byte)2;
            return new
            {
                Q = q,
                ErrorType = err,
                ErrorName = HomeworkLookupNames.MapErrorType(err),
                Summary = d?.Summary
            };
        }).ToList();

        var byError = enriched.GroupBy(x => x.ErrorType).OrderByDescending(g => g.Count()).ToList();
        var planSize = Math.Clamp(Math.Max(byError.Count, DefaultPlanSize), DefaultPlanSize, MaxPlanSize);
        var seeds = new List<WrongSeedDto>();
        var seenQ = new HashSet<long>();

        foreach (var g in byError)
        {
            var pick = g.First();
            if (!seenQ.Add(pick.Q.Id)) continue;
            seeds.Add(ToSeed(seeds.Count, pick.Q, pick.ErrorType, pick.ErrorName, pick.Summary));
            if (seeds.Count >= planSize) break;
        }

        var round = 0;
        while (seeds.Count < planSize && round < 8)
        {
            round++;
            var progressed = false;
            foreach (var g in byError)
            {
                if (seeds.Count >= planSize) break;
                var candidates = g.Select(x => x.Q).Where(q => !seenQ.Contains(q.Id)).ToList();
                if (candidates.Count == 0)
                    candidates = g.Select(x => x.Q).ToList();
                var pick = candidates[(seeds.Count + round) % candidates.Count];
                var meta = g.First(x => x.Q.Id == pick.Id);
                seenQ.Add(pick.Id);
                seeds.Add(ToSeed(seeds.Count, pick, meta.ErrorType, meta.ErrorName, meta.Summary));
                progressed = true;
            }

            if (!progressed) break;
        }

        return seeds;
    }

    private static WrongSeedDto ToSeed(int index, Question q, byte errorType, string errorName, string? summary)
    {
        var qType = q.QuestionType == 5 ? (byte)4 : q.QuestionType;
        if (qType is < 1 or > 4) qType = 3;
        return new WrongSeedDto(
            index,
            q.Id,
            qType,
            errorType,
            errorName,
            q.Stem ?? "",
            q.StudentAnswer,
            q.StandardAnswer,
            summary);
    }
}
