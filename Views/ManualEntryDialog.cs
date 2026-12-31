using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SoftwareDriverManager.Models;

namespace SoftwareDriverManager.Views;

public sealed class ManualEntryDialog : Window
{
    private readonly ComboBox _category = new() { Width = 260, SelectedIndex = 0 };
    private readonly TextBox _name = new() { MinWidth = 300 };
    private readonly TextBox _version = new() { MinWidth = 300 };
    private readonly TextBox _publisher = new() { MinWidth = 300 };
    private readonly TextBox _path = new() { MinWidth = 300 };
    private readonly TextBox _sourceId = new() { MinWidth = 300 };
    private readonly ComboBox _source = new() { Width = 260, SelectedIndex = 0 };
    private readonly TextBox _pageUrl = new() { MinWidth = 300 };
    private readonly TextBox _downloadUrl = new() { MinWidth = 300 };
    private readonly TextBox _hardwareId = new() { MinWidth = 300 };

    private readonly ManagedItem? _existing;
    public ManagedItem? Result { get; private set; }

    public ManualEntryDialog(ManagedItem? existing = null)
    {
        _existing = existing;
        Title = existing is null ? "프로그램 / 드라이버 수동 추가" : "프로그램 / 드라이버 정보 및 업데이트 원본 수정";
        Width = 620;
        Height = 700;
        MinWidth = 570;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResize;
        Background = System.Windows.Media.Brushes.White;

        _category.Items.Add("소프트웨어");
        _category.Items.Add("드라이버");
        _source.Items.Add("업데이트 원본 없음");
        _source.Items.Add("WinGet 패키지 ID");
        _source.Items.Add("GitHub Releases 저장소");
        _source.Items.Add("사용자 지정 주소");
        _source.Items.Add("Windows Update (자동 검색)");

        if (existing is not null)
        {
            _category.SelectedIndex = existing.Category == ItemCategory.Driver ? 1 : 0;
            _name.Text = existing.Name;
            _version.Text = existing.ProductVersion;
            _publisher.Text = existing.Publisher;
            _path.Text = existing.Path;
            _source.SelectedIndex = string.Equals(existing.UpdateSource, "WinGet", StringComparison.OrdinalIgnoreCase) ? 1 :
                string.Equals(existing.UpdateSource, "GitHub", StringComparison.OrdinalIgnoreCase) ? 2 :
                string.Equals(existing.UpdateSource, "Custom", StringComparison.OrdinalIgnoreCase) ? 3 :
                string.Equals(existing.UpdateSource, "WindowsUpdate", StringComparison.OrdinalIgnoreCase) ? 4 : 0;
            _sourceId.Text = string.IsNullOrWhiteSpace(existing.UpdateSourceId) ? existing.PackageId : existing.UpdateSourceId;
            _pageUrl.Text = existing.UpdatePageUrl ?? "";
            _downloadUrl.Text = existing.DownloadUrl ?? "";
            _hardwareId.Text = existing.HardwareId;
        }

        var root = new DockPanel { Margin = new Thickness(22) };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = new Button { Content = "취소", Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(0, 0, 8, 0), MinWidth = 88 };
        cancel.Click += (_, _) => { DialogResult = false; };
        var save = new Button { Content = existing is null ? "추가" : "저장", Padding = new Thickness(18, 8, 18, 8), MinWidth = 88, IsDefault = true };
        save.Click += (_, _) => SaveAndClose();
        footer.Children.Add(cancel);
        footer.Children.Add(save);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.Children.Add(new TextBlock { Text = existing is null ? "프로그램 또는 드라이버 등록" : "프로그램 또는 드라이버 정보 수정", FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16) });
        AddField(panel, "카테고리", _category);
        AddField(panel, "이름", _name);
        AddField(panel, "현재 버전", _version);
        AddField(panel, "제조사 / 게시자", _publisher);
        var pathRow = new DockPanel();
        var browseFolder = new Button { Content = "폴더", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 0, 0, 0) };
        browseFolder.Click += BrowseProgramFolder;
        DockPanel.SetDock(browseFolder, Dock.Right);
        pathRow.Children.Add(browseFolder);
        var browseExe = new Button { Content = "EXE", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 0, 0, 0) };
        browseExe.Click += BrowseExecutable;
        DockPanel.SetDock(browseExe, Dock.Right);
        pathRow.Children.Add(browseExe);
        pathRow.Children.Add(_path);
        AddField(panel, "실행 파일 또는 프로그램 폴더", pathRow);
        AddField(panel, "업데이트 원본", _source);
        AddField(panel, "패키지 ID 또는 GitHub owner/repo", _sourceId);
        AddField(panel, "업데이트 페이지 주소", _pageUrl);
        AddField(panel, "직접 다운로드 HTTPS 주소", _downloadUrl);
        AddField(panel, "드라이버 하드웨어 ID (선택)", _hardwareId);
        panel.Children.Add(new TextBlock
        {
            Text = "WinGet 예: VideoLAN.VLC    |    GitHub 예: VideoLAN/vlc\nWinGet/GitHub 원본은 소프트웨어에 사용하고, 드라이버는 Windows Update 또는 사용자 지정 HTTPS 주소를 사용합니다. 설치는 자동으로 실행하지 않습니다.",
            Foreground = System.Windows.Media.Brushes.SlateGray,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 14, 0, 0)
        });
        root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    private static void AddField(Panel panel, string label, FrameworkElement control)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 11) };
        stack.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Medium, Margin = new Thickness(0, 0, 0, 4) });
        control.Margin = new Thickness(0);
        stack.Children.Add(control);
        panel.Children.Add(stack);
    }

    private void BrowseExecutable(object? sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "실행 파일 (*.exe)|*.exe|모든 파일 (*.*)|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        _path.Text = dialog.FileName;
        PopulateFromExecutable(dialog.FileName);
    }

    private void BrowseProgramFolder(object? sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "포터블 프로그램 폴더 선택", Multiselect = false };
        if (dialog.ShowDialog(this) != true) return;
        _path.Text = dialog.FolderName;
        try
        {
            var candidate = Directory.EnumerateFiles(dialog.FolderName, "*.exe", SearchOption.TopDirectoryOnly)
                .Where(path => !Path.GetFileNameWithoutExtension(path).StartsWith("unins", StringComparison.OrdinalIgnoreCase))
                .Select(path => new { Path = path, Info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path) })
                .OrderByDescending(entry => !string.IsNullOrWhiteSpace(entry.Info.ProductName))
                .ThenByDescending(entry => !string.IsNullOrWhiteSpace(entry.Info.FileDescription))
                .FirstOrDefault();
            if (candidate is not null) PopulateFromExecutable(candidate.Path);
        }
        catch { }
    }

    private void PopulateFromExecutable(string executablePath)
    {
        if (!string.IsNullOrWhiteSpace(_name.Text)) return;
        var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(executablePath);
        _name.Text = !string.IsNullOrWhiteSpace(info.ProductName) ? info.ProductName :
            !string.IsNullOrWhiteSpace(info.FileDescription) ? info.FileDescription : Path.GetFileNameWithoutExtension(executablePath);
        _version.Text = info.ProductVersion ?? info.FileVersion ?? "";
        _publisher.Text = info.CompanyName ?? "";
    }

    private void SaveAndClose()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, "프로그램 또는 드라이버 이름을 입력해 주세요.", "확인", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var category = _category.SelectedIndex == 1 ? ItemCategory.Driver : ItemCategory.Software;
        var source = _source.SelectedIndex switch
        {
            1 => "WinGet",
            2 => "GitHub",
            3 => "Custom",
            4 => "WindowsUpdate",
            _ => ""
        };
        var download = _downloadUrl.Text.Trim();
        var validDownload = Uri.TryCreate(download, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
        if (source.Length == 0 && (validDownload || !string.IsNullOrWhiteSpace(_pageUrl.Text.Trim()))) source = "Custom";
        if (category == ItemCategory.Driver && (source == "WinGet" || source == "GitHub"))
        {
            MessageBox.Show(this, "WinGet 및 GitHub 자동 업데이트 원본은 현재 소프트웨어 항목에만 적용됩니다. 드라이버는 Windows Update 또는 사용자 지정 HTTPS 주소를 사용해 주세요.", "드라이버 업데이트 원본", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (category == ItemCategory.Software && source == "WindowsUpdate")
        {
            MessageBox.Show(this, "Windows Update 원본은 드라이버 카테고리에서만 사용할 수 있습니다.", "업데이트 원본", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (source == "WinGet" && string.IsNullOrWhiteSpace(_sourceId.Text.Trim()))
        {
            MessageBox.Show(this, "WinGet 패키지 ID를 입력해 주세요.", "업데이트 원본", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (source == "GitHub" && _sourceId.Text.Trim().Split('/', StringSplitOptions.RemoveEmptyEntries).Length != 2)
        {
            MessageBox.Show(this, "GitHub 저장소는 owner/repository 형식으로 입력해 주세요.", "업데이트 원본", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Result = _existing ?? new ManagedItem();
        var previousCategory = Result.Category;
        Result.Category = category;
        if (_existing is null || previousCategory != category)
            Result.Origin = category == ItemCategory.Driver ? SoftwareOrigin.Driver : SoftwareOrigin.Manual;
        Result.Name = name;
        Result.Publisher = _publisher.Text.Trim();
        Result.InstalledVersion = string.IsNullOrWhiteSpace(_version.Text.Trim()) ? "알 수 없음" : _version.Text.Trim();
        Result.ProductVersion = _version.Text.Trim();
        Result.Path = _path.Text.Trim();
        Result.PackageId = source == "WinGet" ? _sourceId.Text.Trim() : "";
        Result.UpdateSource = source;
        Result.UpdateSourceId = _sourceId.Text.Trim();
        Result.UpdatePageUrl = NormalizeHttpUrl(_pageUrl.Text.Trim());
        Result.DownloadUrl = validDownload ? download : null;
        Result.DownloadUrls = validDownload ? [download] : [];
        Result.DownloadSha256 = null;
        Result.CanDownload = validDownload;
        Result.HardwareId = _hardwareId.Text.Trim();
        Result.Status = validDownload ? "수동 등록 · 다운로드 주소 확인" : "업데이트 원본 설정 저장 · 확인 필요";
        Result.IsManual = true;
        // Persist only the metadata override; never execute an installer.
        DialogResult = true;
    }

    private static string? NormalizeHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme is "https" or "http") ? value : null;
}
