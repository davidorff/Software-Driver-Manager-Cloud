using System.Text.Json;
using SoftwareDriverManager.Models;

namespace SoftwareDriverManager.Services;

public sealed class SettingsService
{
    private const string LegacySettingsPathName = "SoftwareDriverManager";
    private readonly string _dataDirectory = ResolveWritableDataDirectory();
    private string SettingsPath => Path.Combine(_dataDirectory, "settings.json");

    public string DataDirectory => _dataDirectory;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath)) ?? new AppSettings();

            // One-time migration from the previous LocalAppData location.
            var legacyPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                LegacySettingsPathName, "settings.json");
            if (File.Exists(legacyPath))
            {
                var legacy = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(legacyPath)) ?? new AppSettings();
                Save(legacy);
                return legacy;
            }
        }
        catch
        {
            // A damaged or inaccessible settings file should not prevent the app from starting.
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(_dataDirectory);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        var tempPath = SettingsPath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsPath, overwrite: true);
    }

    private static string ResolveWritableDataDirectory()
    {
        var executableDirectory = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var preferred = Path.Combine(executableDirectory, "Data");
        if (CanWrite(preferred)) return preferred;

        var fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SY Updater");
        if (CanWrite(fallback)) return fallback;

        throw new UnauthorizedAccessException("SY Updater 데이터를 저장할 수 없습니다. 실행 폴더 또는 사용자 AppData 폴더의 쓰기 권한을 확인해 주세요.");
    }

    private static bool CanWrite(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N"));
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
