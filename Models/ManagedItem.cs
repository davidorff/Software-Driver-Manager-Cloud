using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SoftwareDriverManager.Models;

public enum ItemCategory
{
    Software,
    Driver
}

public enum SoftwareOrigin
{
    Installed,
    Portable,
    Manual,
    WinGetDiscovered,
    Driver
}

public sealed class ManagedItem : INotifyPropertyChanged
{
    private string _installedVersion = "알 수 없음";
    private string _latestVersion = "확인 전";
    private string _status = "검사 전";
    private string? _updatePageUrl;
    private string? _downloadUrl;
    private string? _downloadSha256;
    private string? _updateSourceId;
    private bool _canDownload;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public ItemCategory Category { get; set; } = ItemCategory.Software;
    public SoftwareOrigin Origin { get; set; } = SoftwareOrigin.Manual;
    public string Name { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Path { get; set; } = "";
    public string ProductVersion { get; set; } = "";
    public string PackageId { get; set; } = "";
    public string UpdateSource { get; set; } = "";
    public string UpdateSourceId
    {
        get => _updateSourceId ?? "";
        set { _updateSourceId = value; OnPropertyChanged(); }
    }
    public string HardwareId { get; set; } = "";
    public string InfName { get; set; } = "";
    public string DeviceClass { get; set; } = "";
    public string DriverDate { get; set; } = "";
    public string UpdateId { get; set; } = "";
    public bool IsManual { get; set; }
    public bool NeedsReview { get; set; }
    public bool CanDownload
    {
        get => _canDownload;
        set { _canDownload = value; OnPropertyChanged(); }
    }
    public List<string> DownloadUrls { get; set; } = [];
    public bool IsSelected { get; set; }
    public string InstalledVersion
    {
        get => _installedVersion;
        set { _installedVersion = value; OnPropertyChanged(); }
    }
    public string LatestVersion
    {
        get => _latestVersion;
        set { _latestVersion = value; OnPropertyChanged(); }
    }
    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }
    public string? UpdatePageUrl
    {
        get => _updatePageUrl;
        set { _updatePageUrl = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanOpenUpdatePage)); }
    }
    public string? DownloadUrl
    {
        get => _downloadUrl;
        set { _downloadUrl = value; OnPropertyChanged(); }
    }
    public string? DownloadSha256
    {
        get => _downloadSha256;
        set { _downloadSha256 = value; OnPropertyChanged(); }
    }

    public bool CanOpenUpdatePage => !string.IsNullOrWhiteSpace(UpdatePageUrl);
    public string CategoryText => Category == ItemCategory.Driver ? "드라이버" : "소프트웨어";
    public string DriverDetails => Category == ItemCategory.Driver
        ? string.Join(" · ", new[] { DeviceClass, string.IsNullOrWhiteSpace(DriverDate) ? "" : "날짜 " + DriverDate, string.IsNullOrWhiteSpace(InfName) ? "" : "INF " + InfName }.Where(value => !string.IsNullOrWhiteSpace(value)))
        : "";
    public string OriginText => Origin switch
    {
        SoftwareOrigin.Installed => "설치형",
        SoftwareOrigin.Portable => "포터블",
        SoftwareOrigin.WinGetDiscovered => "WinGet",
        SoftwareOrigin.Driver => "장치 드라이버",
        _ => "수동 등록"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
