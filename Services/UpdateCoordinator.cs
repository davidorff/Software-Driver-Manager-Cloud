using SoftwareDriverManager.Models;
using SoftwareDriverManager.Utils;

namespace SoftwareDriverManager.Services;

public sealed class UpdateCoordinator
{
    private readonly WingetUpdateService _winget = new();
    private readonly WingetManifestService _manifests = new();
    private readonly GitHubReleaseService _github = new();

    public async Task CheckSoftwareUpdatesAsync(IList<ManagedItem> items, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        foreach (var item in items.Where(item => item.Category == ItemCategory.Software))
        {
            item.LatestVersion = "확인 중";
            item.Status = "업데이트 확인 중";
            if (!string.Equals(item.UpdateSource, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                item.CanDownload = false;
                item.DownloadUrl = null;
                item.DownloadUrls = [];
                item.DownloadSha256 = null;
                item.UpdatePageUrl = null;
            }
            else
            {
                item.CanDownload = IsHttpsUrl(item.DownloadUrl);
                item.DownloadUrls = item.CanDownload && item.DownloadUrl is not null ? [item.DownloadUrl] : [];
                if (!item.CanDownload) item.DownloadUrl = null;
            }
        }

        IReadOnlyList<WingetUpdate> available = [];
        var wingetSucceeded = false;
        try
        {
            available = await _winget.GetAvailableUpdatesAsync(cancellationToken);
            wingetSucceeded = true;
        }
        catch (Exception ex)
        {
            progress?.Report("WinGet 업데이트 조회 실패: " + ex.Message);
        }

        var packagesWithUpdates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var update in available)
        {
            cancellationToken.ThrowIfCancellationRequested();
            packagesWithUpdates.Add(update.PackageId);
            var match = FindSoftwareMatch(items, update);
            if (match is { IsManual: true } && !string.IsNullOrWhiteSpace(match.UpdateSource) &&
                (!string.Equals(match.UpdateSource, "WinGet", StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrWhiteSpace(match.PackageId) && !string.Equals(match.PackageId, update.PackageId, StringComparison.OrdinalIgnoreCase))))
            {
                // Respect a user's explicit GitHub/custom/package mapping instead of silently replacing it by a name match.
                continue;
            }
            if (match is null)
            {
                match = new ManagedItem
                {
                    Category = ItemCategory.Software,
                    Origin = SoftwareOrigin.WinGetDiscovered,
                    Name = update.Name,
                    InstalledVersion = string.IsNullOrWhiteSpace(update.InstalledVersion) ? "알 수 없음" : update.InstalledVersion,
                    ProductVersion = update.InstalledVersion,
                    Publisher = update.Source,
                    Status = "WinGet 업데이트 확인됨"
                };
                items.Add(match);
            }

            match.PackageId = update.PackageId;
            match.UpdateSource = "WinGet";
            match.UpdateSourceId = update.PackageId;
            if (string.IsNullOrWhiteSpace(match.ProductVersion) && !string.IsNullOrWhiteSpace(update.InstalledVersion) &&
                !update.InstalledVersion.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                match.ProductVersion = update.InstalledVersion;
                match.InstalledVersion = update.InstalledVersion;
            }
            match.LatestVersion = update.AvailableVersion;
            var versionIsConfirmedNewer = VersionUtil.IsNewer(update.AvailableVersion, match.ProductVersion);
            match.Status = versionIsConfirmedNewer ? "업데이트 필요" : "업데이트 제공 · 버전 확인 필요";
            match.NeedsReview = !versionIsConfirmedNewer;
            progress?.Report($"소프트웨어 업데이트 정보 확인: {update.Name}");
        }

        var manifestTargets = items.Where(item => item.Category == ItemCategory.Software &&
                                                  string.Equals(item.UpdateSource, "WinGet", StringComparison.OrdinalIgnoreCase) &&
                                                  !string.IsNullOrWhiteSpace(item.PackageId) &&
                                                  (item.Status.Contains("업데이트 필요", StringComparison.Ordinal) ||
                                                   item.Status.Contains("업데이트 제공", StringComparison.Ordinal)))
            .ToList();
        using var semaphore = new SemaphoreSlim(3, 3);
        var tasks = manifestTargets.Select(async item =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                var info = await _manifests.ResolveLatestAsync(item.PackageId, item.LatestVersion, cancellationToken);
                if (!string.IsNullOrWhiteSpace(info.LatestVersion)) item.LatestVersion = info.LatestVersion;
                item.UpdatePageUrl = info.UpdatePageUrl;
                item.DownloadUrl = info.DownloadUrl;
                item.DownloadSha256 = info.Sha256;
                item.DownloadUrls = info.DownloadUrl is null ? [] : [info.DownloadUrl];
                var versionIsConfirmedNewer = VersionUtil.IsNewer(item.LatestVersion, item.ProductVersion);
                item.CanDownload = versionIsConfirmedNewer && info.DownloadUrl is not null;
                item.NeedsReview = !versionIsConfirmedNewer;
                item.Status = versionIsConfirmedNewer ? "업데이트 필요" : "업데이트 제공 · 버전 확인 필요";
                if (!item.CanDownload && !string.IsNullOrWhiteSpace(info.Note)) item.Status += " · 직접 다운로드 주소 미확인";
            }
            finally
            {
                semaphore.Release();
            }
        });
        await Task.WhenAll(tasks);

        foreach (var item in items.Where(item => item.Category == ItemCategory.Software &&
                                                 string.Equals(item.UpdateSource, "GitHub", StringComparison.OrdinalIgnoreCase) &&
                                                 !string.IsNullOrWhiteSpace(item.UpdateSourceId)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = await _github.ResolveLatestAsync(item.UpdateSourceId, item.ProductVersion, cancellationToken);
            item.LatestVersion = info.LatestVersion;
            item.UpdatePageUrl = info.UpdatePageUrl;
            var githubUpdateAvailable = VersionUtil.IsNewer(info.LatestVersion, item.ProductVersion);
            item.DownloadUrl = githubUpdateAvailable ? info.DownloadUrl : null;
            item.DownloadUrls = item.DownloadUrl is null ? [] : [item.DownloadUrl];
            item.CanDownload = item.DownloadUrl is not null;
            item.Status = githubUpdateAvailable ? "업데이트 필요" :
                string.IsNullOrWhiteSpace(item.ProductVersion) || string.IsNullOrWhiteSpace(info.LatestVersion)
                    ? "버전 확인 필요 · 업데이트 페이지 확인"
                    : "최신 버전";
            item.NeedsReview = !githubUpdateAvailable && item.Status.Contains("확인 필요", StringComparison.Ordinal);
            if (githubUpdateAvailable && !item.CanDownload) item.Status += " · 직접 다운로드 주소 미확인";
        }

        foreach (var item in items.Where(item => item.Category == ItemCategory.Software && item.Status == "업데이트 확인 중"))
        {
            if (string.Equals(item.UpdateSource, "WinGet", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(item.PackageId))
            {
                item.Status = wingetSucceeded
                    ? (packagesWithUpdates.Contains(item.PackageId) ? "업데이트 제공" : "WinGet 업데이트 없음 · 확인 완료")
                    : "WinGet 조회 실패";
                if (wingetSucceeded && item.Status.StartsWith("WinGet 업데이트 없음", StringComparison.Ordinal)) item.LatestVersion = item.InstalledVersion;
                else if (!wingetSucceeded) item.LatestVersion = "조회 실패";
            }
            else if (string.Equals(item.UpdateSource, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                item.LatestVersion = "수동 확인 필요";
                item.Status = item.CanDownload ? "사용자 지정 다운로드 준비" :
                    item.CanOpenUpdatePage ? "사용자 지정 업데이트 페이지 지정" : "사용자 지정 업데이트 주소 확인 필요";
            }
            else
            {
                item.LatestVersion = "원본 미연결";
                item.Status = "업데이트 원본 미연결";
            }
        }
    }

    private static bool IsHttpsUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;

    private static ManagedItem? FindSoftwareMatch(IEnumerable<ManagedItem> items, WingetUpdate update)
    {
        var packageMatch = items.FirstOrDefault(item =>
            item.Category == ItemCategory.Software && item.PackageId.Equals(update.PackageId, StringComparison.OrdinalIgnoreCase));
        if (packageMatch is not null) return packageMatch;

        var normalized = VersionUtil.NormalizeName(update.Name);
        var nameMatches = items.Where(item => item.Category == ItemCategory.Software &&
                                             VersionUtil.NormalizeName(item.Name) == normalized).ToList();
        if (nameMatches.Count == 1) return nameMatches[0];

        var versionMatches = nameMatches.Where(item =>
            string.IsNullOrWhiteSpace(item.ProductVersion) ||
            item.ProductVersion.Equals(update.InstalledVersion, StringComparison.OrdinalIgnoreCase)).ToList();
        return versionMatches.Count == 1 ? versionMatches[0] : null;
    }
}
