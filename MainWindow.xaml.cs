using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using SoftwareDriverManager.Models;
using SoftwareDriverManager.Services;
using SoftwareDriverManager.Views;

namespace SoftwareDriverManager;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly SoftwareDiscoveryService _softwareDiscovery = new();
    private readonly DriverDiscoveryService _driverDiscovery = new();
    private readonly UpdateCoordinator _updateCoordinator = new();
    private readonly DownloadService _downloadService = new();
    private readonly ObservableCollection<ManagedItem> _items = [];
    private readonly CollectionViewSource _itemsView;
    private AppSettings _settings;
    private ItemCategory _activeCategory = ItemCategory.Software;
    private bool _isBusy;
    private bool _initializing = true;

    public MainWindow()
    {
        InitializeComponent();
        _settings = _settingsService.Load();
        _itemsView = new CollectionViewSource { Source = _items };
        _itemsView.Filter += ItemsView_Filter;
        ItemsGrid.ItemsSource = _itemsView.View;
        if (_settings.LastUpdateCheckUtc is { } lastUpdate)
            LastCheckText.Text = "마지막 검사: " + lastUpdate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        _initializing = false;
        SetCategory(ItemCategory.Software);
        UpdateCounters();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_settings.AutoScanOnStartup)
            await RefreshInventoryAsync();
        else
            SetStatus("준비 완료. 설치형 프로그램과 주요 제조사 드라이버를 검색하거나 포터블 EXE를 드래그하여 등록하세요.");
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        SaveSettings();
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await RefreshInventoryAsync();

    private async Task RefreshInventoryAsync()
    {
        if (_isBusy) return;
        SetBusy(true);
        SetStatus("설치형 프로그램과 주요 제조사 드라이버를 검색합니다...");
        var progress = new Progress<string>(SetStatus);
        try
        {
            var installedTask = Task.Run(() => _softwareDiscovery.ScanInstalledSoftware());
            var driversTask = _driverDiscovery.ScanDriversAsync(progress);

            await Task.WhenAll(installedTask, driversTask);
            var discovered = installedTask.Result.Concat(driversTask.Result).ToList();
            MergeManualItems(discovered);
            ReplaceAllItems(discovered);
            _settings.LastInventoryScanUtc = DateTimeOffset.UtcNow;
            SaveSettings();
            SetStatus($"검색 완료: 설치형 프로그램 {discovered.Count(item => item.Category == ItemCategory.Software && item.Origin == SoftwareOrigin.Installed):N0}개, 주요 드라이버 {discovered.Count(item => item.Category == ItemCategory.Driver):N0}개, 수동 포터블 {discovered.Count(item => item.Origin == SoftwareOrigin.Portable):N0}개");
        }
        catch (Exception ex)
        {
            SetStatus("검색 중 오류: " + ex.Message);
            MessageBox.Show(this, ex.Message, "검색 오류", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ManualEntryDialog { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is null) return;
        _items.Add(dialog.Result);
        SaveSettings();
        _itemsView.View.Refresh();
        UpdateCounters();
        SetStatus($"'{dialog.Result.Name}' 항목을 수동으로 추가했습니다.");
    }

    private void PortableDropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
            paths.Any(path => string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void PortableDropZone_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        var added = 0;
        var duplicates = 0;
        var rejected = 0;
        foreach (var path in paths.Where(path => string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                if (!File.Exists(path)) { rejected++; continue; }
                var fullPath = Path.GetFullPath(path);
                if (_items.Any(item => item.Category == ItemCategory.Software &&
                    string.Equals(item.Path, fullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    duplicates++;
                    continue;
                }

                var info = FileVersionInfo.GetVersionInfo(fullPath);
                var name = !string.IsNullOrWhiteSpace(info.ProductName) ? info.ProductName.Trim() :
                    !string.IsNullOrWhiteSpace(info.FileDescription) ? info.FileDescription.Trim() :
                    Path.GetFileNameWithoutExtension(fullPath);
                var version = !string.IsNullOrWhiteSpace(info.ProductVersion) ? info.ProductVersion.Trim() :
                    !string.IsNullOrWhiteSpace(info.FileVersion) ? info.FileVersion.Trim() : "";
                var publisher = (info.CompanyName ?? "").Trim();
                var hasIdentity = !string.IsNullOrWhiteSpace(info.ProductName) ||
                    !string.IsNullOrWhiteSpace(info.FileDescription) ||
                    !string.IsNullOrWhiteSpace(publisher) ||
                    !string.IsNullOrWhiteSpace(version);

                _items.Add(new ManagedItem
                {
                    Category = ItemCategory.Software,
                    Origin = SoftwareOrigin.Portable,
                    Name = name,
                    Publisher = publisher,
                    InstalledVersion = string.IsNullOrWhiteSpace(version) ? "버전 정보 없음" : version,
                    ProductVersion = version,
                    Path = fullPath,
                    IsManual = true,
                    NeedsReview = !hasIdentity,
                    Status = hasIdentity ? "포터블 수동 등록 · 업데이트 원본 확인 전" : "포터블 수동 등록 · 식별 정보 검토 필요"
                });
                added++;
            }
            catch { rejected++; }
        }

        if (added > 0) SaveSettings();
        _itemsView.View.Refresh();
        UpdateCounters();
        SetStatus($"포터블 드래그&드롭 처리 완료: {added:N0}개 등록, {duplicates:N0}개 중복, {rejected:N0}개 제외");
        e.Handled = true;
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e) => await CheckUpdatesAsync();

    private async Task CheckUpdatesAsync()
    {
        if (_isBusy) return;
        SetBusy(true);
        SetStatus("소프트웨어와 드라이버 업데이트를 확인합니다...");
        try
        {
            var progress = new Progress<string>(SetStatus);
            var driverTask = _driverDiscovery.ScanDriversAsync(progress);
            await _updateCoordinator.CheckSoftwareUpdatesAsync(_items, progress);
            var freshDrivers = await driverTask;
            var manualDrivers = _items.Where(item => item.Category == ItemCategory.Driver && item.IsManual).ToList();
            var updatedItems = _items.Where(item => item.Category == ItemCategory.Software).ToList();
            foreach (var driver in freshDrivers)
            {
                var manualOverride = manualDrivers.FirstOrDefault(item => HardwareIdsOverlap(item.HardwareId, driver.HardwareId));
                if (manualOverride is not null) ApplyManualDriverSettings(driver, manualOverride);
                updatedItems.Add(driver);
            }
            updatedItems.AddRange(manualDrivers.Where(item =>
                !updatedItems.Any(existing => existing.Category == ItemCategory.Driver && HardwareIdsOverlap(item.HardwareId, existing.HardwareId))));
            ReplaceAllItems(updatedItems);
            _settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            SaveSettings();
            LastCheckText.Text = "마지막 검사: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            SetStatus("업데이트 확인 완료. 공식 업데이트 페이지와 직접 다운로드가 가능한 항목은 목록에 버튼이 표시됩니다.");
        }
        catch (Exception ex)
        {
            SetStatus("업데이트 확인 오류: " + ex.Message);
            MessageBox.Show(this, ex.Message, "업데이트 확인 오류", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { SetBusy(false); }
    }

    private void EditSource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ManagedItem item }) return;
        var dialog = new ManualEntryDialog(item) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Result is null) return;
        item.IsManual = true;
        SaveSettings();
        _itemsView.View.Refresh();
        UpdateCounters();
        SetStatus($"'{item.Name}' 항목의 업데이트 원본 설정을 저장했습니다.");
    }

    private void OpenUpdatePage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ManagedItem item } || string.IsNullOrWhiteSpace(item.UpdatePageUrl)) return;
        try
        {
            if (!Uri.TryCreate(item.UpdatePageUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
                throw new InvalidOperationException("안전하지 않은 업데이트 페이지 주소입니다.");
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "페이지 열기 오류", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        if (_isBusy || sender is not FrameworkElement { Tag: ManagedItem item }) return;
        SetBusy(true);
        try
        {
            SetStatus($"'{item.Name}' 다운로드 중...");
            var files = await _downloadService.DownloadAsync(item);
            var directory = Path.GetDirectoryName(files[0])!;
            MessageBox.Show(this,
                "다운로드가 완료되었습니다.\n\n" + string.Join("\n", files) + "\n\n설치 파일은 자동 실행하지 않았습니다.",
                "다운로드 완료", MessageBoxButton.OK, MessageBoxImage.Information);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
            SetStatus($"다운로드 완료: {files.Count:N0}개 파일 저장");
        }
        catch (Exception ex)
        {
            SetStatus("다운로드 실패: " + ex.Message);
            MessageBox.Show(this, ex.Message, "다운로드 실패", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { SetBusy(false); }
    }

    private void SoftwareTab_Click(object sender, RoutedEventArgs e) => SetCategory(ItemCategory.Software);
    private void DriverTab_Click(object sender, RoutedEventArgs e) => SetCategory(ItemCategory.Driver);

    private void SetCategory(ItemCategory category)
    {
        _activeCategory = category;
        SoftwareTab.Background = category == ItemCategory.Software ? (System.Windows.Media.Brush)FindResource("AccentBrush") : System.Windows.Media.Brushes.White;
        SoftwareTab.Foreground = category == ItemCategory.Software ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.DarkSlateGray;
        DriverTab.Background = category == ItemCategory.Driver ? (System.Windows.Media.Brush)FindResource("AccentBrush") : System.Windows.Media.Brushes.White;
        DriverTab.Foreground = category == ItemCategory.Driver ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.DarkSlateGray;
        CategoryHint.Text = category == ItemCategory.Software
            ? "설치형 프로그램 · 직접 추가한 포터블"
            : "그래픽 · 오디오 · 네트워크 · Bluetooth · 칩셋 · 저장장치 컨트롤러";
        _itemsView.View.Refresh();
        UpdateCounters();
    }

    private void ItemsView_Filter(object? sender, FilterEventArgs e)
    {
        e.Accepted = e.Item is ManagedItem item && item.Category == _activeCategory;
    }

    private void MergeManualItems(List<ManagedItem> discovered)
    {
        foreach (var manual in _settings.ManualItems)
        {
            var existing = discovered.FirstOrDefault(item => item.Category == manual.Category &&
                (manual.Category == ItemCategory.Driver
                    ? HardwareIdsOverlap(item.HardwareId, manual.HardwareId)
                    : !string.IsNullOrWhiteSpace(manual.Path) && string.Equals(item.Path, manual.Path, StringComparison.OrdinalIgnoreCase)));
            if (existing is not null)
            {
                if (manual.Category == ItemCategory.Driver) ApplyManualDriverSettings(existing, manual);
                else ApplyManualSoftwareSettings(existing, manual);
                continue;
            }
            discovered.Add(manual);
        }
    }

    private static void ApplyManualSoftwareSettings(ManagedItem discovered, ManagedItem manual)
    {
        discovered.IsManual = true;
        if (!string.IsNullOrWhiteSpace(manual.Name)) discovered.Name = manual.Name;
        if (!string.IsNullOrWhiteSpace(manual.UpdateSource)) discovered.UpdateSource = manual.UpdateSource;
        discovered.UpdateSourceId = manual.UpdateSourceId;
        discovered.PackageId = manual.PackageId;
        if (string.Equals(manual.UpdateSource, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            discovered.UpdatePageUrl = manual.UpdatePageUrl;
            discovered.DownloadUrl = manual.DownloadUrl;
            discovered.DownloadUrls = manual.DownloadUrls?.ToList() ?? [];
            discovered.DownloadSha256 = manual.DownloadSha256;
            discovered.CanDownload = manual.CanDownload;
            discovered.LatestVersion = manual.LatestVersion;
            discovered.Status = manual.Status;
            discovered.NeedsReview = manual.NeedsReview;
        }
        else
        {
            discovered.UpdatePageUrl = null;
            discovered.DownloadUrl = null;
            discovered.DownloadUrls = [];
            discovered.DownloadSha256 = null;
            discovered.CanDownload = false;
        }
    }

    private static void ApplyManualDriverSettings(ManagedItem discovered, ManagedItem manual)
    {
        discovered.IsManual = true;
        if (!string.IsNullOrWhiteSpace(manual.Name)) discovered.Name = manual.Name;
        if (!string.IsNullOrWhiteSpace(manual.UpdateSource))
            discovered.UpdateSource = manual.UpdateSource;
        if (!string.IsNullOrWhiteSpace(manual.UpdateSourceId))
            discovered.UpdateSourceId = manual.UpdateSourceId;
        if (string.Equals(manual.UpdateSource, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            discovered.UpdatePageUrl = manual.UpdatePageUrl;
            discovered.DownloadUrl = manual.DownloadUrl;
            discovered.DownloadUrls = manual.DownloadUrls?.ToList() ?? [];
            discovered.DownloadSha256 = manual.DownloadSha256;
            discovered.CanDownload = manual.CanDownload;
            discovered.LatestVersion = manual.LatestVersion;
            discovered.Status = manual.Status;
            discovered.NeedsReview = manual.NeedsReview;
        }
    }

    private static bool HardwareIdsOverlap(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        var leftIds = left.Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var rightIds = right.Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return leftIds.Any(leftId => rightIds.Any(rightId => leftId.Equals(rightId, StringComparison.OrdinalIgnoreCase)));
    }

    private void ReplaceAllItems(IEnumerable<ManagedItem> items)
    {
        _items.Clear();
        foreach (var item in items) _items.Add(item);
        _itemsView.View.Refresh();
        UpdateCounters();
    }

    private void UpdateCounters()
    {
        var categoryItems = _items.Where(item => item.Category == _activeCategory).ToList();
        TotalCount.Text = categoryItems.Count.ToString("N0");
        UpdateCount.Text = categoryItems.Count(item => item.Status.Contains("업데이트 필요", StringComparison.Ordinal) || item.Status.Contains("업데이트 제공", StringComparison.Ordinal)).ToString("N0");
        CurrentCount.Text = categoryItems.Count(item => item.Status.Contains("최신", StringComparison.Ordinal) ||
                                                        item.Status.Contains("확인 완료", StringComparison.Ordinal) ||
                                                        item.Status.Contains("제공 업데이트 없음", StringComparison.Ordinal)).ToString("N0");
        ReviewCount.Text = categoryItems.Count(item => item.NeedsReview || item.Status.Contains("미연결", StringComparison.Ordinal) || item.Status.Contains("검토", StringComparison.Ordinal)).ToString("N0");
    }

    private void SetStatus(string text) => StatusText.Text = text;

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        RefreshButton.IsEnabled = !busy;
        AddButton.IsEnabled = !busy;
        UpdateButton.IsEnabled = !busy;
        Mouse.OverrideCursor = busy ? System.Windows.Input.Cursors.Wait : null;
    }

    private void SaveSettings()
    {
        _settings.ManualItems = _items.Where(item => item.IsManual).ToList();
        _settingsService.Save(_settings);
    }
}
