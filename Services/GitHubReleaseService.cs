using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SoftwareDriverManager.Services;

public sealed class GitHubReleaseService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SoftwareDriverManager", "0.1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<PackageDownloadInfo> ResolveLatestAsync(string repository, string installedVersion, CancellationToken cancellationToken = default)
    {
        var parts = repository.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || parts.Any(part => part.Contains("..", StringComparison.Ordinal)))
            return new PackageDownloadInfo(installedVersion, null, null, null, "GitHub 저장소는 owner/repository 형식이어야 합니다.");

        try
        {
            var url = $"https://api.github.com/repos/{Uri.EscapeDataString(parts[0])}/{Uri.EscapeDataString(parts[1])}/releases/latest";
            using var response = await Http.GetAsync(url, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new PackageDownloadInfo(installedVersion, $"https://github.com/{parts[0]}/{parts[1]}/releases", null, null, "최신 정식 Release를 찾지 못했습니다.");
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = json.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() ?? "" : "";
            var htmlUrl = root.TryGetProperty("html_url", out var htmlElement) ? htmlElement.GetString() : null;
            List<JsonElement> assets = root.TryGetProperty("assets", out var assetsElement) ? assetsElement.EnumerateArray().ToList() : new List<JsonElement>();
            var candidates = assets.Select(asset => new
                {
                    Name = asset.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
                    Url = asset.TryGetProperty("browser_download_url", out var download) ? download.GetString() ?? "" : ""
                })
                .Where(asset => IsHttpsUrl(asset.Url) && IsWindowsBinary(asset.Name))
                .OrderByDescending(asset => asset.Name.Contains("x64", StringComparison.OrdinalIgnoreCase) || asset.Name.Contains("win64", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(asset => asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || asset.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var selected = candidates.FirstOrDefault();
            return new PackageDownloadInfo(tag, htmlUrl, selected?.Url, null,
                selected is null ? "Release에 Windows용 실행 파일이 없어 직접 다운로드를 제공할 수 없습니다." : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new PackageDownloadInfo(installedVersion, $"https://github.com/{parts[0]}/{parts[1]}/releases", null, null, $"GitHub Release 조회 실패: {ex.Message}");
        }
    }

    private static bool IsWindowsBinary(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.Contains("source code") || lower.Contains("symbols") || lower.Contains("debug")) return false;
        var extension = Path.GetExtension(lower);
        return extension is ".exe" or ".msi" or ".msix" or ".zip" or ".7z";
    }

    private static bool IsHttpsUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
