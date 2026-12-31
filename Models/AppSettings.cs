namespace SoftwareDriverManager.Models;

public sealed class AppSettings
{
    public List<string> PortableScanRoots { get; set; } = [];
    public List<ManagedItem> ManualItems { get; set; } = [];
    public DateTimeOffset? LastInventoryScanUtc { get; set; }
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public bool SearchRemovableDrives { get; set; }
    public bool SearchAllFixedDrives { get; set; } = true;
    public bool AutoScanOnStartup { get; set; } = true;
}
