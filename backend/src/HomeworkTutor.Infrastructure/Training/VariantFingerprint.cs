using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HomeworkTutor.Infrastructure.Training;

internal static partial class VariantFingerprint
{
    public static string Compute(byte questionType, byte errorType, string stem)
    {
        var norm = NormalizeStem(stem);
        var raw = $"{questionType}|{errorType}|{norm}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant()[..32];
    }

    public static string NormalizeStem(string stem)
    {
        if (string.IsNullOrWhiteSpace(stem)) return "";
        var t = stem.Trim().ToLowerInvariant();
        t = NumberRegex().Replace(t, "#");
        t = WhitespaceRegex().Replace(t, "");
        return t;
    }

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
