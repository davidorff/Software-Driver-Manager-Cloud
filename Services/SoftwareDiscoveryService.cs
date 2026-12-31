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

    public IReadOnlyList<string> GetDefaultPortableScanRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var commonNames = new[] { "Portable", "PortableApps", "Apps", "Tools", "Utilities", "Programs" };
        var profileCandidates = new[]
        {
            Path.Combine(profile, "Portable"),
            Path.Combine(profile, "PortableApps"),
            Path.Combine(profile, "Apps"),
            Path.Combine(profile, "Tools"),
            Path.Combine(profile, "Utilities"),
            Path.Combine(profile, "Downloads", "Portable"),
            Path.Combine(profile, "Documents", "Portable"),
            Path.Combine(profile, "Desktop", "Portable")
        };
        foreach (var folder in profileCandidates)
        {
            if (Directory.Exists(folder)) roots.Add(Path.GetFullPath(folder));
        }

        foreach (var drive in GetReadyDrives(DriveType.Fixed))
        {
            foreach (var name in commonNames)
            {
                var candidate = Path.Combine(drive.RootDirectory.FullName, name);
                if (Directory.Exists(candidate)) roots.Add(Path.GetFullPath(candidate));
            }
        }
        return roots.ToList();
    }

    public IReadOnlyList<string> GetFixedDriveRoots() => GetReadyDrives(DriveType.Fixed)
        .Select(info => info.RootDirectory.FullName)
        .ToList();

    private static List<DriveInfo> GetReadyDrives(DriveType driveType)
    {
        var ready = new List<DriveInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == driveType && drive.IsReady) ready.Add(drive);
            }
            catch { }
        }
        return ready;
    }

    public IReadOnlyList<string> GetUsbExternalDriveRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var diskSearcher = new System.Management.ManagementObjectSearcher(
                "SELECT DeviceID FROM Win32_DiskDrive WHERE InterfaceType='USB'");
            using var disks = diskSearcher.Get();
            foreach (System.Management.ManagementObject disk in disks)
            {
                try
                {
                    var deviceId = Convert.ToString(disk["DeviceID"]) ?? "";
                    if (deviceId.Length == 0) continue;
                    var escapedDiskId = EscapeWmiKeyValue(deviceId);
                    using var partitionSearcher = new System.Management.ManagementObjectSearcher(
                        $"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='{escapedDiskId}'}} WHERE AssocClass=Win32_DiskDriveToDiskPartition");
                    using var partitions = partitionSearcher.Get();
                    foreach (System.Management.ManagementObject partition in partitions)
                    {
                        try
                        {
                            var partitionId = Convert.ToString(partition["DeviceID"]) ?? "";
                            if (partitionId.Length == 0) continue;
                            var escapedPartitionId = EscapeWmiKeyValue(partitionId);
                            using var logicalSearcher = new System.Management.ManagementObjectSearcher(
                                $"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{escapedPartitionId}'}} WHERE AssocClass=Win32_LogicalDiskToPartition");
                            using var logicalDisks = logicalSearcher.Get();
                            foreach (System.Management.ManagementObject logicalDisk in logicalDisks)
                            {
                                var drive = Convert.ToString(logicalDisk["DeviceID"]);
                                if (!string.IsNullOrWhiteSpace(drive) && Directory.Exists(drive + Path.DirectorySeparatorChar))
                                    roots.Add(drive + Path.DirectorySeparatorChar);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
        catch { }

        foreach (var drive in GetReadyDrives(DriveType.Removable))
        {
            try { roots.Add(drive.RootDirectory.FullName); } catch { }
        }
        return roots.ToList();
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

    public async Task<IReadOnlyList<ManagedItem>> ScanPortableFoldersAsync(
        IEnumerable<string> roots,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() =>
        {
            var results = new Dictionary<string, ManagedItem>(StringComparer.OrdinalIgnoreCase);
            var visited = 0;
            foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pending = new Stack<string>();
                pending.Push(Path.GetFullPath(root));
                var isDriveRoot = string.Equals(Path.GetPathRoot(root), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase);

                while (pending.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var directory = pending.Pop();
                    try
                    {
                        foreach (var exe in Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            visited++;
                            if (visited % 250 == 0) progress?.Report($"포터블 실행 파일 검사 중... {visited:N0}개 확인");
                            var fileName = Path.GetFileNameWithoutExtension(exe);
                            if (IsLikelyInstallerOrHelper(fileName)) continue;

                            try
                            {
                                var info = FileVersionInfo.GetVersionInfo(exe);
                                var productName = FirstNonEmpty(info.ProductName, info.FileDescription, fileName);
                                var publisher = info.CompanyName ?? "";
                                var version = FirstNonEmpty(info.ProductVersion, info.FileVersion, "");
                                var hasIdentity = !string.IsNullOrWhiteSpace(info.ProductName) ||
                                                  !string.IsNullOrWhiteSpace(info.FileDescription) ||
                                                  !string.IsNullOrWhiteSpace(publisher) ||
                                                  !string.IsNullOrWhiteSpace(version);
                                var fullPath = Path.GetFullPath(exe);
                                if (results.ContainsKey(fullPath)) continue;

                                results[fullPath] = new ManagedItem
                                {
                                    Category = ItemCategory.Software,
                                    Origin = SoftwareOrigin.Portable,
                                    Name = productName,
                                    Publisher = publisher,
                                    InstalledVersion = string.IsNullOrWhiteSpace(version) ? "버전 정보 없음" : version,
                                    ProductVersion = version,
                                    Path = fullPath,
                                    NeedsReview = !hasIdentity,
                                    Status = hasIdentity ? "업데이트 원본 확인 전" : "식별 정보 검토 필요"
                                };
                            }
                            catch
                            {
                                // An inaccessible or malformed executable is not a reason to stop the scan.
                            }
                        }

                        foreach (var child in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (isDriveRoot && IsProtectedSystemFolder(child)) continue;
                            try
                            {
                                if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue;
                            }
                            catch { continue; }
                            pending.Push(child);
                        }
                    }
                    catch
                    {
                        // Ignore protected or disconnected folders and continue with the remaining tree.
                    }
                }
            }

            progress?.Report($"포터블 검색 완료: {results.Count:N0}개 프로그램 후보");
            return (IReadOnlyList<ManagedItem>)results.Values.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }, cancellationToken);
    }

    private static bool IsProtectedSystemFolder(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return name.Equals("Windows", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("Program Files", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("ProgramData", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("$WINDOWS.~BT", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("$WinREAgent", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("Recovery", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("AppData", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("Application Data", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("Windows.old", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLikelyInstallerOrHelper(string fileName)
    {
        var name = fileName.ToLowerInvariant();
        return name.StartsWith("unins", StringComparison.Ordinal) ||
               name.StartsWith("setup", StringComparison.Ordinal) ||
               name.StartsWith("install", StringComparison.Ordinal) ||
               name.Contains("uninstaller", StringComparison.Ordinal) ||
               name.Contains("crashpad_handler", StringComparison.Ordinal) ||
               name.Equals("elevate", StringComparison.Ordinal) ||
               name.Equals("updater", StringComparison.Ordinal);
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? "알 수 없음";

    private static string EscapeWmiKeyValue(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
             .Replace("\"", "\\\"", StringComparison.Ordinal)
             .Replace("'", "\\'", StringComparison.Ordinal);
}
