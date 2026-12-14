using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LaunchDock;

/// <summary>
/// "Select your apps" window: a grid of every app found; click to tick. Used on first run for the
/// whole launcher, and from a group's right-click menu to choose that group's apps.
/// </summary>
public class PickerWindow : Window
{
    static readonly Brush Green = Theme.B("#2FD38B");
    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    readonly HashSet<string> selected;
    readonly WrapPanel grid = new() { Margin = new Thickness(0, 4, 0, 8) };
    readonly TextBlock countText = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 14, Opacity = 0.8 };
    readonly TextBox search = new();
    bool done;
    readonly Group? target;

    public PickerWindow(Group? target = null)
    {
        this.target = target;
        Title = target == null ? "Launch Dock: select your apps" : $"Launch Dock: add apps to {target.Name}";
        Width = 1040; Height = 760; MinWidth = 720; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ThemeMode = ThemeMode.Dark;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }

        // Re-running the picker starts from what's already on the launcher; the very first run starts empty.
        // In group mode it starts from that group's own apps.
        selected = target != null
            ? target.Items.Where(i => !i.StartsWith("combo:")).ToHashSet()
            : Store.S.Groups.SelectMany(g => g.Items).Where(i => !i.StartsWith("combo:")).ToHashSet();

        var root = new DockPanel { Margin = new Thickness(28, 22, 28, 20) };

        var head = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new Image { Source = Icon, Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) });
        titleRow.Children.Add(new TextBlock { Text = target == null ? "Select your apps" : $"Add apps to {target.Name}", FontSize = 26, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(titleRow);
        head.Children.Add(new TextBlock
        {
            Text = target == null
                ? "Click the apps you want on your launcher. You can change this any time in Settings › Apps."
                : $"Tick the apps you want in {target.Name}. Un-tick one to take it out of this group. An app that's already in another group moves here.",
            Opacity = 0.65, Margin = new Thickness(0, 6, 0, 14), TextWrapping = TextWrapping.Wrap,
        });
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var searchWrap = new Grid { MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Left, Width = 380 };
        searchWrap.Children.Add(search);
        var ph = new TextBlock { Text = "Search apps…", Opacity = 0.45, IsHitTestVisible = false, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        searchWrap.Children.Add(ph);
        search.TextChanged += (_, _) => { ph.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Refresh(); };
        bar.Children.Add(searchWrap);
        var browse = new Button { Content = "Browse for an app…", Padding = new Thickness(14, 6, 14, 6) };
        browse.Click += (_, _) => Browse();
        Grid.SetColumn(browse, 1);
        bar.Children.Add(browse);
        head.Children.Add(bar);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var foot = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.Children.Add(countText);
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        var clear = new Button { Content = "Clear", Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0) };
        clear.Click += (_, _) => { selected.Clear(); Refresh(); };
        var ok = new Button { Content = "Done", Padding = new Thickness(26, 7, 26, 7), IsDefault = true };
        if (TryFindResource("AccentButtonStyle") is Style s) ok.Style = s;
        ok.Click += (_, _) => Finish();
        btns.Children.Add(clear);
        btns.Children.Add(ok);
        Grid.SetColumn(btns, 1);
        foot.Children.Add(btns);
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);

        root.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        Closed += (_, _) =>
        {
            App.Picker = null;
            if (!done) { Store.S.SetupDone = true; Store.Save(); }
            App.Dock.ShowLauncher();
        };
        Refresh();
    }

    public void Refresh()
    {
        grid.Children.Clear();
        var q = Store.S.Apps.Values.Where(a => !a.Missing);
        var term = search.Text.Trim();
        if (term.Length > 0) q = q.Where(a => a.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        var apps = q.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (apps.Count == 0)
        {
            grid.Children.Add(new TextBlock
            {
                Text = App.Scanning ? "Finding the apps on your PC…" : "No apps match.",
                FontSize = 16, Opacity = 0.7, Margin = new Thickness(6, 30, 0, 0),
            });
        }
        foreach (var a in apps) grid.Children.Add(Tile(a));
        countText.Text = selected.Count == 1 ? "1 app selected" : $"{selected.Count} apps selected";
    }

    FrameworkElement Tile(AppEntry a)
    {
        bool on = selected.Contains(a.Id);
        var icon = Icons.Load(a.Id);
        FrameworkElement img = icon != null
            ? new Image { Source = icon, Width = 44, Height = 44 }
            : new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(11), Background = Theme.B("#3A3D46"),
                Child = new TextBlock { Text = a.Name[..Math.Min(1, a.Name.Length)].ToUpperInvariant(), FontSize = 20, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(img);
        var stackName = new TextBlock
        {
            Text = a.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 100, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0),
        };
        stack.Children.Add(stackName);
        string tip = a.Name;
        if (target != null && Store.GroupOf(a.Id) is { } other && other != target)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "in " + other.Name, FontSize = 10.5, Opacity = 0.5, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 100,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0),
            });
            tip = $"{a.Name} (in {other.Name}; ticking it moves it to {target.Name})";
        }

        var layer = new Grid();
        layer.Children.Add(stack);
        var tick = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Green,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0),
            Child = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            Visibility = on ? Visibility.Visible : Visibility.Collapsed,
        };
        layer.Children.Add(tick);

        var tileBorder = new Border
        {
            Width = 112, Height = 112, Margin = new Thickness(6), CornerRadius = new CornerRadius(16), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromArgb((byte)(on ? 0x2A : 0x14), 255, 255, 255)),
            BorderBrush = on ? Green : new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)),
            BorderThickness = new Thickness(on ? 2.5 : 1),
            Child = layer, ToolTip = tip,
        };
        tileBorder.MouseEnter += (_, _) => { if (!selected.Contains(a.Id)) tileBorder.Background = new SolidColorBrush(Color.FromArgb(0x24, 255, 255, 255)); };
        tileBorder.MouseLeave += (_, _) => { if (!selected.Contains(a.Id)) tileBorder.Background = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)); };
        tileBorder.MouseLeftButtonUp += (_, _) =>
        {
            bool now = !selected.Contains(a.Id);
            if (now) selected.Add(a.Id); else selected.Remove(a.Id);
            tileBorder.BorderBrush = now ? Green : new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255));
            tileBorder.BorderThickness = new Thickness(now ? 2.5 : 1);
            tileBorder.Background = new SolidColorBrush(Color.FromArgb((byte)(now ? 0x2A : 0x24), 255, 255, 255));
            tick.Visibility = now ? Visibility.Visible : Visibility.Collapsed;
            countText.Text = selected.Count == 1 ? "1 app selected" : $"{selected.Count} apps selected";
        };
        return tileBorder;
    }

    void Browse()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add apps to Launch Dock",
            Filter = "Apps and shortcuts|*.exe;*.lnk;*.url;*.bat;*.cmd;*.appref-ms|All files|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        var added = new List<AppEntry>();
        foreach (var f in dlg.FileNames)
        {
            var a = Scanner.FromFile(f);
            if (!Store.S.Apps.ContainsKey(a.Id)) Store.S.Apps[a.Id] = a;
            selected.Add(a.Id);
            added.Add(Store.S.Apps[a.Id]);
        }
        Store.Save();
        Refresh();
        _ = Sta.Run(() => { foreach (var a in added) Icons.Extract(a, true); }).ContinueWith(_ => Dispatcher.Invoke(() =>
        {
            foreach (var a in added) Icons.Invalidate(a.Id);
            Refresh();
        }));
    }

    void Finish()
    {
        if (this.target is { } only) { FinishGroup(only); return; }
        var onLauncher = Store.S.Groups.SelectMany(g => g.Items).ToHashSet();
        // take off anything that was un-ticked
        foreach (var g in Store.S.Groups) g.Items.RemoveAll(i => !i.StartsWith("combo:") && !selected.Contains(i));
        // add newly ticked apps to the Apps group
        var target = Store.S.Groups.FirstOrDefault(g => g.Name != "Quick Launch") ?? Store.EnsureGroup("Apps", "#4AA3FF");
        foreach (var id in selected.Where(id => !onLauncher.Contains(id) && Store.S.Apps.ContainsKey(id))
                     .OrderBy(id => Store.S.Apps[id].Name, StringComparer.CurrentCultureIgnoreCase))
            target.Items.Add(id);
        foreach (var a in Store.S.Apps.Values) a.IsNew = false;
        Store.S.SetupDone = true;
        Store.Save();
        done = true;
        App.Dock.Rebuild();
        Close();
    }

    void FinishGroup(Group g)
    {
        // take off this group's apps that were un-ticked
        g.Items.RemoveAll(i => !i.StartsWith("combo:") && !selected.Contains(i));
        // add newly ticked apps, moving them out of any other group
        foreach (var id in selected.Where(id => !g.Items.Contains(id) && Store.S.Apps.ContainsKey(id))
                     .OrderBy(id => Store.S.Apps[id].Name, StringComparer.CurrentCultureIgnoreCase))
        {
            foreach (var other in Store.S.Groups) other.Items.Remove(id);
            g.Items.Add(id);
        }
        foreach (var id in selected) if (Store.App(id) is { } a) a.IsNew = false;
        Store.Save();
        done = true;
        App.Dock.Rebuild();
        App.SettingsWin?.Refresh();
        Close();
    }
}
