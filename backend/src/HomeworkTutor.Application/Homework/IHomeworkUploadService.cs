namespace HomeworkTutor.Application.Homework;

public interface IHomeworkUploadService
{
    Task<UploadHomeworkImageResponse> UploadAsync(
        Stream content,
        string fileName,
        string contentType,
        long studentId,
        string publicBaseUrl,
        CancellationToken ct);
}
