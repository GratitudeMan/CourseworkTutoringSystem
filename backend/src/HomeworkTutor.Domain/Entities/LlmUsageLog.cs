using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("LlmUsageLogs")]
public class LlmUsageLog
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long? UserId { get; set; }

    public long? StudentId { get; set; }

    /// <summary>tutor_chat | homework_analysis | variant_gen | photo_judge | llm_test | embedding</summary>
    public string Feature { get; set; } = string.Empty;

    /// <summary>openai | deepseek | qwen | doubao | yuanbao | custom | cursor | embedding</summary>
    public string Provider { get; set; } = string.Empty;

    public string? Model { get; set; }

    public int? PromptTokens { get; set; }

    public int? CompletionTokens { get; set; }

    public int? TotalTokens { get; set; }

    public int? LatencyMs { get; set; }

    public bool Success { get; set; }

    public string? ErrorMessage { get; set; }

    /// <summary>ChatSession | Homework | TrainingPlan | …</summary>
    public string? RefType { get; set; }

    public long? RefId { get; set; }

    /// <summary>Upstream id e.g. Cursor agent/run id.</summary>
    public string? ExternalId { get; set; }

    /// <summary>作业分析时是否使用了向量相似题简化提示词。</summary>
    public bool VectorSimplified { get; set; }

    /// <summary>向量简化时保存的完整用户提示词。</summary>
    [SugarColumn(IsNullable = true, ColumnDataType = "nvarchar(max)")]
    public string? PromptText { get; set; }

    public DateTime CreatedAt { get; set; }
}
