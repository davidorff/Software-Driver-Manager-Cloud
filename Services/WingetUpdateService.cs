using System.Diagnostics;
using System.Text.RegularExpressions;

namespace SoftwareDriverManager.Services;

public sealed record WingetUpdate(string Name, string PackageId, string InstalledVersion, string AvailableVersion, string Source);

public sealed class WingetUpdateService
{
    public async Task<IReadOnlyList<WingetUpdate>> GetAvailableUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "winget.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };
        startInfo.ArgumentList.Add("list");
        startInfo.ArgumentList.Add("--upgrade-available");
        startInfo.ArgumentList.Add("--accept-source-agreements");
        startInfo.ArgumentList.Add("--disable-interactivity");
        startInfo.Environment["COLUMNS"] = "320";

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) throw new InvalidOperationException("WinGet 실행을 시작하지 못했습니다.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException("WinGet을 찾을 수 없습니다. Windows 앱 설치 관리자(App Installer)를 설치하거나 업데이트해 주세요.", ex);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            var output = await stdoutTask;
            _ = await stderrTask;
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"WinGet 업데이트 조회가 실패했습니다. 종료 코드: {process.ExitCode}");
            return WingetTableParser.ParseAvailableUpdates(output);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException("WinGet 업데이트 조회 시간이 초과되었습니다.");
        }
    }
}

public static class WingetTableParser
{
    public static IReadOnlyList<WingetUpdate> ParseAvailableUpdates(string output)
    {
        var lines = output.Replace("\r", "").Split('\n');
        var separatorIndex = Array.FindIndex(lines, line => Regex.IsMatch(line, @"^\s*-{3,}(?:\s+-{3,})+\s*$"));
        if (separatorIndex <= 0) return [];

        var separator = lines[separatorIndex];
        var starts = Regex.Matches(separator, @"-{3,}").Select(match => match.Index).ToArray();
        if (starts.Length < 4) return [];

        var results = new List<WingetUpdate>();
        for (var rowIndex = separatorIndex + 1; rowIndex < lines.Length; rowIndex++)
        {
            var row = lines[rowIndex];
            if (string.IsNullOrWhiteSpace(row)) continue;
            if (row.TrimStart().StartsWith("The source", StringComparison.OrdinalIgnoreCase) ||
                row.TrimStart().StartsWith("원본", StringComparison.OrdinalIgnoreCase)) continue;

            var cells = new string[starts.Length];
            for (var column = 0; column < starts.Length; column++)
            {
                var start = starts[column];
                if (start >= row.Length) { cells[column] = ""; continue; }
                var end = column + 1 < starts.Length ? starts[column + 1] : row.Length;
                cells[column] = row[start..Math.Min(end, row.Length)].Trim();
            }

            if (cells.Length < 4) continue;
            var name = cells[0];
            var id = cells[1];
            var current = cells[2];
            var available = cells[3];
            var source = cells.Length > 4 ? cells[4] : "winget";
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id) ||
                id.Equals("Id", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(available) ||
                available.Contains("Unknown", StringComparison.OrdinalIgnoreCase)) continue;

            results.Add(new WingetUpdate(name, id, current, available, source));
        }
        return results;
    }
}
