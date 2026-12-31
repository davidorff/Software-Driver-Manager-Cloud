using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using SoftwareDriverManager.Models;

namespace SoftwareDriverManager.Services;

public sealed class SoftwareDiscoveryService
{
    private static readonly string[] UninstallKeyPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    public IReadOnlyList<ManagedItem> ScanInstalledSoftware()
    {
        var results = new Dictionary<string, ManagedItem>(StringComparer.OrdinalIgnoreCase);
        ScanHive(RegistryHive.LocalMachine, RegistryView.Registry64, results);
        ScanHive(RegistryHive.LocalMachine, RegistryView.Registry32, results);
        ScanHive(RegistryHive.CurrentUser, RegistryView.Registry64, results);
        ScanHive(RegistryHive.CurrentUser, RegistryView.Registry32, results);
        ScanCurrentUserAppxPackages(results);
        return results.Values.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void ScanCurrentUserAppxPackages(IDictionary<string, ManagedItem> results)
    {
        const string script = "[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new(); " +
            "$ErrorActionPreference = 'Stop'; " +
            "$packages = @(Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage } | " +
            "Select-Object Name, PackageFullName, Version, Publisher, InstallLocation); " +
            "ConvertTo-Json -InputObject $packages -Compress -Depth 3";

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            }
        };
        process.StartInfo.ArgumentList.Add("-NoLogo");
        process.StartInfo.ArgumentList.Add("-NoProfile");
        process.StartInfo.ArgumentList.Add("-NonInteractive");
        process.StartInfo.ArgumentList.Add("-Command");
        process.StartInfo.ArgumentList.Add(script);

        try
        {
            if (!process.Start()) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var outputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
            process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
            var output = outputTask.GetAwaiter().GetResult();
            _ = errorTask.GetAwaiter().GetResult();
            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output)) return;

            using var document = JsonDocument.Parse(output);
            var entries = document.RootElement.ValueKind == JsonValueKind.Array
                ? document.RootElement.EnumerateArray().ToArray()
                : document.RootElement.ValueKind == JsonValueKind.Object
                    ? new[] { document.RootElement } : Array.Empty<JsonElement>();
            foreach (var package in entries)
            {
                var name = JsonString(package, "Name");
                var fullName = JsonString(package, "PackageFullName");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(fullName)) continue;
                var version = JsonString(package, "Version");
                var publisher = JsonString(package, "Publisher");
                var installLocation = JsonString(package, "InstallLocation");
                var key = "Appx|" + fullName;
                if (results.ContainsKey(key)) continue;
                results[key] = new ManagedItem
                {
                    Category = ItemCategory.Software,
                    Origin = SoftwareOrigin.Installed,
                    Name = name,
                    Publisher = publisher,
                    InstalledVersion = string.IsNullOrWhiteSpace(version) ? "알 수 없음" : version,
                    ProductVersion = version,
                    Path = installLocation,
                    Status = "MSIX/Appx · 업데이트 원본 확인 전"
                };
            }
        }
        catch
        {
            // Appx enumeration can be unavailable on debloated or restricted Windows installations.
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }
    }

    private static string JsonString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString()
            : "";
    }

    private static void ScanHive(RegistryHive hive, RegistryView view, IDictionary<string, ManagedItem> results)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            foreach (var keyPath in UninstallKeyPaths)
            {
                using var uninstallRoot = baseKey.OpenSubKey(keyPath);
                if (uninstallRoot is null) continue;

                foreach (var subKeyName in uninstallRoot.GetSubKeyNames())
                {
                    try
                    {
                        using var appKey = uninstallRoot.OpenSubKey(subKeyName);
                        if (appKey is null) continue;
                        if (Convert.ToInt32(appKey.GetValue("SystemComponent", 0) ?? 0) == 1) continue;
                        if (appKey.GetValue("ParentKeyName") is not null) continue;

                        var releaseType = Convert.ToString(appKey.GetValue("ReleaseType")) ?? "";
                        if (releaseType.Contains("update", StringComparison.OrdinalIgnoreCase) ||
                            releaseType.Contains("hotfix", StringComparison.OrdinalIgnoreCase)) continue;

                        var name = (Convert.ToString(appKey.GetValue("DisplayName")) ?? "").Trim();
                        if (name.Length == 0 || name.Equals("Update for Windows", StringComparison.OrdinalIgnoreCase)) continue;

                        var version = (Convert.ToString(appKey.GetValue("DisplayVersion")) ?? "").Trim();
                        var publisher = (Convert.ToString(appKey.GetValue("Publisher")) ?? "").Trim();
                        var installLocation = (Convert.ToString(appKey.GetValue("InstallLocation")) ?? "").Trim();
                        var uninstallString = (Convert.ToString(appKey.GetValue("UninstallString")) ?? "").Trim();
                        var key = $"{name}|{version}|{publisher}";
                        if (results.ContainsKey(key)) continue;

                        results[key] = new ManagedItem
                        {
                            Category = ItemCategory.Software,
                            Origin = SoftwareOrigin.Installed,
                            Name = name,
                            Publisher = publisher,
                            InstalledVersion = string.IsNullOrWhiteSpace(version) ? "알 수 없음" : version,
                            ProductVersion = version,
                            Path = installLocation.Length > 0 ? installLocation : uninstallString,
                            Status = "업데이트 원본 확인 전"
                        };
                    }
                    catch
                    {
                        // Skip malformed or inaccessible uninstall entries without interrupting inventory.
                    }
                }
            }
        }
        catch
        {
            // A missing registry view is normal on some Windows editions.
        }
    }

}
