using System.Text.RegularExpressions;

namespace SoftwareDriverManager.Utils;

public static class VersionUtil
{
    private static readonly Regex NumericVersion = new(@"^\s*[vV]?([0-9]+(?:\.[0-9]+){0,5})", RegexOptions.Compiled);

    public static bool IsNewer(string? candidate, string? current)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(current)) return false;
        if (candidate.Equals(current, StringComparison.OrdinalIgnoreCase)) return false;

        var candidateMatch = NumericVersion.Match(candidate);
        var currentMatch = NumericVersion.Match(current);
        if (!candidateMatch.Success || !currentMatch.Success)
            return false;

        var candidateParts = candidateMatch.Groups[1].Value.Split('.').Select(ParsePart).ToArray();
        var currentParts = currentMatch.Groups[1].Value.Split('.').Select(ParsePart).ToArray();
        var length = Math.Max(candidateParts.Length, currentParts.Length);
        for (var i = 0; i < length; i++)
        {
            var left = i < candidateParts.Length ? candidateParts[i] : 0;
            var right = i < currentParts.Length ? currentParts[i] : 0;
            if (left != right) return left > right;
        }

        // When numeric components match, prefer a stable release over a prerelease suffix.
        var candidateSuffix = candidate[candidateMatch.Length..];
        var currentSuffix = current[currentMatch.Length..];
        if (candidateSuffix.Length == 0 && currentSuffix.Length > 0) return true;
        if (candidateSuffix.Length > 0 && currentSuffix.Length == 0) return false;
        return string.Compare(candidateSuffix, currentSuffix, StringComparison.OrdinalIgnoreCase) > 0;
    }

    private static int ParsePart(string value) => int.TryParse(value, out var result) ? result : 0;

    public static string NormalizeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return Regex.Replace(value, "[^A-Za-z0-9가-힣]", "").ToLowerInvariant();
    }
}
