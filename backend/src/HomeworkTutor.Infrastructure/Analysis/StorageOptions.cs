namespace HomeworkTutor.Infrastructure.Analysis;

public class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>
    /// 本地开发：ossKey 映射到此目录下的相对路径。
    /// </summary>
    public string LocalRoot { get; set; } = "test-data";

    /// <summary>
    /// 静态访问前缀，如 /uploads。
    /// </summary>
    public string PublicUrlPrefix { get; set; } = "/uploads";

    /// <summary>
    /// 单文件最大字节数，默认 15MB。
    /// </summary>
    public long MaxFileSizeBytes { get; set; } = 15 * 1024 * 1024;

    /// <summary>
    /// 单文件最小字节数；过小多为损坏/缩略图，无法分析。
    /// </summary>
    public long MinFileSizeBytes { get; set; } = 8 * 1024;
}
