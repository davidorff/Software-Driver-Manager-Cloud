namespace SoftwareDriverManager.Utils;

public static class DriverScopeFilter
{
    private static readonly HashSet<string> SupportedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "DISPLAY", "MEDIA", "NET", "BLUETOOTH", "SYSTEM", "HDC", "SCSIADAPTER"
    };

    private static readonly string[] ChipsetKeywords =
    [
        "chipset", "smbus", "lpc", "gpio", "serial io", "management engine",
        "mei", "platform", "pci express root", "i2c", "spi", "psp", "system management"
    ];

    public static bool IsSupportedInstalledDriver(
        string deviceClass,
        string provider,
        string manufacturer,
        string deviceName,
        string hardwareIds)
    {
        if (!IsSupportedVendor(provider, manufacturer) || !SupportedClasses.Contains(NormalizeClass(deviceClass)))
            return false;

        if (NormalizeClass(deviceClass).Equals("SYSTEM", StringComparison.OrdinalIgnoreCase))
        {
            var searchable = deviceName + " " + hardwareIds;
            return ChipsetKeywords.Any(keyword => searchable.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        return true;
    }

    public static bool IsSupportedUpdateCandidate(
        string deviceClass,
        string manufacturer,
        string model,
        string title,
        SoftwareDriverManager.Models.ManagedItem installedDriver)
    {
        var vendor = string.IsNullOrWhiteSpace(manufacturer) ? installedDriver.Publisher : manufacturer;
        if (IsMicrosoftOrGenericVendor(vendor)) return false;

        if (string.IsNullOrWhiteSpace(deviceClass))
            return installedDriver.Category == SoftwareDriverManager.Models.ItemCategory.Driver;

        var normalizedClass = NormalizeClass(deviceClass);
        if (!SupportedClasses.Contains(normalizedClass)) return false;
        if (normalizedClass.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase))
        {
            var searchable = model + " " + title;
            return ChipsetKeywords.Any(keyword => searchable.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                   ChipsetKeywords.Any(keyword => (installedDriver.Name + " " + installedDriver.HardwareId)
                       .Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }
        return true;
    }

    private static bool IsSupportedVendor(string provider, string manufacturer)
    {
        var vendor = string.IsNullOrWhiteSpace(provider) ? manufacturer : provider;
        return !string.IsNullOrWhiteSpace(vendor) && !IsMicrosoftOrGenericVendor(vendor);
    }

    private static bool IsMicrosoftOrGenericVendor(string? vendor)
    {
        if (string.IsNullOrWhiteSpace(vendor)) return true;
        return vendor.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) ||
               vendor.Contains("Generic", StringComparison.OrdinalIgnoreCase) ||
               vendor.Contains("Standard", StringComparison.OrdinalIgnoreCase) ||
               vendor.Equals("Unknown", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeClass(string value) => value.Trim().ToUpperInvariant();
}
