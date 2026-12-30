using HomeworkTutor.Application.Chat;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Chat;

public class SpeechToTextService(
    HttpClient http,
    IOptions<SpeechToTextOptions> options,
    ILogger<SpeechToTextService> logger) : ISpeechToTextService
{
    public async Task<string?> TranscribeAsync(
        Stream audio,
        string fileName,
        string contentType,
        CancellationToken ct)
    {
        var opt = options.Value;
        if (string.Equals(opt.Provider, "mock", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(opt.ApiKey))
        {
            logger.LogInformation("STT mock: no ApiKey / provider=mock");
            // Dev fallback: cannot decode speech without ASR; signal caller
            return null;
        }

        try
        {
            using var form = new MultipartFormDataContent();
            var streamContent = new StreamContent(audio);
            streamContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType);
            form.Add(streamContent, "file", string.IsNullOrWhiteSpace(fileName) ? "audio.webm" : fileName);
            form.Add(new StringContent(opt.Model), "model");
            form.Add(new StringContent("zh"), "language");

            using var req = new HttpRequestMessage(
                HttpMethod.Post,
                $"{opt.BaseUrl.TrimEnd('/')}/v1/audio/transcriptions");
            req.Headers.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", opt.ApiKey);
            req.Content = form;

            var resp = await http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                logger.LogWarning("STT failed {Status}: {Body}", (int)resp.StatusCode, body);
                return null;
            }

            using var doc = System.Text.Json.JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("text", out var text))
                return text.GetString()?.Trim();
            return null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "STT exception");
            return null;
        }
    }
}
