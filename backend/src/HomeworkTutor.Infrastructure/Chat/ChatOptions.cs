namespace HomeworkTutor.Infrastructure.Chat;

public class DeepSeekOptions
{
    public const string SectionName = "DeepSeek";
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.deepseek.com";
    public string ChatModel { get; set; } = "deepseek-chat";
}

public class SpeechToTextOptions
{
    public const string SectionName = "SpeechToText";
    /// <summary>openai | mock</summary>
    public string Provider { get; set; } = "mock";
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.openai.com";
    public string Model { get; set; } = "whisper-1";
}
