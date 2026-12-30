using HomeworkTutor.Application.Homework;
using Microsoft.Extensions.Logging;

namespace HomeworkTutor.Infrastructure.Analysis;

public class HomeworkUploadService(
    ILocalHomeworkImageStore storage,
    IAnalysisQuotaService analysisQuota,
    ILogger<HomeworkUploadService> logger) : IHomeworkUploadService
{
    public async Task<UploadHomeworkImageResponse> UploadAsync(
        Stream content,
        string fileName,
        string contentType,
        long studentId,
        string publicBaseUrl,
        CancellationToken ct)
    {
        await analysisQuota.EnsureCanUploadAsync(studentId, 1, ct);
        var optimized = await HomeworkImageOptimizer.OptimizeIfImageAsync(content, fileName, contentType, ct);
        await using (optimized.Stream)
        {
            if (optimized.Changed)
            {
                logger.LogInformation(
                    "作业图已压缩 studentId={StudentId} file={File} -> {NewFile}",
                    studentId, fileName, optimized.FileName);
            }

            var stored = await storage.SaveAsync(
                optimized.Stream,
                optimized.FileName,
                optimized.ContentType,
                studentId,
                ct);
            var prefix = storage.GetPublicUrlPrefix();
            var url = $"{publicBaseUrl.TrimEnd('/')}{prefix}/{stored.OssKey}";
            return new UploadHomeworkImageResponse(stored.OssKey, url, stored.SizeBytes, stored.ContentType);
        }
    }
}
