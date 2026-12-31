namespace SoftwareDriverManager.Models;

public sealed class AppSettings
{
    public List<ManagedItem> ManualItems { get; set; } = [];
    public DateTimeOffset? LastInventoryScanUtc { get; set; }
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public bool AutoScanOnStartup { get; set; } = true;
}
