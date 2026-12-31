using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace SoftwareDriverManager.Views;

public sealed class PortableRootsDialog : Window
{
    private readonly ObservableCollection<string> _paths;
    private readonly ListBox _list = new() { MinHeight = 230, SelectionMode = SelectionMode.Single };

    public IReadOnlyList<string> SelectedPaths => _paths.ToList();

    public PortableRootsDialog(IEnumerable<string> paths)
    {
        Title = "포터블 프로그램 검색 경로";
        Width = 650;
        Height = 470;
        MinWidth = 540;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = System.Windows.Media.Brushes.White;

        _paths = new ObservableCollection<string>(paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path => path, StringComparer.OrdinalIgnoreCase));
        _list.ItemsSource = _paths;

        var root = new DockPanel { Margin = new Thickness(22) };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "취소", MinWidth = 88, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => { DialogResult = false; };
        var save = new Button { Content = "저장", MinWidth = 88, Padding = new Thickness(16, 8, 16, 8), IsDefault = true };
        save.Click += (_, _) => { DialogResult = true; };
        footer.Children.Add(cancel);
        footer.Children.Add(save);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var content = new StackPanel();
        content.Children.Add(new TextBlock
        {
            Text = "기본 포터블 위치는 자동 검색됩니다. 아래에는 사용자가 추가한 검색 경로를 관리합니다.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = System.Windows.Media.Brushes.SlateGray,
            Margin = new Thickness(0, 0, 0, 12)
        });
        content.Children.Add(_list);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        var add = new Button { Content = "폴더 추가", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 0) };
        add.Click += AddFolder;
        var remove = new Button { Content = "선택 경로 제거", Padding = new Thickness(12, 7, 12, 7) };
        remove.Click += (_, _) => { if (_list.SelectedItem is string selected) _paths.Remove(selected); };
        actions.Children.Add(add);
        actions.Children.Add(remove);
        content.Children.Add(actions);
        root.Children.Add(content);
        Content = root;
    }

    private void AddFolder(object? sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "포터블 프로그램이 있는 폴더 선택", Multiselect = false };
        if (dialog.ShowDialog(this) != true) return;
        var path = Path.GetFullPath(dialog.FolderName);
        if (!_paths.Contains(path, StringComparer.OrdinalIgnoreCase)) _paths.Add(path);
    }
}
