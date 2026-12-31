using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SoftwareDriverManager.Models;

namespace SoftwareDriverManager.Services;

public sealed class DownloadService
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromMinutes(20)
    };

    public async Task<IReadOnlyList<string>> DownloadAsync(ManagedItem item, CancellationToken cancellationToken = default)
    {
        List<string> urls = item.DownloadUrls is { Count: > 0 }
            ? item.DownloadUrls
            : !string.IsNullOrWhiteSpace(item.DownloadUrl)
                ? new List<string> { item.DownloadUrl }
                : new List<string>();
        if (urls.Count == 0) throw new InvalidOperationException("검증된 직접 다운로드 주소가 없습니다.");

        var safeName = SafeFileName(item.Name);
        var downloadRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "SoftwareDriverManager");
        var destinationDirectory = item.Category == ItemCategory.Driver
            ? Path.Combine(downloadRoot, "Drivers", safeName)
            : Path.Combine(downloadRoot, "Software");
        Directory.CreateDirectory(destinationDirectory);

        var savedFiles = new List<string>();
        for (var index = 0; index < urls.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uri = ValidateDownloadUri(urls[index]);
            using var response = await GetHttpsResponseAsync(uri, cancellationToken);
            response.EnsureSuccessStatusCode();

            var suggestedName = response.Content.Headers.ContentDisposition?.FileNameStar ??
                                response.Content.Headers.ContentDisposition?.FileName;
            var fileName = SafeFileName(!string.IsNullOrWhiteSpace(suggestedName)
                ? suggestedName.Trim('"')
                : Path.GetFileName(uri.LocalPath));
            if (string.IsNullOrWhiteSpace(fileName) || fileName == "download")
                fileName = SafeFileName(item.Name) + (urls.Count > 1 ? $"-{index + 1}" : "") + ".bin";
            var destination = Path.Combine(destinationDirectory, fileName);
            var duplicateIndex = 1;
            while (File.Exists(destination))
            {
                var suffix = urls.Count > 1 ? $"-{index + 1}-{duplicateIndex}" : $"-{DateTime.Now:yyyyMMdd-HHmmss}-{duplicateIndex}";
                destination = Path.Combine(destinationDirectory, $"{Path.GetFileNameWithoutExtension(fileName)}{suffix}{Path.GetExtension(fileName)}");
                duplicateIndex++;
            }

            try
            {
                await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
                await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
                    await input.CopyToAsync(output, cancellationToken);

                if (urls.Count == 1 && !string.IsNullOrWhiteSpace(item.DownloadSha256))
                {
                    await using var downloaded = File.OpenRead(destination);
                    var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(downloaded, cancellationToken));
                    if (!actualHash.Equals(item.DownloadSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("다운로드 파일의 SHA-256 해시가 매니페스트와 일치하지 않습니다.");
                }
                savedFiles.Add(destination);
            }
            catch
            {
                try { if (File.Exists(destination)) File.Delete(destination); } catch { }
                throw;
            }
        }
        return savedFiles;
    }

    private static async Task<HttpResponseMessage> GetHttpsResponseAsync(Uri initialUri, CancellationToken cancellationToken)
    {
        var current = ValidateDownloadUri(initialUri.AbsoluteUri);
        for (var redirect = 0; redirect <= 5; redirect++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null) throw new HttpRequestException("다운로드 서버가 유효하지 않은 리디렉션을 반환했습니다.");
                current = ValidateDownloadUri(location.IsAbsoluteUri ? location.AbsoluteUri : new Uri(current, location).AbsoluteUri);
                continue;
            }
            return response;
        }
        throw new HttpRequestException("다운로드 리디렉션 횟수가 너무 많습니다.");
    }

    private static Uri ValidateDownloadUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("보안상 HTTPS 직접 다운로드 주소와 HTTPS 리디렉션만 허용합니다.");
        return uri;
    }

    private static string SafeFileName(string value)
    {
        var candidate = Path.GetFileName(value.Trim().Trim('"'));
        candidate = Regex.Replace(candidate, @"[<>:""/\\|?*\x00-\x1F]", "_").Trim().Trim('.');
        if (string.IsNullOrWhiteSpace(candidate)) return "download";
        return candidate.Length > 140 ? candidate[..140] : candidate;
    }
}
