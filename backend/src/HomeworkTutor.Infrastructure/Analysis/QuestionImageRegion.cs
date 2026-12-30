using System.Text.Json;

namespace HomeworkTutor.Infrastructure.Analysis;

internal static class QuestionImageRegion
{
    internal static string? TryGetCropKey(string? imageRegionJson)
    {
        if (string.IsNullOrWhiteSpace(imageRegionJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(imageRegionJson);
            if (!doc.RootElement.TryGetProperty("cropKey", out var el))
                return null;
            var key = el.GetString();
            return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
        }
        catch
        {
            return null;
        }
    }

    internal static string? ToPublicUrl(string? imageRegionJson, string publicUrlPrefix)
    {
        var key = TryGetCropKey(imageRegionJson);
        if (key is null) return null;
        var prefix = publicUrlPrefix.TrimEnd('/');
        return $"{prefix}/{key.TrimStart('/')}";
    }
}
