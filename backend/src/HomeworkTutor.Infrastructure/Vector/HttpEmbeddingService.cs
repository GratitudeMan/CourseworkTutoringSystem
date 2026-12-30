using System.Net.Http.Json;
using System.Text.Json.Serialization;
using HomeworkTutor.Application.Vector;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HomeworkTutor.Infrastructure.Vector;

public class HttpEmbeddingService : IEmbeddingService
{
    private readonly HttpClient _http;
    private readonly EmbeddingOptions _options;
    private readonly ILogger<HttpEmbeddingService> _logger;

    public HttpEmbeddingService(
        HttpClient http,
        IOptions<EmbeddingOptions> options,
        ILogger<HttpEmbeddingService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public int Dimensions => _options.Dimensions;

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var batch = await EmbedBatchAsync([text], ct);
        return batch[0];
    }

    public async Task<IReadOnlyList<float[]>> EmbedBatchAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        if (texts.Count == 0) return [];

        // 本地 Ollama / 内网服务：允许 ApiKey 为空，仍走真请求（避免误用假向量）
        var useReal = !string.IsNullOrWhiteSpace(_options.ApiKey) || IsLocalOrPrivateBaseUrl(_options.BaseUrl);
        if (!useReal)
        {
            _logger.LogWarning(
                "Embedding ApiKey 未配置且 BaseUrl 非本地，使用开发用确定性向量（仅联调）Dimensions={Dim}",
                _options.Dimensions);
            return texts.Select(t => DevHashEmbedding.Create(t, _options.Dimensions)).ToList();
        }

        var baseUrl = _options.BaseUrl.TrimEnd('/');
        var request = new EmbeddingRequest
        {
            Model = _options.Model,
            Input = texts.ToList()
        };

        using var msg = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/v1/embeddings");
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            msg.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ApiKey);
        msg.Content = JsonContent.Create(request);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(msg, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Embedding 请求失败 BaseUrl={BaseUrl} Model={Model}", baseUrl, _options.Model);
            throw;
        }

        if (!response.IsSuccessStatusCode)
        {
            var errBody = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError(
                "Embedding HTTP {Status} Model={Model} Body={Body}",
                (int)response.StatusCode, _options.Model, errBody);
            response.EnsureSuccessStatusCode();
        }

        var body = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken: ct)
                   ?? throw new InvalidOperationException("Embedding 响应为空");

        var vectors = body.Data
            .OrderBy(x => x.Index)
            .Select(x => x.Embedding)
            .ToList();

        if (vectors.Count != texts.Count)
            throw new InvalidOperationException($"Embedding 条数不匹配：请求 {texts.Count}，返回 {vectors.Count}");

        foreach (var v in vectors)
        {
            if (v.Length == 0)
                throw new InvalidOperationException("Embedding 返回空向量");
            if (_options.Dimensions > 0 && v.Length != _options.Dimensions)
            {
                _logger.LogWarning(
                    "Embedding 维度与配置不一致：实际={Actual} 配置={Expected} Model={Model}（将按实际维度入库，请同步修改 Embedding:Dimensions）",
                    v.Length, _options.Dimensions, _options.Model);
            }
        }

        _logger.LogDebug(
            "Embedding OK provider={Provider} model={Model} count={Count} dim={Dim}",
            _options.Provider, _options.Model, vectors.Count, vectors[0].Length);

        return vectors;
    }

    private static bool IsLocalOrPrivateBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return false;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host;
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (host is "127.0.0.1" or "::1") return true;
        if (host.StartsWith("192.168.", StringComparison.Ordinal)) return true;
        if (host.StartsWith("10.", StringComparison.Ordinal)) return true;
        if (System.Net.IPAddress.TryParse(host, out var ip))
        {
            var b = ip.GetAddressBytes();
            if (b.Length == 4 && b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
        }
        return false;
    }

    private sealed class EmbeddingRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = string.Empty;

        [JsonPropertyName("input")]
        public List<string> Input { get; set; } = [];
    }

    private sealed class EmbeddingResponse
    {
        [JsonPropertyName("data")]
        public List<EmbeddingData> Data { get; set; } = [];
    }

    private sealed class EmbeddingData
    {
        [JsonPropertyName("index")]
        public int Index { get; set; }

        [JsonPropertyName("embedding")]
        public float[] Embedding { get; set; } = [];
    }
}

internal static class DevHashEmbedding
{
    public static float[] Create(string text, int dimensions = 1024)
    {
        var dim = Math.Clamp(dimensions <= 0 ? 1024 : dimensions, 8, 8192);
        var vec = new float[dim];
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        for (var i = 0; i < vec.Length; i++)
            vec[i] = (hash[i % hash.Length] / 255f) * 2f - 1f;
        return Normalize(vec);
    }

    private static float[] Normalize(float[] v)
    {
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        if (norm <= 0) return v;
        for (var i = 0; i < v.Length; i++) v[i] /= norm;
        return v;
    }
}
