namespace HomeworkTutor.Infrastructure.Llm;

public class LlmSettingsOptions
{
    public const string SectionName = "LlmSettings";

    /// <summary>
    /// Base64-encoded 32-byte AES key. If empty, derived from Jwt:SigningKey.
    /// </summary>
    public string EncryptionKey { get; set; } = "";

    public int ChatTimeoutSeconds { get; set; } = 60;
}
