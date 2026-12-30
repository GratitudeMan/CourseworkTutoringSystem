using HomeworkTutor.Application.Training;
using Microsoft.Extensions.Logging;

namespace HomeworkTutor.Infrastructure.Training;

/// <summary>
/// RAG/错因向量检索占位：始终返回空，后续接入 Qdrant 时替换本实现。
/// TODO(RAG): 用错因 + 题干结构 embedding 检索 QuestionBank / 公共题库候选。
/// </summary>
public sealed class NullErrorTypedQuestionRetrieval(ILogger<NullErrorTypedQuestionRetrieval> logger)
    : IErrorTypedQuestionRetrieval
{
    public Task<IReadOnlyList<long>> FindCandidateBankIdsAsync(
        WrongSeedDto seed,
        byte grade,
        string subject,
        int take,
        CancellationToken ct)
    {
        logger.LogDebug(
            "RAG 检索尚未启用，跳过 seedQ={QuestionId} errorType={ErrorType}",
            seed.QuestionId,
            seed.ErrorType);
        return Task.FromResult<IReadOnlyList<long>>(Array.Empty<long>());
    }
}
