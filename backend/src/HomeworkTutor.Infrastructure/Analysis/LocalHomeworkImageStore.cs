using HomeworkTutor.Application.Homework;

using Microsoft.Extensions.Hosting;

using Microsoft.Extensions.Logging;

using Microsoft.Extensions.Options;
using HomeworkTutor.Domain;



namespace HomeworkTutor.Infrastructure.Analysis;



public interface ILocalHomeworkImageStore

{

    string GetStorageRoot();



    string GetPublicUrlPrefix();



    long GetMaxFileSizeBytes();



    Task<StoredHomeworkImage> SaveAsync(

        Stream content,

        string fileName,

        string contentType,

        long studentId,

        CancellationToken ct);



    Task<IReadOnlyList<LocalImagePayload>> LoadAsync(IEnumerable<string> ossKeys, CancellationToken ct);



    Task<HomeworkMaterialSet> LoadMaterialAsync(IEnumerable<string> ossKeys, CancellationToken ct);

    /// <summary>将 ossKey 解析为本地绝对路径；非法或不存在时返回 null。</summary>
    string? ResolveFullPath(string ossKey);

}



public sealed record StoredHomeworkImage(string OssKey, string FullPath, long SizeBytes, string ContentType);



/// <param name="SourceImageIndex">与作业图片排序一致的全局下标（含未送入模型的无效图占位）。</param>
public sealed record LocalImagePayload(
    string MimeType,
    string Base64Data,
    string FileName,
    int SourceImageIndex = 0);



public class LocalHomeworkImageStore(

    IOptions<StorageOptions> options,

    IHostEnvironment hostEnvironment,

    ILogger<LocalHomeworkImageStore> logger) : ILocalHomeworkImageStore

