using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace HomeworkTutor.Infrastructure.Analysis;

/// <summary>上传作业图适度缩小，降低视觉 token 与传输耗时。</summary>
public static class HomeworkImageOptimizer
{
    public const int MaxEdgePx = 1600;
    public const int JpegQuality = 85;

    public sealed record OptimizedUpload(Stream Stream, string FileName, string ContentType, bool Changed);

    public static async Task<OptimizedUpload> OptimizeIfImageAsync(
        Stream content,
        string fileName,
        string contentType,
        CancellationToken ct)
    {
        var ext = Path.GetExtension(fileName);
        var isImage = ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                      || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
                      || ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
                      || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase)
                      || contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);

        await using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        if (!isImage || bytes.Length < 2048)
            return new OptimizedUpload(new MemoryStream(bytes), fileName, contentType, Changed: false);

        try
        {
            using var image = Image.Load(bytes);
            var w = image.Width;
            var h = image.Height;
            var maxEdge = Math.Max(w, h);
            if (maxEdge <= MaxEdgePx && bytes.Length <= 900_000)
            {
                // 已够小：仍统一转 JPEG 可再压一档大 PNG
                if (bytes.Length <= 1_200_000 && !ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
                    return new OptimizedUpload(new MemoryStream(bytes), fileName, contentType, Changed: false);
            }

            if (maxEdge > MaxEdgePx)
            {
                var scale = MaxEdgePx / (double)maxEdge;
                var nw = Math.Max(1, (int)Math.Round(w * scale));
                var nh = Math.Max(1, (int)Math.Round(h * scale));
                image.Mutate(x => x.Resize(nw, nh));
            }

            var outMs = new MemoryStream();
            await image.SaveAsJpegAsync(outMs, new JpegEncoder { Quality = JpegQuality }, ct);
            outMs.Position = 0;
            var newName = Path.ChangeExtension(fileName, ".jpg");
            if (string.IsNullOrWhiteSpace(newName))
                newName = "homework.jpg";
            return new OptimizedUpload(outMs, newName, "image/jpeg", Changed: true);
        }
        catch
        {
            return new OptimizedUpload(new MemoryStream(bytes), fileName, contentType, Changed: false);
        }
    }
}
