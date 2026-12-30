namespace HomeworkTutor.Application.Training;

/// <summary>
/// 按错因/题干结构检索可复用训练题（题库标签或后续 RAG 向量库）。
/// 当前为预留接口：默认空实现，待接入向量检索后在此返回候选。
/// </summary>
public interface IErrorTypedQuestionRetrieval
{
    /// <summary>
    /// 检索与种子错题同错因、同结构的候选题库 Id（不含原题本身）。
    /// </summary>
    Task<IReadOnlyList<long>> FindCandidateBankIdsAsync(
        WrongSeedDto seed,
        byte grade,
        string subject,
        int take,
        CancellationToken ct);
}
