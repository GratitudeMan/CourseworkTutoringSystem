using SqlSugar;

namespace HomeworkTutor.Domain.Entities;

[SugarTable("UserLlmSettings")]
public class UserLlmSetting
{
    [SugarColumn(IsPrimaryKey = true, IsIdentity = true)]
    public long Id { get; set; }

    public long UserId { get; set; }

    /// <summary>openai | deepseek | qwen | doubao | yuanbao | custom</summary>
    public string Provider { get; set; } = string.Empty;

    public string? BaseUrl { get; set; }

    public string Model { get; set; } = string.Empty;

    public string ApiKeyCipher { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
