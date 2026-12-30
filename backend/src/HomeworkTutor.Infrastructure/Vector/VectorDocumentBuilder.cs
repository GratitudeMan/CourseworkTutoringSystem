using System.Security.Cryptography;
using System.Text;
using HomeworkTutor.Application.Vector;

namespace HomeworkTutor.Infrastructure.Vector;

public class VectorDocumentBuilder : IVectorDocumentBuilder
{
    public IReadOnlyList<VectorDocumentDraft> Build(PublicQuestionSource source)
    {
        var kp = string.Join("、", source.KnowledgePoints);
        var payloadBase = new VectorDocumentPayload(
            source.Id,
            VectorDocType.Question,
            source.Subject,
            source.Grade,
            source.QuestionType,
            source.Difficulty,
            source.KnowledgePoints.ToArray(),
            source.WrongRate,
            Truncate(source.Stem, 120));

        var docs = new List<VectorDocumentDraft>
        {
            new(
                source.Id,
                VectorDocType.Question,
                BuildQuestionText(source, kp),
                payloadBase with { DocType = VectorDocType.Question }),
            new(
                source.Id,
                VectorDocType.Solution,
                BuildSolutionText(source, kp),
                payloadBase with { DocType = VectorDocType.Solution }),
            new(
                source.Id,
                VectorDocType.Diagnosis,
                BuildDiagnosisText(source, kp),
                payloadBase with { DocType = VectorDocType.Diagnosis })
        };

        return docs;
    }

    public static long ToPointId(long publicQuestionId, VectorDocType docType) =>
        publicQuestionId * 10 + (byte)docType;

    public static string ComputeHash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes);
    }

    private static string BuildQuestionText(PublicQuestionSource s, string kp) =>
        $"""
        [年级:{s.Grade}][学科:{s.Subject}][知识点:{kp}][题型:{s.QuestionType}]
        题目:{s.Stem}
        """;

    private static string BuildSolutionText(PublicQuestionSource s, string kp) =>
        $"""
        [年级:{s.Grade}][学科:{s.Subject}][知识点:{kp}]
        题目:{s.Stem}
        标准答案:{s.StandardAnswer ?? "暂无"}
        要点:{s.AnswerKeyPoints ?? "暂无"}
        """;

    private static string BuildDiagnosisText(PublicQuestionSource s, string kp)
    {
        var errors = s.ErrorStats.Count == 0
            ? "暂无统计数据"
            : string.Join("；", s.ErrorStats.Select(e => $"{MapErrorType(e.ErrorType)}({e.Count}次)"));

        return $"""
            [年级:{s.Grade}][学科:{s.Subject}][知识点:{kp}]
            题目:{s.Stem}
            常见错因:{errors}
            讲解要点:{s.AnswerKeyPoints ?? "参考标准解法步骤"}
            """;
    }

    private static string MapErrorType(byte t) => t switch
    {
        1 => "概念不清",
        2 => "计算失误",
        3 => "审题偏差",
        4 => "方法不会",
        5 => "步骤遗漏",
        6 => "粗心",
        7 => "知识混淆",
        _ => "其他"
    };

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";
}
