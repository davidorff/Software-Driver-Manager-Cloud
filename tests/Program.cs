using SoftwareDriverManager.Services;
using SoftwareDriverManager.Utils;

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string BuildRow(params (string Value, int Width)[] cells) =>
    string.Join(" ", cells.Select(cell => cell.Value.PadRight(cell.Width)));

var widths = new[] { 19, 21, 9, 11, 8 };
var header = BuildRow(("Name", widths[0]), ("Id", widths[1]), ("Version", widths[2]), ("Available", widths[3]), ("Source", widths[4]));
var separator = string.Join(" ", widths.Select(width => new string('-', width)));
var rows = new[]
{
    BuildRow(("7-Zip", widths[0]), ("7zip.7zip", widths[1]), ("24.09", widths[2]), ("25.00", widths[3]), ("winget", widths[4])),
    BuildRow(("VLC media player", widths[0]), ("VideoLAN.VLC", widths[1]), ("3.0.20", widths[2]), ("3.0.21", widths[3]), ("winget", widths[4]))
};
var parsed = WingetTableParser.ParseAvailableUpdates(string.Join(Environment.NewLine, new[] { header, separator }.Concat(rows)));
Assert(parsed.Count == 2, $"Expected two WinGet updates, received {parsed.Count}.");
Assert(parsed[0].PackageId == "7zip.7zip", "The WinGet package identifier was not parsed correctly.");
Assert(parsed[1].AvailableVersion == "3.0.21", "The available version was not parsed correctly.");
Assert(VersionUtil.IsNewer("10.0.1", "9.99.99"), "Numeric version ordering failed.");
Assert(VersionUtil.IsNewer("2.0", "2.0-rc1"), "Stable release should be newer than a prerelease with the same numeric version.");
Assert(!VersionUtil.IsNewer("1.2.0", "1.2"), "Equivalent numeric versions should not be treated as an update.");
Assert(!VersionUtil.IsNewer("preview", "1.0"), "Unparseable versions must not be compared lexically.");
Console.WriteLine("PASS: WinGet table parsing and version comparison smoke tests.");
