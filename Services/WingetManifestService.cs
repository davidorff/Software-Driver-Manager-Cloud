using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SoftwareDriverManager.Services;

public sealed record PackageDownloadInfo(
    string LatestVersion,
    string? UpdatePageUrl,
    string? DownloadUrl,
    string? Sha256,
    string? Note);

public sealed class WingetManifestService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SoftwareDriverManager", "0.1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<PackageDownloadInfo> ResolveLatestAsync(
        string packageId,
        string fallbackVersion,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(packageId) || packageId.Contains("..", StringComparison.Ordinal))
            return new PackageDownloadInfo(fallbackVersion, null, null, null, "WinGet 패키지 ID가 유효하지 않습니다.");

        try
        {
            var manifestBase = BuildManifestBase(packageId);
            var directoryUrl = $"https://api.github.com/repos/microsoft/winget-pkgs/contents/{manifestBase}?per_page=100";
            using var directoriesResponse = await Http.GetAsync(directoryUrl, cancellationToken);
            if (directoriesResponse.StatusCode == HttpStatusCode.NotFound)
                return new PackageDownloadInfo(fallbackVersion, null, null, null, "공식 매니페스트를 찾지 못했습니다.");
            directoriesResponse.EnsureSuccessStatusCode();

            using var directoryJson = JsonDocument.Parse(await directoriesResponse.Content.ReadAsStringAsync(cancellationToken));
            var versions = directoryJson.RootElement.EnumerateArray()
                .Where(item => item.TryGetProperty("type", out var type) && type.GetString() == "dir")
                .Select(item => item.TryGetProperty("name", out var name) ? name.GetString() : null)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Cast<string>()
                .ToList();

            // Prefer WinGet's own available-version result; this avoids accidentally selecting a prerelease
            // folder that is numerically higher but was not the update offered to this machine.
            var latestVersion = versions.FirstOrDefault(version =>
                version.Equals(fallbackVersion, StringComparison.OrdinalIgnoreCase));
            latestVersion ??= versions.Aggregate(fallbackVersion,
                (best, candidate) => CompareVersions(candidate, best) > 0 ? candidate : best);
            if (string.IsNullOrWhiteSpace(latestVersion)) latestVersion = fallbackVersion;
            var latestPath = $"{manifestBase}/{Uri.EscapeDataString(latestVersion)}";
            var listingUrl = $"https://api.github.com/repos/microsoft/winget-pkgs/contents/{latestPath}?per_page=100";
            using var listingResponse = await Http.GetAsync(listingUrl, cancellationToken);
            listingResponse.EnsureSuccessStatusCode();
            using var listingJson = JsonDocument.Parse(await listingResponse.Content.ReadAsStringAsync(cancellationToken));

            var fileNames = listingJson.RootElement.EnumerateArray()
                .Where(item => item.TryGetProperty("type", out var type) && type.GetString() == "file")
                .Select(item => item.TryGetProperty("name", out var name) ? name.GetString() : null)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Cast<string>()
                .ToList();
            var installerManifest = fileNames.FirstOrDefault(name => name.Equals(packageId + ".installer.yaml", StringComparison.OrdinalIgnoreCase))
                                    ?? fileNames.FirstOrDefault(name => name.EndsWith(".installer.yaml", StringComparison.OrdinalIgnoreCase));
            var packageManifest = fileNames.FirstOrDefault(name => name.Equals(packageId + ".yaml", StringComparison.OrdinalIgnoreCase))
                                  ?? fileNames.FirstOrDefault(name => name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) &&
                                                                     !name.EndsWith(".installer.yaml", StringComparison.OrdinalIgnoreCase) &&
                                                                     !name.Contains(".locale.", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(installerManifest))
                return new PackageDownloadInfo(latestVersion, BuildManifestPage(latestPath), null, null, "설치 파일 매니페스트가 없습니다.");

            var installerRawUrl = $"https://raw.githubusercontent.com/microsoft/winget-pkgs/master/{latestPath}/{Uri.EscapeDataString(installerManifest)}";
            var installerYaml = await Http.GetStringAsync(installerRawUrl, cancellationToken);
            string? packageYaml = null;
            if (!string.IsNullOrWhiteSpace(packageManifest))
            {
                var packageRawUrl = $"https://raw.githubusercontent.com/microsoft/winget-pkgs/master/{latestPath}/{Uri.EscapeDataString(packageManifest)}";
                packageYaml = await Http.GetStringAsync(packageRawUrl, cancellationToken);
            }
            var pageUrl = (packageYaml is null ? null : ReadYamlValue(packageYaml, "PackageUrl")) ??
                          (packageYaml is null ? null : ReadYamlValue(packageYaml, "PublisherUrl")) ??
                          BuildManifestPage(latestPath);
            var selected = SelectInstallerBlock(installerYaml);
            var downloadUrl = selected is null ? null : ReadYamlValue(selected, "InstallerUrl");
            var sha256 = selected is null ? null : ReadYamlValue(selected, "InstallerSha256");

            var normalizedSha256 = NormalizeSha256(sha256);
            if (!IsHttpsUrl(downloadUrl) || normalizedSha256 is null) downloadUrl = null;
            if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out var pageUri) || pageUri.Scheme is not ("https" or "http"))
                pageUrl = BuildManifestPage(latestPath);

            return new PackageDownloadInfo(latestVersion, pageUrl, downloadUrl, normalizedSha256,
                downloadUrl is null ? "공식 HTTPS 다운로드 URL과 유효한 SHA-256 해시를 함께 확인하지 못했습니다." : null);
        }
        catch (HttpRequestException ex)
        {
            return new PackageDownloadInfo(fallbackVersion, BuildFallbackPage(packageId), null, null, $"공식 매니페스트 조회 실패: {ex.Message}");
        }
        catch (TaskCanceledException)
        {
            return new PackageDownloadInfo(fallbackVersion, BuildFallbackPage(packageId), null, null, "공식 매니페스트 응답 시간이 초과되었습니다.");
        }
        catch (Exception ex)
        {
            return new PackageDownloadInfo(fallbackVersion, BuildFallbackPage(packageId), null, null, $"업데이트 정보를 해석하지 못했습니다: {ex.Message}");
        }
    }

    private static string BuildManifestBase(string packageId)
    {
        var parts = packageId.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) throw new ArgumentException("Package ID is empty.", nameof(packageId));
        var first = packageId[..1].ToLowerInvariant();
        return "manifests/" + first + "/" + string.Join("/", parts.Select(Uri.EscapeDataString));
    }

    private static string BuildManifestPage(string path) => $"https://github.com/microsoft/winget-pkgs/tree/master/{path}";

    private static string? BuildFallbackPage(string packageId)
    {
        try { return BuildManifestPage(BuildManifestBase(packageId)); } catch { return null; }
    }

    private static string? SelectInstallerBlock(string yaml)
    {
        var blocks = Regex.Split(yaml, @"(?=^[ \t]*-[ \t]*Architecture[ \t]*:)", RegexOptions.Multiline)
            .Where(block => block.Contains("InstallerUrl:", StringComparison.OrdinalIgnoreCase)).ToList();
        if (blocks.Count == 0) return null;
        var preferredArchitecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";
        return blocks.FirstOrDefault(block => Regex.IsMatch(block, $@"(?im)^[ \t]*-[ \t]*Architecture[ \t]*:[ \t]*{preferredArchitecture}[ \t]*$"))
               ?? blocks.FirstOrDefault(block => Regex.IsMatch(block, @"(?im)^[ \t]*-[ \t]*Architecture[ \t]*:[ \t]*x86[ \t]*$"))
               ?? blocks[0];
    }

    private static string? ReadYamlValue(string yaml, string key)
    {
        var match = Regex.Match(yaml, $@"(?im)^[ \t]*{Regex.Escape(key)}[ \t]*:[ \t]*(?<value>[^\r\n#]+)");
        if (!match.Success) return null;
        return match.Groups["value"].Value.Trim().Trim('"', '\'');
    }

    private static bool IsHttpsUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static string? NormalizeSha256(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        return Regex.IsMatch(normalized, "^[A-Fa-f0-9]{64}$") ? normalized.ToUpperInvariant() : null;
    }

    private static int CompareVersions(string left, string right)
    {
        var leftMatch = Regex.Match(left, @"\d+(?:\.\d+){0,5}");
        var rightMatch = Regex.Match(right, @"\d+(?:\.\d+){0,5}");
        if (!leftMatch.Success || !rightMatch.Success) return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        var leftParts = leftMatch.Value.Split('.').Select(Parse).ToArray();
        var rightParts = rightMatch.Value.Split('.').Select(Parse).ToArray();
        for (var index = 0; index < Math.Max(leftParts.Length, rightParts.Length); index++)
        {
            var a = index < leftParts.Length ? leftParts[index] : 0;
            var b = index < rightParts.Length ? rightParts[index] : 0;
            if (a != b) return a.CompareTo(b);
        }
        return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static int Parse(string value) => int.TryParse(value, out var number) ? number : 0;
}
