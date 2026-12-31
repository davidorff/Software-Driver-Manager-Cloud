using System.Management;
using SoftwareDriverManager.Models;
using SoftwareDriverManager.Utils;

namespace SoftwareDriverManager.Services;

public sealed class DriverDiscoveryService
{
    public async Task<IReadOnlyList<ManagedItem>> ScanDriversAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        return await Task.Run(() => ScanDrivers(progress, cancellationToken), cancellationToken);
    }

    private static IReadOnlyList<ManagedItem> ScanDrivers(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var items = new List<ManagedItem>();
        var byHardwareId = new Dictionary<string, ManagedItem>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DeviceName, Manufacturer, DriverVersion, DriverDate, InfName, DeviceID, HardwareID, IsSigned, DriverProviderName, DeviceClass FROM Win32_PnPSignedDriver");
            using var collection = searcher.Get();
            foreach (ManagementObject device in collection)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var name = ReadString(device, "DeviceName");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var hardwareIds = ReadStringArray(device, "HardwareID");
                    var deviceId = ReadString(device, "DeviceID");
                    var firstHardwareId = hardwareIds.FirstOrDefault() ?? deviceId;
                    var allHardwareIds = hardwareIds.Length > 0 ? string.Join("; ", hardwareIds) : deviceId;
                    var version = ReadString(device, "DriverVersion");
                    var publisher = FirstNonEmpty(ReadString(device, "DriverProviderName"), ReadString(device, "Manufacturer"));
                    var dateRaw = ReadString(device, "DriverDate");
                    var date = ParseWmiDate(dateRaw);
                    var inf = ReadString(device, "InfName");
                    var className = ReadString(device, "DeviceClass");
                    var key = !string.IsNullOrWhiteSpace(deviceId) ? deviceId :
                        !string.IsNullOrWhiteSpace(firstHardwareId) ? firstHardwareId : $"{name}|{version}";
                    if (byHardwareId.ContainsKey(key)) continue;

                    var item = new ManagedItem
                    {
                        Category = ItemCategory.Driver,
                        Origin = SoftwareOrigin.Driver,
                        Name = name,
                        Publisher = publisher,
                        InstalledVersion = string.IsNullOrWhiteSpace(version) ? "알 수 없음" : version,
                        ProductVersion = version,
                        HardwareId = allHardwareIds,
                        InfName = inf,
                        DeviceClass = className,
                        DriverDate = date,
                        Status = "Windows Update 확인 전"
                    };
                    byHardwareId[key] = item;
                    items.Add(item);
                }
                catch
                {
                    // Continue after an individual PnP driver record fails to load.
                }
                finally
                {
                    device.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            progress?.Report("설치된 드라이버 목록을 WMI에서 읽지 못했습니다: " + ex.Message);
        }

        progress?.Report($"설치된 장치 드라이버 {items.Count:N0}개 확인. Windows Update를 조회합니다...");
        var windowsUpdateSucceeded = false;
        try
        {
            AddWindowsUpdateDriverOffers(items, cancellationToken);
            windowsUpdateSucceeded = true;
        }
        catch (Exception ex)
        {
            progress?.Report($"Windows Update 드라이버 조회를 완료하지 못했습니다: {ex.Message}");
        }
        if (windowsUpdateSucceeded)
        {
            foreach (var item in items.Where(item => item.Status == "Windows Update 확인 전"))
                item.Status = "Windows Update 제공 업데이트 없음";
        }

        return items.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void AddWindowsUpdateDriverOffers(List<ManagedItem> items, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
        if (sessionType is null) throw new InvalidOperationException("Windows Update Agent를 사용할 수 없습니다.");

        dynamic? session = null;
        dynamic? searcher = null;
        dynamic? searchResult = null;
        try
        {
            session = Activator.CreateInstance(sessionType);
            if (session is null) throw new InvalidOperationException("Windows Update 세션을 만들지 못했습니다.");
            searcher = session.CreateUpdateSearcher();
            searchResult = searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'");
            dynamic updates = searchResult.Updates;
            var count = (int)updates.Count;

            for (var index = 0; index < count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                dynamic update = updates.Item(index);
                try
                {
                    var title = SafeDynamicString(() => (string?)update.Title) ?? "장치 드라이버 업데이트";
                    var updateId = SafeDynamicString(() => (string?)update.Identity.UpdateID) ?? "";
                    var model = SafeDynamicString(() => (string?)update.DriverModel) ?? "";
                    var manufacturer = SafeDynamicString(() => (string?)update.DriverManufacturer) ?? "";
                    var offeredVersion = SafeDynamicString(() => (string?)update.DriverVersion) ?? "";
                    var hardwareId = SafeDynamicString(() => (string?)update.DriverHardwareID) ?? "";
                    var driverClass = SafeDynamicString(() => (string?)update.DriverClass) ?? "";
                    object? moreInfoUrls = update.MoreInfoUrls;
                    var moreInfo = ReadComStringCollection(moreInfoUrls).FirstOrDefault(url => IsHttpsUrl(url));
                    var downloadUrls = ReadComDownloadUrls(update);

                    var matched = FindMatchingDriver(items, hardwareId, model, manufacturer, out var exactHardwareIdMatch);
                    var matchedToInstalledDevice = matched is not null && exactHardwareIdMatch;
                    if (matched is null)
                    {
                        matched = new ManagedItem
                        {
                            Category = ItemCategory.Driver,
                            Origin = SoftwareOrigin.Driver,
                            Name = string.IsNullOrWhiteSpace(model) ? title : model,
                            Publisher = manufacturer,
                            HardwareId = hardwareId,
                            DeviceClass = driverClass,
                            InstalledVersion = "장치 매칭 확인 필요",
                            Status = "업데이트 후보 · 장치 매칭 검토",
                            NeedsReview = true
                        };
                        items.Add(matched);
                    }

                    matched.LatestVersion = string.IsNullOrWhiteSpace(offeredVersion) ? "Windows Update 제공" : offeredVersion;
                    matched.UpdateId = updateId;
                    matched.UpdateSource = "WindowsUpdate";
                    matched.UpdatePageUrl = IsHttpsUrl(moreInfo) ? moreInfo : BuildCatalogSearchUrl(matched.Name, hardwareId);
                    matched.DownloadUrls = downloadUrls;
                    matched.DownloadUrl = downloadUrls.FirstOrDefault();
                    // Do not offer a direct driver download until Windows Update metadata is tied to an installed device.
                    matched.CanDownload = matchedToInstalledDevice && downloadUrls.Count > 0;
                    if (!matchedToInstalledDevice)
                    {
                        matched.Status = "업데이트 후보 · 장치 매칭 검토";
                        matched.NeedsReview = true;
                    }
                    else if (string.IsNullOrWhiteSpace(offeredVersion) || string.IsNullOrWhiteSpace(matched.ProductVersion))
                    {
                        matched.Status = "드라이버 업데이트 제공 · 버전 검토";
                        matched.NeedsReview = true;
                        matched.CanDownload = false;
                    }
                    else if (VersionUtil.IsNewer(offeredVersion, matched.ProductVersion))
                    {
                        matched.Status = "드라이버 업데이트 필요";
                        matched.NeedsReview = false;
                    }
                    else
                    {
                        matched.Status = "드라이버 업데이트 후보 · 버전 검토";
                        matched.NeedsReview = true;
                        matched.CanDownload = false;
                    }
                }
                catch
                {
                    // A broken update metadata object must not hide other offers.
                }
            }
        }
        finally
        {
            ReleaseComObject(searchResult);
            ReleaseComObject(searcher);
            ReleaseComObject(session);
        }
    }

    private static ManagedItem? FindMatchingDriver(
        IEnumerable<ManagedItem> items,
        string hardwareId,
        string model,
        string manufacturer,
        out bool exactHardwareIdMatch)
    {
        exactHardwareIdMatch = false;
        if (!string.IsNullOrWhiteSpace(hardwareId))
        {
            var exactMatches = items.Where(item => HasExactHardwareId(item.HardwareId, hardwareId)).ToList();
            if (exactMatches.Count == 1)
            {
                exactHardwareIdMatch = true;
                return exactMatches[0];
            }
            if (exactMatches.Count > 1) return null;
        }
        if (!string.IsNullOrWhiteSpace(model))
        {
            var normalizedModel = VersionUtil.NormalizeName(model);
            var normalizedManufacturer = VersionUtil.NormalizeName(manufacturer);
            if (normalizedModel.Length > 0)
            {
                var matches = items.Where(item =>
                {
                    var deviceName = VersionUtil.NormalizeName(item.Name);
                    if (deviceName.Length == 0 ||
                        (!deviceName.Contains(normalizedModel, StringComparison.Ordinal) &&
                         !normalizedModel.Contains(deviceName, StringComparison.Ordinal))) return false;
                    var deviceManufacturer = VersionUtil.NormalizeName(item.Publisher);
                    return normalizedManufacturer.Length == 0 || deviceManufacturer.Length == 0 ||
                           deviceManufacturer.Contains(normalizedManufacturer, StringComparison.Ordinal) ||
                           normalizedManufacturer.Contains(deviceManufacturer, StringComparison.Ordinal);
                }).ToList();
                if (matches.Count == 1) return matches[0];
            }
        }
        return null;
    }

    private static bool HasExactHardwareId(string installedHardwareIds, string offeredHardwareId)
    {
        if (string.IsNullOrWhiteSpace(installedHardwareIds) || string.IsNullOrWhiteSpace(offeredHardwareId)) return false;
        return installedHardwareIds
            .Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(value => value.Equals(offeredHardwareId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> ReadComStringCollection(dynamic collection)
    {
        var values = new List<string>();
        try
        {
            var count = (int)collection.Count;
            for (var index = 0; index < count; index++)
            {
                try
                {
                    var value = Convert.ToString(collection.Item(index));
                    if (!string.IsNullOrWhiteSpace(value)) values.Add(value);
                }
                catch { }
            }
        }
        catch { }
        return values;
    }

    private static List<string> ReadComDownloadUrls(dynamic update)
    {
        var values = new List<string>();
        try
        {
            dynamic contents = update.DownloadContents;
            var count = (int)contents.Count;
            for (var index = 0; index < count; index++)
            {
                try
                {
                    string? url = Convert.ToString((object?)contents.Item(index).DownloadUrl);
                    if (!string.IsNullOrWhiteSpace(url) && IsHttpsUrl(url) && !values.Contains(url, StringComparer.OrdinalIgnoreCase)) values.Add(url);
                }
                catch { }
            }
        }
        catch { }
        return values;
    }

    private static T? SafeDynamicString<T>(Func<T?> getter) where T : class
    {
        try { return getter(); }
        catch { return null; }
    }

    private static string BuildCatalogSearchUrl(string name, string hardwareId)
    {
        var query = string.IsNullOrWhiteSpace(hardwareId) ? name : hardwareId;
        return "https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(query);
    }

    private static bool IsHttpsUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps);

    private static string ReadString(ManagementBaseObject item, string property)
    {
        try { return Convert.ToString(item[property])?.Trim() ?? ""; }
        catch { return ""; }
    }

    private static string[] ReadStringArray(ManagementBaseObject item, string property)
    {
        try
        {
            return item[property] is Array array
                ? array.Cast<object>().Select(value => Convert.ToString(value) ?? "").Where(value => value.Length > 0).ToArray()
                : [];
        }
        catch { return []; }
    }

    private static string ParseWmiDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        try
        {
            var date = ManagementDateTimeConverter.ToDateTime(value);
            return date.ToString("yyyy-MM-dd");
        }
        catch { return value; }
    }

    private static string FirstNonEmpty(params string[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";

    private static void ReleaseComObject(object? value)
    {
        if (value is not null && System.Runtime.InteropServices.Marshal.IsComObject(value))
        {
            try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(value); } catch { }
        }
    }
}