{

    private static readonly Dictionary<string, string> ExtensionMime = new(StringComparer.OrdinalIgnoreCase)

    {

        [".jpg"] = "image/jpeg",

        [".jpeg"] = "image/jpeg",

        [".png"] = "image/png",

        [".gif"] = "image/gif",

        [".webp"] = "image/webp",

        [".pdf"] = "application/pdf",

        [".doc"] = "application/msword",

        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",

        [".xls"] = "application/vnd.ms-excel",

        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

        [".txt"] = "text/plain"

    };



    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)

    {

        ".jpg", ".jpeg", ".png", ".gif", ".webp"

    };



    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)

    {

        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".txt"

    };



    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)

    {

        "image/jpeg", "image/png", "image/gif", "image/webp",

        "application/pdf",

        "application/msword",

        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",

        "application/vnd.ms-excel",

        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",

        "text/plain",

        "application/octet-stream"

    };



    public string GetStorageRoot()

    {

        var configured = options.Value.LocalRoot;

        return Path.IsPathRooted(configured)

            ? configured

            : Path.GetFullPath(Path.Combine(hostEnvironment.ContentRootPath, configured));

    }



    public string GetPublicUrlPrefix() => options.Value.PublicUrlPrefix.TrimEnd('/');



    public long GetMaxFileSizeBytes() => options.Value.MaxFileSizeBytes;

    public long GetMinFileSizeBytes() => Math.Max(1024, options.Value.MinFileSizeBytes);



    public async Task<StoredHomeworkImage> SaveAsync(

        Stream content,

        string fileName,

        string contentType,

        long studentId,

        CancellationToken ct)

    {

        var root = GetStorageRoot();

        Directory.CreateDirectory(root);



        var safeExt = Path.GetExtension(fileName);

        if (string.IsNullOrWhiteSpace(safeExt) || !ExtensionMime.ContainsKey(safeExt))

            throw new InvalidOperationException("仅支持 jpg/png/gif/webp/pdf/doc/docx/xls/xlsx/txt");



        var resolvedMime = ResolveMimeType(contentType, safeExt);

        if (!AllowedMimeTypes.Contains(resolvedMime) && !ExtensionMime.ContainsKey(safeExt))

            throw new InvalidOperationException($"不支持的 Content-Type: {contentType}");



        var datePart = AppClock.ChinaNow.ToString("yyyyMMdd");

        var ossKey = $"homework/{studentId}/{datePart}/{Guid.NewGuid():N}{safeExt.ToLowerInvariant()}";

        var relative = ossKey.Replace('/', Path.DirectorySeparatorChar);

        var fullPath = Path.GetFullPath(Path.Combine(root, relative));



        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))

            throw new InvalidOperationException("非法存储路径");



        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);



        await using var fileStream = new FileStream(

            fullPath,

            FileMode.CreateNew,

            FileAccess.Write,

            FileShare.None,

            bufferSize: 81920,

            useAsync: true);



        await content.CopyToAsync(fileStream, ct);

        var sizeBytes = fileStream.Length;



        if (sizeBytes <= 0)

            throw new InvalidOperationException("上传文件为空");



        if (sizeBytes < GetMinFileSizeBytes())

        {

            fileStream.Close();

            File.Delete(fullPath);

            throw new InvalidOperationException(
                $"图片过小（{sizeBytes} 字节），无法用于分析。请重新拍摄清晰卷面，勿使用缩略图");

        }



        if (sizeBytes > GetMaxFileSizeBytes())

        {

            fileStream.Close();

            File.Delete(fullPath);

            throw new InvalidOperationException($"文件超过大小限制 {GetMaxFileSizeBytes()} 字节");

        }



        logger.LogInformation("本地文件已保存 ossKey={OssKey} size={SizeBytes} mime={Mime}", ossKey, sizeBytes, resolvedMime);

        return new StoredHomeworkImage(ossKey, fullPath, sizeBytes, resolvedMime);

    }



    public async Task<IReadOnlyList<LocalImagePayload>> LoadAsync(IEnumerable<string> ossKeys, CancellationToken ct)

    {

        var material = await LoadMaterialAsync(ossKeys, ct);

        return material.Images;

    }



    public async Task<HomeworkMaterialSet> LoadMaterialAsync(IEnumerable<string> ossKeys, CancellationToken ct)

    {

        var root = GetStorageRoot();

        var images = new List<LocalImagePayload>();

        var documents = new List<HomeworkDocumentText>();

        var sourceIndex = 0;

        foreach (var ossKey in ossKeys)

        {

            ct.ThrowIfCancellationRequested();

            var currentIndex = sourceIndex++;

            var relative = ossKey.Replace('/', Path.DirectorySeparatorChar);

            var fullPath = Path.GetFullPath(Path.Combine(root, relative));

            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))

            {

                logger.LogWarning("跳过非法 ossKey 路径: {OssKey}", ossKey);

                continue;

            }



            if (!File.Exists(fullPath))

            {

                logger.LogWarning("本地文件不存在: {Path}", fullPath);

                continue;

            }



            var ext = Path.GetExtension(fullPath);

            var fileName = Path.GetFileName(fullPath);



            if (ImageExtensions.Contains(ext))

            {

                if (!ExtensionMime.TryGetValue(ext, out var mimeType))

                {

                    logger.LogWarning("不支持的图片格式: {Path}", fullPath);

                    continue;

                }



                var bytes = await File.ReadAllBytesAsync(fullPath, ct);

                images.Add(new LocalImagePayload(
                    mimeType,
                    Convert.ToBase64String(bytes),
                    fileName,
                    currentIndex));

                continue;

            }



            if (DocumentExtensions.Contains(ext))

            {

                try

                {

                    var text = await Task.Run(() => HomeworkDocumentTextExtractor.Extract(fullPath, ext), ct);

                    documents.Add(new HomeworkDocumentText(fileName, ext.TrimStart('.').ToLowerInvariant(), text));

                }

                catch (Exception ex)

                {

                    logger.LogWarning(ex, "文档文本抽取失败: {Path}", fullPath);

                    throw new InvalidOperationException($"无法解析文档 {fileName}: {ex.Message}", ex);

                }



                continue;

            }



            logger.LogWarning("不支持的文件格式: {Path}", fullPath);

        }



        return new HomeworkMaterialSet(images, documents);

    }



    public string? ResolveFullPath(string ossKey)

    {

        if (string.IsNullOrWhiteSpace(ossKey)) return null;

        var root = GetStorageRoot();

        var relative = ossKey.Replace('/', Path.DirectorySeparatorChar);

        var fullPath = Path.GetFullPath(Path.Combine(root, relative));

        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))

            return null;

        return File.Exists(fullPath) ? fullPath : null;

    }



    private static string ResolveMimeType(string contentType, string extension)

    {

        if (!string.IsNullOrWhiteSpace(contentType)

            && !contentType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)

            && AllowedMimeTypes.Contains(contentType))

            return contentType;



        return ExtensionMime.TryGetValue(extension, out var byExt)

            ? byExt

            : contentType;

    }

}

