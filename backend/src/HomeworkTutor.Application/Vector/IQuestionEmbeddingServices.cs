namespace HomeworkTutor.Application.Vector;



public interface IQuestionEmbeddingIndexer

{

    Task IndexHomeworkQuestionsAsync(long homeworkId, CancellationToken ct);

}



public interface IQuestionSimilaritySearch

{

    Task<IReadOnlyList<QuestionSimilarityHit>> SearchAsync(

        string text,

        byte? grade,

        byte? questionType,

        string? subject,

        int topK,

        CancellationToken ct);



    /// <summary>

    /// 作业分析专用：同学科全库检索（不限学生）。

    /// imageContentHashes：当前卷面文件 SHA256，用于命中「同一份卷面」的历史题干。

    /// </summary>

    Task<IReadOnlyList<QuestionSimilarityHit>> SearchForHomeworkAnalysisAsync(

        long excludeHomeworkId,

        string? title,

        byte grade,

        string subject,

        string? queryHint,

        IReadOnlyList<string>? imageContentHashes,

        int topK,

        CancellationToken ct);

}



public sealed record QuestionSimilarityHit(

    long EmbeddingId,

    byte SourceType,

    long SourceId,

    float Score,

    string ContentText,

    string? PayloadJson);


