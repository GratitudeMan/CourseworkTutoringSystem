namespace HomeworkTutor.Application.Llm;

public record LlmProviderInfoDto(
    string Id,
    string Name,
    string DefaultBaseUrl,
    string DefaultModel,
    string Hint,
    bool SupportsVision,
    IReadOnlyList<string> Models,
    IReadOnlyList<string> BaseUrls,
    /// <summary>当前供应商在本产品中可胜任的能力（面向用户提示）。</summary>
    IReadOnlyList<string> CanDo,
    /// <summary>当前供应商不适合或做不到的能力。</summary>
    IReadOnlyList<string> CannotDo);

public record UserLlmSettingsDto(
    string Provider,
    string ProviderName,
    string? BaseUrl,
    string Model,
    string ApiKeyMasked,
    bool HasApiKey,
    bool Enabled,
    string EffectiveRouteHint);

public record UpsertUserLlmSettingsRequest(
    string Provider,
    string? BaseUrl,
    string Model,
    string? ApiKey,
    bool Enabled = true);

public record TestUserLlmSettingsRequest(
    string? Provider,
    string? BaseUrl,
    string? Model,
    string? ApiKey);

public record LlmConnectionTestResult(
    bool Ok,
    string Provider,
    string Model,
    string Message,
    int? LatencyMs = null);

/// <summary>Server-side only; never return to client.</summary>
public record ResolvedUserLlmCredentials(
    string Provider,
    string BaseUrl,
    string Model,
    string ApiKey);

public interface IUserLlmSettingsService
{
    IReadOnlyList<LlmProviderInfoDto> ListProviders();
    Task<UserLlmSettingsDto?> GetAsync(long userId, CancellationToken ct);
    Task<UserLlmSettingsDto> UpsertAsync(long userId, UpsertUserLlmSettingsRequest request, CancellationToken ct);
    Task DeleteAsync(long userId, CancellationToken ct);
    Task<LlmConnectionTestResult> TestAsync(long userId, TestUserLlmSettingsRequest? request, CancellationToken ct);
    Task<ResolvedUserLlmCredentials?> ResolveEnabledAsync(long userId, CancellationToken ct);
}
