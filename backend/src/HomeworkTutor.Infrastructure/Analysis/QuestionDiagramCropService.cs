using System.Text.Json;
using HomeworkTutor.Application.Homework;
using Microsoft.Extensions.Logging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;

namespace HomeworkTutor.Infrastructure.Analysis;

public interface IQuestionDiagramCropService
{
    Task<HomeworkAnalysisResult> AttachCropsAsync(
        long studentId,
        IReadOnlyList<HomeworkImageRef> sourceImages,
        HomeworkAnalysisResult result,
        CancellationToken ct);
}

public class QuestionDiagramCropService(
    ILocalHomeworkImageStore imageStore,
    ILogger<QuestionDiagramCropService> logger) : IQuestionDiagramCropService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public async Task<HomeworkAnalysisResult> AttachCropsAsync(
        long studentId,
        IReadOnlyList<HomeworkImageRef> sourceImages,
        HomeworkAnalysisResult result,
        CancellationToken ct)
    {
        if (sourceImages.Count == 0 || result.Questions.Count == 0)
            return result;

        var orderedKeys = sourceImages
            .OrderBy(x => x.SortOrder)
            .Select(x => x.OssKey)
            .ToList();

        // 先丢掉非看图题的区域，再规范化/裁剪
        var figureOnly = result.Questions.Select(q =>
            AnalysisJsonParser.NeedsVisualFigure(q.Stem, q.DiagramDescription)
                ? q
                : q with { ImageRegion = null, DiagramDescription = null, CropImageKey = null }).ToList();

        var before = figureOnly.Count(x => x.ImageRegion is not null);
        var normalized = ImageRegionNormalizer.Normalize(figureOnly);
        var after = normalized.Count(x => x.ImageRegion is not null);
        logger.LogInformation(
            "看图题切图 questions={Count} figureRegion {Before}->{After}",
            normalized.Count,
            before,
            after);

        var updated = new List<AnalyzedQuestionDto>(normalized.Count);
        foreach (var q in normalized)
        {
            ct.ThrowIfCancellationRequested();
            updated.Add(await AttachOneAsync(studentId, orderedKeys, q, ct));
        }

        return result with { Questions = updated };
    }

    private async Task<AnalyzedQuestionDto> AttachOneAsync(
        long studentId,
        IReadOnlyList<string> orderedKeys,
        AnalyzedQuestionDto q,
        CancellationToken ct)
    {
        if (!AnalysisJsonParser.NeedsVisualFigure(q.Stem, q.DiagramDescription))
            return q with { ImageRegion = null, DiagramDescription = null, CropImageKey = null };

        if (q.ImageRegion is null)
            return q;

        var srcIndex = q.ImageRegion.SourceImageIndex;
        if (srcIndex < 0 || srcIndex >= orderedKeys.Count)
        {
            logger.LogWarning(
                "切图 sourceImageIndex 越界 qNo={QuestionNo} index={Index} count={Count}，跳过",
                q.QuestionNo, srcIndex, orderedKeys.Count);
            return q;
        }

        var sourceKey = orderedKeys[srcIndex];
        string? cropKey;
        try
        {
            cropKey = await CropAndSaveAsync(studentId, sourceKey, q.QuestionNo, q.ImageRegion, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "切图失败 qNo={QuestionNo}，跳过配图", q.QuestionNo);
            return q;
        }

        var regionJson = JsonSerializer.Serialize(new
        {
            sourceImageIndex = srcIndex,
            x = q.ImageRegion.X,
            y = q.ImageRegion.Y,
            w = q.ImageRegion.Width,
            h = q.ImageRegion.Height,
            cropKey,
            fullPage = false,
            layout = "banded"
        }, JsonOptions);

        return q with { CropImageKey = cropKey, ImageRegionJson = regionJson };
    }

    private async Task<string> CropAndSaveAsync(
        long studentId,
        string sourceOssKey,
        int questionNo,
        ImageRegionDto region,
        CancellationToken ct)
    {
        var fullPath = imageStore.ResolveFullPath(sourceOssKey)
                       ?? throw new FileNotFoundException("源作业图不存在", sourceOssKey);

        await using var input = File.OpenRead(fullPath);
        using var image = await Image.LoadAsync(input, ct);

        var px = (int)Math.Floor(region.X * image.Width);
        var py = (int)Math.Floor(region.Y * image.Height);
        var pw = (int)Math.Ceiling(region.Width * image.Width);
        var ph = (int)Math.Ceiling(region.Height * image.Height);

        // 像素边距：左右/顶轻微；底部少留，避免把下一题图裁进来
        var padX = Math.Max(2, (int)(pw * 0.01));
        var padTop = Math.Max(2, (int)(ph * 0.015));
        var padBottom = Math.Max(3, (int)(ph * 0.03));
        // 框已偏高时不再向下加 pad
        if (region.Height >= 0.28)
            padBottom = Math.Max(2, (int)(ph * 0.015));
        px = Math.Max(0, px - padX);
        py = Math.Max(0, py - padTop);
        pw = Math.Min(image.Width - px, pw + padX * 2);
        ph = Math.Min(image.Height - py, ph + padTop + padBottom);

        if (pw < 16 || ph < 16)
            throw new InvalidOperationException("裁剪区域过小");

        image.Mutate(ctx => ctx.Crop(new Rectangle(px, py, pw, ph)));

        await using var ms = new MemoryStream();
        await image.SaveAsync(ms, new PngEncoder(), ct);
        ms.Position = 0;

        var stored = await imageStore.SaveAsync(
            ms,
            $"q{questionNo}-diagram.png",
            "image/png",
            studentId,
            ct);

        logger.LogInformation(
            "切图已保存 cropKey={CropKey} qNo={QuestionNo} region=({X:F3},{Y:F3},{W:F3},{H:F3}) px={PW}x{PH}",
            stored.OssKey, questionNo, region.X, region.Y, region.Width, region.Height, pw, ph);

        return stored.OssKey;
    }
}
