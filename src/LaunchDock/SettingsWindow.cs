using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Shapes = System.Windows.Shapes;

namespace LaunchDock;

public class SettingsWindow : Window
{
    static readonly string[] Pages = { "Appearance", "Apps", "Groups", "Combos", "Behaviour", "About" };
    static readonly string[] PageGlyphs = { "", "", "", "", "", "" };
    static readonly string[] GroupColors = { "#4AA3FF", "#2FD38B", "#FFB020", "#FF5BD6", "#A78BFA", "#FF5A5A", "#38BDF8", "#F97316" };
    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    readonly ListBox nav;
    readonly ContentControl host;
    string current = "Appearance";
    string appSearch = "", appFilter = "All apps";
    string? selectedCombo;
    bool suppressNav;

    public SettingsWindow(string start)
    {
        Title = "Launch Dock Settings";
        Width = 1000; Height = 700; MinWidth = 860; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ThemeMode = ThemeMode.Dark;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new DockPanel { Background = new SolidColorBrush(Color.FromArgb(0x22, 0, 0, 0)) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 22, 0, 18) };
        title.Children.Add(new Image { Source = Icon, Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) });
        title.Children.Add(new TextBlock { Text = "Settings", FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(title, Dock.Top);
        left.Children.Add(title);
        nav = new ListBox { Margin = new Thickness(8, 0, 8, 8), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        for (int i = 0; i < Pages.Length; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = PageGlyphs[i], FontFamily = IconFont, Margin = new Thickness(2, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = Pages[i], VerticalAlignment = VerticalAlignment.Center });
            nav.Items.Add(new ListBoxItem { Content = row, Tag = Pages[i], Padding = new Thickness(10, 8, 10, 8) });
        }
        nav.SelectionChanged += (_, _) => { if (!suppressNav && nav.SelectedItem is ListBoxItem li) ShowPage((string)li.Tag); };
        left.Children.Add(nav);
        grid.Children.Add(left);

        host = new ContentControl { Margin = new Thickness(30, 22, 30, 20) };
        Grid.SetColumn(host, 1);
        grid.Children.Add(host);
        Content = grid;

        Closed += (_, _) => { App.SettingsWin = null; if (!App.Exiting && !Updater.Busy) App.Dock.ShowLauncher(); };
        ShowPage(start);
    }

    public void Refresh() => ShowPage(current);

    public void ShowPage(string name)
    {
        current = Pages.Contains(name) ? name : "Appearance";
        suppressNav = true;
        nav.SelectedIndex = Array.IndexOf(Pages, current);
        suppressNav = false;
        host.Content = current switch
        {
            "Apps" => AppsPage(),
            "Groups" => GroupsPage(),
            "Combos" => CombosPage(),
            "Behaviour" => BehaviourPage(),
            "About" => AboutPage(),
            _ => AppearancePage(),
        };
    }

    static void Changed(bool rebuild = true)
    {
        Store.Save();
        if (rebuild) App.Dock.Rebuild();
    }

    // ---------- helpers ----------

    static StackPanel Header(string title, string sub)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        sp.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.SemiBold });
        sp.Children.Add(new TextBlock { Text = sub, Opacity = 0.65, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        return sp;
    }

    static TextBlock Section(string t) => new() { Text = t.ToUpperInvariant(), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Opacity = 0.6, Margin = new Thickness(0, 18, 0, 8) };

    static FrameworkElement Row(string label, FrameworkElement control, string? hint = null)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2), MinHeight = 46 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = label, FontSize = 14 });
        if (hint != null) sp.Children.Add(new TextBlock { Text = hint, FontSize = 12, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 16, 0) });
        g.Children.Add(sp);
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, 1);
        g.Children.Add(control);
        return new Border { Child = g, BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 4, 0, 4) };
    }

    static ComboBox Choice(IEnumerable<string> items, string selected, Action<string> onChange, double width = 190)
    {
        var cb = new ComboBox { Width = width };
        foreach (var i in items) cb.Items.Add(i);
        cb.SelectedItem = cb.Items.Contains(selected) ? selected : cb.Items.Count > 0 ? cb.Items[0] : null;
        cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is string s) onChange(s); };
        return cb;
    }

    static CheckBox Toggle(bool value, Action<bool> onChange)
    {
        var c = new CheckBox { IsChecked = value, Content = value ? "On" : "Off", MinWidth = 70 };
        c.Checked += (_, _) => { c.Content = "On"; onChange(true); };
        c.Unchecked += (_, _) => { c.Content = "Off"; onChange(false); };
        return c;
    }

    Button Btn(string text, Action act, bool accent = false, string? glyph = null)
    {
        object content = text;
        if (glyph != null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = glyph, FontFamily = IconFont, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            content = sp;
        }
        var b = new Button { Content = content, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        if (accent && TryFindResource("AccentButtonStyle") is Style s) b.Style = s;
        b.Click += (_, _) => act();
        return b;
    }

    Button IconBtn(string glyph, string tip, Action act)
    {
        var b = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 13 },
            ToolTip = tip, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(4, 0, 0, 0),
        };
        b.Click += (_, _) => act();
        return b;
    }

    static FrameworkElement IconImage(string id, string name, double size = 26)
    {
        var src = Icons.Load(id);
        if (src != null)
        {
            var img = new Image { Source = src, Width = size, Height = size };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(6), Background = Theme.B("#3A3D46"),
            Child = new TextBlock { Text = name.Length > 0 ? name[..1] : "?", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold },
        };
    }

    static ScrollViewer Scroll(UIElement content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0) };

    // ---------- Appearance ----------

    /// <summary>
    /// A global setting that groups can override. Says which groups have their own value, with a link to put
    /// them back on the global one; if every group has its own, the global control is greyed out.
    /// </summary>
    /// <summary>A row of colour swatches for the "Solid colour" tile background.</summary>
    public static FrameworkElement SolidSwatchRow(string current, Action<string> pick)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var hex in Group.SolidSwatches)
        {
            var h = hex;
            var b = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(5, 0, 0, 0), Cursor = Cursors.Hand,
                Background = Theme.B(hex), BorderThickness = new Thickness(2),
                BorderBrush = hex.Equals(current, StringComparison.OrdinalIgnoreCase) ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)),
                ToolTip = hex,
            };
            b.MouseLeftButtonUp += (_, _) => pick(h);
            row.Children.Add(b);
        }
        return row;
    }

    FrameworkElement Overridable(string label, FrameworkElement control, string? hint, Func<Group, bool> overrides)
    {
        var own = Store.S.Groups.Where(overrides).ToList();
        if (own.Count == 0) return Row(label, control, hint);
        bool all = own.Count == Store.S.Groups.Count;
        if (all) { control.IsEnabled = false; control.Opacity = 0.45; }
        var note = all
            ? "Every group has its own setting, so this isn't used right now."
            : $"Not used by {string.Join(", ", own.Select(g => g.Name))}: {(own.Count == 1 ? "that group has its" : "those groups have their")} own.";
        var stack = new StackPanel();
        stack.Children.Add(Row(label, control, (hint != null ? hint + "\n" : "") + note));
        var link = new TextBlock
        {
            Text = own.Count == 1 ? $"Use the global setting in {own[0].Name}" : "Use the global setting in all groups",
            Foreground = Theme.B("#4AA3FF"), Cursor = Cursors.Hand, FontSize = 12, Margin = new Thickness(0, 4, 0, 8),
            TextDecorations = TextDecorations.Underline,
        };
        link.MouseLeftButtonUp += (_, _) =>
        {
            foreach (var g in own)
            {
                if (label == "Tile style") g.TileStyle = null;
                else if (label == "Tile size") g.TilePx = null;
                else if (label == "Tile colour") { g.TileColour = null; g.SolidColour = null; }
                else g.ShowNames = null;
            }
            Changed(); Refresh();
        };
        stack.Children.Add(link);
        return stack;
    }

    System.Windows.Threading.DispatcherTimer? sizeTimer;

    FrameworkElement TileSizeSlider()
    {
        var s = Store.S;
        var label = new TextBlock { Width = 60, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, Margin = new Thickness(0, 0, 10, 0) };
        var slider = new Slider
        {
            Minimum = Store.MinTile, Maximum = Store.MaxTile, Value = Store.TilePx(), Width = 260,
            SmallChange = 2, LargeChange = 16, IsSnapToTickEnabled = true, TickFrequency = 2, VerticalAlignment = VerticalAlignment.Center,
        };
        void Show() => label.Text = $"{(int)slider.Value} px";
        Show();
        slider.ValueChanged += (_, _) =>
        {
            Show();
            s.TilePx = (int)slider.Value;
            // Rebuilding the launcher on every pixel of a drag is wasteful, so wait for a short pause.
            sizeTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            sizeTimer.Stop();
            sizeTimer.Tick -= SizeTick;
            sizeTimer.Tick += SizeTick;
            sizeTimer.Start();
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(label);
        row.Children.Add(slider);
        return row;
    }

    void SizeTick(object? sender, EventArgs e)
    {
        sizeTimer?.Stop();
        Changed();
    }

    UIElement AppearancePage()
    {
        var s = Store.S;
        var sp = new StackPanel();
        sp.Children.Add(Header("Appearance", "Global settings for the whole launcher. Groups can have their own tile style, size, colour and names: right-click a group, or see Settings › Groups. Changes show straight away."));
        sp.Children.Add(Section("Theme"));
        var cards = new WrapPanel();
        foreach (var name in Theme.Names)
        {
            var t = Theme.Get(name, s.Accent);
            var preview = new Border { Width = 150, Height = 82, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(t.PreviewBg), Padding = new Thickness(10) };
            if (name == "Frosted Glass") preview.Background = t.WindowBg;
            var ug = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 3 };
            for (int i = 0; i < 6; i++)
            {
                var cell = new Border { Margin = new Thickness(3), CornerRadius = new CornerRadius(name == "Neon" ? 20 : 5), Background = new SolidColorBrush(t.PreviewTile) };
                if (name == "Neon") { cell.BorderBrush = t.AccentBrush; cell.BorderThickness = new Thickness(1.5); }
                ug.Children.Add(cell);
            }
            preview.Child = ug;
            var stack = new StackPanel();
            stack.Children.Add(preview);
            stack.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
            bool on = s.Theme == name;
            var card = new Border
            {
                Child = stack, Padding = new Thickness(8), Margin = new Thickness(0, 0, 12, 12), CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand,
                BorderThickness = new Thickness(2), BorderBrush = on ? Theme.B(s.Accent) : Brushes.Transparent,
                Background = new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)),
            };
            var themeName = name;
            card.MouseLeftButtonUp += (_, _) => { s.Theme = themeName; Changed(); Refresh(); };
            cards.Children.Add(card);
        }
        sp.Children.Add(cards);

        sp.Children.Add(Section("Launcher"));
        sp.Children.Add(Row("Layout", Choice(new[] { "Grouped page", "Tabs", "Single grid" }, s.Layout, v => { s.Layout = v; Changed(); }),
            "Grouped page shows every group stacked with small headings."));
        sp.Children.Add(Row("Tile shape", Choice(new[] { "Rounded", "Circle", "Square" }, s.TileShape, v => { s.TileShape = v; Changed(); })));
        sp.Children.Add(Row("Tile background", Toggle(s.ShowTileBackground, v => { s.ShowTileBackground = v; Changed(); }),
            "Turn off to show just the icon, with no tile behind it."));
        sp.Children.Add(Row("Tiles per row", Choice(Enumerable.Range(4, 9).Select(i => i.ToString()), s.Columns.ToString(), v => { s.Columns = int.Parse(v); Changed(); })));

        sp.Children.Add(Section("Tile defaults for every group"));
        sp.Children.Add(Overridable("Tile style",
            Choice(Group.Styles.Select(Group.StyleLabel), Group.StyleLabel(s.TileStyle), v => { s.TileStyle = Group.Styles.First(x => Group.StyleLabel(x) == v); Changed(); }),
            "Square icons, Tall tiles (big icon on a colour gradient) or Covers (tall game art).", g => g.TileStyle != null));
        sp.Children.Add(Overridable("Tile size", TileSizeSlider(),
            "Drag right for bigger tiles. Very big sizes show fewer tiles per row so the launcher still fits your screen.", g => g.TilePx != null));
        var colourBox = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var colourChoice = Choice(Group.Colours.Select(Group.ColourLabel), Group.ColourLabel(s.TileColour), v => { s.TileColour = Group.Colours.First(x => Group.ColourLabel(x) == v); Changed(); Refresh(); });
        colourChoice.HorizontalAlignment = HorizontalAlignment.Right;
        colourBox.Children.Add(colourChoice);
        if (s.TileColour == "Solid") colourBox.Children.Add(SolidSwatchRow(s.SolidColour, hex => { s.SolidColour = hex; Changed(); Refresh(); }));
        string colourHint = "For square tiles. App's own colour tints each tile from its icon.";
        if (!s.ShowTileBackground) { colourBox.IsEnabled = false; colourBox.Opacity = 0.45; colourHint = "Turn on Tile background to use this."; }
        sp.Children.Add(Overridable("Tile colour", colourBox, colourHint, g => g.TileColour != null || g.SolidColour != null));
        sp.Children.Add(Overridable("Show app names", Toggle(s.ShowNames, v => { s.ShowNames = v; Changed(); }), null, g => g.ShowNames != null));

        var swatches = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var hex in Theme.Accents)
        {
            var e = new Shapes.Ellipse
            {
                Width = 24, Height = 24, Fill = Theme.B(hex), Margin = new Thickness(5, 0, 0, 0), Cursor = Cursors.Hand,
                Stroke = hex.Equals(s.Accent, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Brushes.Transparent, StrokeThickness = 2.5,
            };
            var h = hex;
            e.MouseLeftButtonUp += (_, _) => { s.Accent = h; Changed(); Refresh(); };
            swatches.Children.Add(e);
        }
        sp.Children.Add(Row("Accent colour", swatches, "Used for highlights, the hover outline and Neon glow."));
        return Scroll(sp);
    }

    // ---------- Apps ----------

    UIElement AppsPage()
    {
        var root = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Header("Apps", "Choose which apps appear on the launcher and in which group. Apps the scan misses can be added with Browse, and websites with Add website."));
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var search = new TextBox { Text = appSearch, ToolTip = "Search apps", Margin = new Thickness(0, 0, 10, 0) };
        var searchWrap = new Grid();
        searchWrap.Children.Add(search);
        var placeholder = new TextBlock { Text = "Search apps…", Opacity = 0.45, IsHitTestVisible = false, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = string.IsNullOrEmpty(appSearch) ? Visibility.Visible : Visibility.Collapsed };
        searchWrap.Children.Add(placeholder);
        bar.Children.Add(searchWrap);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Choice(new[] { "All apps", "On launcher", "Not on launcher", "New", "Added by Browse", "Websites" }, appFilter, v => { appFilter = v; Refresh(); }, 170));
        buttons.Children.Add(new Border { Width = 10 });
        buttons.Children.Add(Btn(App.Scanning ? "Scanning…" : "Rescan", () => _ = App.RescanAsync(), false, ""));
        buttons.Children.Add(Btn("Add website…", AddWebsite, false, "\uE774"));
        buttons.Children.Add(Btn("Browse…", BrowseForApps, true, ""));
        Grid.SetColumn(buttons, 1);
        bar.Children.Add(buttons);
        top.Children.Add(bar);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var list = new StackPanel();
        void Fill()
        {
            list.Children.Clear();
            var onLauncher = Store.S.Groups.SelectMany(g => g.Items).ToHashSet();
            IEnumerable<AppEntry> q = Store.S.Apps.Values.Where(a => !a.Missing || onLauncher.Contains(a.Id));
            if (!string.IsNullOrWhiteSpace(appSearch)) q = q.Where(a => a.Name.Contains(appSearch.Trim(), StringComparison.OrdinalIgnoreCase));
            q = appFilter switch
            {
                "On launcher" => q.Where(a => onLauncher.Contains(a.Id)),
                "Not on launcher" => q.Where(a => !onLauncher.Contains(a.Id)),
                "New" => q.Where(a => a.IsNew),
                "Added by Browse" => q.Where(a => a.Source == "Browsed"),
                "Websites" => q.Where(a => a.IsWebsite),
                _ => q,
            };
            var items = q.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (items.Count == 0)
                list.Children.Add(new TextBlock { Text = App.Scanning ? "Scanning your apps…" : "No apps match.", Opacity = 0.6, Margin = new Thickness(4, 12, 0, 0) });
            foreach (var a in items) list.Children.Add(AppRow(a));
        }
        search.TextChanged += (_, _) =>
        {
            appSearch = search.Text;
            placeholder.Visibility = string.IsNullOrEmpty(search.Text) ? Visibility.Visible : Visibility.Collapsed;
            Fill();
        };
        Fill();
        root.Children.Add(Scroll(list));
        return root;
    }

    FrameworkElement AppRow(AppEntry a)
    {
        var g = new Grid { MinHeight = 48 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = IconImage(a.Id, a.Name);
        icon.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(icon);

        var name = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = a.Name, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 300 });
        if (a.IsNew) name.Children.Add(new Border { Background = Theme.B("#2A2FD38B"), CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(8, 0, 0, 0), Child = new TextBlock { Text = "New", FontSize = 11, Foreground = Theme.B("#2FD38B") } });
        if (a.RunAsAdmin) name.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.7, ToolTip = "Runs as administrator", VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(name, 1);
        g.Children.Add(name);

        var src = new TextBlock { Text = a.Missing ? "Not found" : a.Source, Opacity = 0.55, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(src, 2);
        g.Children.Add(src);

        var options = new List<string> { "Not shown" };
        options.AddRange(Store.S.Groups.Select(x => x.Name));
        var current = Store.GroupOf(a.Id)?.Name ?? "Not shown";
        var groupBox = Choice(options, current, v =>
        {
            Store.RemoveEverywhere(a.Id);
            var target = Store.S.Groups.FirstOrDefault(x => x.Name == v);
            target?.Items.Add(a.Id);
            a.IsNew = false;
            Changed();
        }, 180);
        groupBox.ToolTip = "Which group shows this app";
        Grid.SetColumn(groupBox, 3);
        g.Children.Add(groupBox);

        var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        acts.Children.Add(IconBtn("", "Rename", () =>
        {
            var n = InputDialog.Ask("Rename", "Tile name", a.Name);
            if (!string.IsNullOrWhiteSpace(n)) { a.Name = n; Changed(); Refresh(); }
        }));
        acts.Children.Add(IconBtn("", "Change icon", () => ChangeIcon(a)));
        if (!a.IsWebsite)
            acts.Children.Add(IconBtn("", a.RunAsAdmin ? "Stop running as administrator" : "Run as administrator", () => { a.RunAsAdmin = !a.RunAsAdmin; Changed(false); Refresh(); }));
        if (a.UserAdded)
            acts.Children.Add(IconBtn("", "Remove from list", () => { Store.RemoveEverywhere(a.Id); Store.S.Apps.Remove(a.Id); Changed(); Refresh(); }));
        Grid.SetColumn(acts, 4);
        g.Children.Add(acts);

        return new Border { Child = g, Padding = new Thickness(4, 4, 4, 4), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)), BorderThickness = new Thickness(0, 0, 0, 1) };
    }

    void BrowseForApps()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Add apps to Launch Dock",
            Filter = "Apps and shortcuts|*.exe;*.lnk;*.url;*.bat;*.cmd;*.appref-ms|All files|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        var group = Store.S.Groups.FirstOrDefault(x => x.Name != "Quick Launch") ?? Store.EnsureGroup("Apps", "#4AA3FF");
        var added = new List<AppEntry>();
        foreach (var f in dlg.FileNames)
        {
            var a = Scanner.FromFile(f);
            if (!Store.S.Apps.ContainsKey(a.Id)) Store.S.Apps[a.Id] = a;
            a = Store.S.Apps[a.Id];
            if (Store.GroupOf(a.Id) == null) group.Items.Add(a.Id);
            added.Add(a);
        }
        Changed();
        _ = Sta.Run(() => { foreach (var a in added) Icons.Extract(a, true); }).ContinueWith(_ => Dispatcher.Invoke(() =>
        {
            foreach (var a in added) Icons.Invalidate(a.Id);
            App.Dock.Rebuild();
            Refresh();
        }));
        appFilter = "All apps";
        appSearch = "";
        Refresh();
    }

    void AddWebsite()
    {
        if (AddWebsiteWindow.Add(null, this) == null) return;
        Changed();
        appFilter = "All apps";
        appSearch = "";
        Refresh();
    }

    void ChangeIcon(AppEntry a) => AppActions.ChangeIcon(this, a, Refresh);

    // ---------- Groups ----------

    UIElement GroupsPage()
    {
        var sp = new StackPanel();
        sp.Children.Add(Header("Groups", "Groups are the headings on the launcher (or the tabs, in the Tabs layout). Each group follows the global Appearance settings unless you give it its own tile style, size, colour or names with Settings…."));
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        bar.Children.Add(Btn("Add group", () =>
        {
            Store.S.Groups.Add(new Group { Name = "New group", Color = GroupColors[Store.S.Groups.Count % GroupColors.Length] });
            Changed(); Refresh();
        }, true, ""));
        sp.Children.Add(bar);

        var groups = Store.S.Groups;
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            int index = i;
            var row = new Grid { MinHeight = 50 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dot = new Shapes.Ellipse { Width = 18, Height = 18, Fill = Theme.B(g.Color), Cursor = Cursors.Hand, ToolTip = "Click to change colour", VerticalAlignment = VerticalAlignment.Center };
            dot.MouseLeftButtonUp += (_, _) =>
            {
                int ci = Array.IndexOf(GroupColors, g.Color);
                g.Color = GroupColors[(ci + 1) % GroupColors.Length];
                Changed(); Refresh();
            };
            row.Children.Add(dot);
            var nameBox = new TextBox { Text = g.Name, VerticalAlignment = VerticalAlignment.Center };
            nameBox.TextChanged += (_, _) => { g.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Group" : nameBox.Text.Trim(); Changed(); };
            Grid.SetColumn(nameBox, 1);
            row.Children.Add(nameBox);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            var bits = new List<string>();
            if (g.TileStyle != null) bits.Add(Group.StyleLabel(g.TileStyle));
            if (g.TilePx != null) bits.Add($"{g.TilePx} px");
            if (g.ShowNames != null) bits.Add(g.ShowNames == true ? "names on" : "names off");
            if (g.TileColour != null) bits.Add(Group.ColourLabel(g.TileColour).ToLowerInvariant());
            mid.Children.Add(new TextBlock { Text = $"{g.Items.Count} tiles", Opacity = 0.6 });
            var summary = new TextBlock
            {
                Text = bits.Count == 0 ? "Uses global settings" : "Own: " + string.Join(" · ", bits),
                FontSize = 12, Opacity = bits.Count == 0 ? 0.45 : 0.9, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            if (bits.Count > 0) summary.Foreground = Theme.B("#4AA3FF");
            mid.Children.Add(summary);
            Grid.SetColumn(mid, 2);
            row.Children.Add(mid);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            acts.Children.Add(Btn("Settings…", () => { GroupSettingsWindow.Edit(g); Refresh(); }));
            if (g.HasOverrides)
                acts.Children.Add(IconBtn("\uE777", "Reset to global settings", () => { g.ResetToGlobal(); Changed(); Refresh(); }));
            acts.Children.Add(IconBtn("", "Move up", () => { if (index > 0) { groups.RemoveAt(index); groups.Insert(index - 1, g); Changed(); Refresh(); } }));
            acts.Children.Add(IconBtn("", "Move down", () => { if (index < groups.Count - 1) { groups.RemoveAt(index); groups.Insert(index + 1, g); Changed(); Refresh(); } }));
            acts.Children.Add(IconBtn("", "Delete group", () =>
            {
                if (g.Items.Count > 0 && MessageBox.Show(this, $"Delete \"{g.Name}\"?\n\nIts {g.Items.Count} tiles will be taken off the launcher. Nothing is uninstalled.", "Delete group", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                groups.Remove(g);
                Changed(); Refresh();
            }));
            Grid.SetColumn(acts, 3);
            row.Children.Add(acts);
            sp.Children.Add(new Border { Child = row, BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4) });
        }
        if (groups.Count == 0) sp.Children.Add(new TextBlock { Text = "No groups yet. Add one to start putting apps on the launcher.", Opacity = 0.6 });

        if (groups.Any(x => x.HasOverrides))
        {
            var resetAll = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            resetAll.Children.Add(Btn("Reset all groups to global settings", () =>
            {
                foreach (var x in groups) x.ResetToGlobal();
                Changed(); Refresh();
            }, false, "\uE777"));
            sp.Children.Add(resetAll);
        }

        sp.Children.Add(Section("Covers"));
        sp.Children.Add(new TextBlock
        {
            Text = "Groups set to Covers look up each game's cover art by itself: first on Steam (no setup needed), " +
                   "then on SteamGridDB if you add a key below. SteamGridDB also has covers for games that aren't on Steam, like Minecraft and Roblox.",
            TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 8),
        });
        var keyBox = new TextBox { Text = Store.S.SteamGridDbKey ?? "", Width = 300 };
        keyBox.LostFocus += (_, _) =>
        {
            var k = keyBox.Text.Trim();
            if (k == (Store.S.SteamGridDbKey ?? "")) return;
            Store.S.SteamGridDbKey = k.Length == 0 ? null : k;
            Covers.RetryAll();
            Changed();
        };
        sp.Children.Add(Row("SteamGridDB key (optional)", keyBox,
            "Free: sign in at steamgriddb.com with your Steam account, open Preferences › API, then copy the key here."));
        var coverBtns = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        coverBtns.Children.Add(Btn("Get a key", () => { try { Process.Start(new ProcessStartInfo("https://www.steamgriddb.com/profile/preferences/api") { UseShellExecute = true }); } catch { } }, false, "\uE774"));
        coverBtns.Children.Add(Btn("Look for covers again", () => { Covers.RetryAll(); App.Dock.Rebuild(); }, false, "\uE72C"));
        sp.Children.Add(coverBtns);
        return Scroll(sp);
    }

    // ---------- Combos ----------

    UIElement CombosPage()
    {
        var s = Store.S;
        var root = new DockPanel();
        var head = Header("Combos", "One tile that opens several apps at once, then closes the launcher. For example a game, Discord and Spotify.");
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new DockPanel();
        var newBtn = Btn("New combo", () =>
        {
            var c = new Combo { Name = "New combo" };
            s.Combos.Add(c);
            Store.EnsureGroup("Quick Launch", "#A78BFA", top: true).Items.Add(c.ItemId);
            selectedCombo = c.Id;
            Changed(); Refresh();
        }, true, "");
        newBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        newBtn.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(newBtn, Dock.Top);
        left.Children.Add(newBtn);
        var list = new ListBox();
        foreach (var c in s.Combos)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = c.Name, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = $"  {c.AppIds.Count} apps", Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center });
            list.Items.Add(new ListBoxItem { Content = row, Tag = c.Id });
        }
        selectedCombo ??= s.Combos.FirstOrDefault()?.Id;
        foreach (ListBoxItem li in list.Items) if ((string)li.Tag == selectedCombo) list.SelectedItem = li;
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is ListBoxItem li && (string)li.Tag != selectedCombo) { selectedCombo = (string)li.Tag; Refresh(); } };
        left.Children.Add(list);
        grid.Children.Add(left);

        var combo = s.Combos.FirstOrDefault(c => c.Id == selectedCombo);
        FrameworkElement editor;
        if (combo == null)
        {
            editor = new TextBlock { Text = "Make a combo with New combo, then add the apps it should open.", Opacity = 0.6, TextWrapping = TextWrapping.Wrap };
        }
        else editor = ComboEditor(combo);
        Grid.SetColumn(editor, 2);
        grid.Children.Add(editor);
        root.Children.Add(grid);
        return root;
    }

    FrameworkElement ComboEditor(Combo c)
    {
        var sp = new StackPanel();
        var nameBox = new TextBox { Text = c.Name };
        nameBox.LostFocus += (_, _) => { c.Name = string.IsNullOrWhiteSpace(nameBox.Text) ? "Combo" : nameBox.Text.Trim(); Changed(); Refresh(); };
        nameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { c.Name = nameBox.Text.Trim(); Changed(); Refresh(); } };
        sp.Children.Add(Row("Name", new Border { Width = 260, Child = nameBox }));

        var groupNames = new List<string> { "Not shown" };
        groupNames.AddRange(Store.S.Groups.Select(g => g.Name));
        sp.Children.Add(Row("Show in group", Choice(groupNames, Store.GroupOf(c.ItemId)?.Name ?? "Not shown", v =>
        {
            Store.RemoveEverywhere(c.ItemId);
            Store.S.Groups.FirstOrDefault(g => g.Name == v)?.Items.Insert(0, c.ItemId);
            Changed();
        }, 260)));

        sp.Children.Add(Section("Apps to open, in order"));
        for (int i = 0; i < c.AppIds.Count; i++)
        {
            int index = i;
            var id = c.AppIds[i];
            var a = Store.App(id);
            var row = new Grid { MinHeight = 44 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = (i + 1).ToString(), Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center });
            var ic = IconImage(id, a?.Name ?? "?");
            ic.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ic, 1);
            row.Children.Add(ic);
            var nm = new TextBlock { Text = a?.Name ?? "(app not found)", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(nm, 2);
            row.Children.Add(nm);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            acts.Children.Add(IconBtn("", "Move up", () => { if (index > 0) { c.AppIds.RemoveAt(index); c.AppIds.Insert(index - 1, id); Changed(); Refresh(); } }));
            acts.Children.Add(IconBtn("", "Move down", () => { if (index < c.AppIds.Count - 1) { c.AppIds.RemoveAt(index); c.AppIds.Insert(index + 1, id); Changed(); Refresh(); } }));
            acts.Children.Add(IconBtn("", "Remove", () => { c.AppIds.RemoveAt(index); Changed(); Refresh(); }));
            Grid.SetColumn(acts, 3);
            row.Children.Add(acts);
            sp.Children.Add(new Border { Child = row, BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 2, 4, 2) });
        }

        var allApps = Store.S.Apps.Values.Where(a => !a.Missing && !c.AppIds.Contains(a.Id)).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var picker = new ComboBox { Width = 300, IsTextSearchEnabled = true, IsEditable = false };
        picker.Items.Add(new ComboBoxItem { Content = "Add an app…", IsEnabled = false, IsSelected = true });
        foreach (var a in allApps) picker.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Id });
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedItem is ComboBoxItem { Tag: string id }) { c.AppIds.Add(id); Changed(); Refresh(); }
        };
        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        addRow.Children.Add(picker);
        sp.Children.Add(addRow);

        sp.Children.Add(Section("Options"));
        sp.Children.Add(Row("Skip apps that are already open", Toggle(c.SkipIfRunning, v => { c.SkipIfRunning = v; Changed(false); })));
        var delays = new[] { "No delay", "0.5 seconds", "1 second", "2 seconds", "3 seconds", "5 seconds" };
        var delayMs = new[] { 0, 500, 1000, 2000, 3000, 5000 };
        int di = Math.Max(0, Array.IndexOf(delayMs, c.DelayMs));
        sp.Children.Add(Row("Wait between apps", Choice(delays, delays[di], v => { c.DelayMs = delayMs[Array.IndexOf(delays, v)]; Changed(false); }), "Helps if a slow app needs a moment before the next one opens."));

        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
        bottom.Children.Add(Btn("Test launch", () => Launcher.LaunchCombo(c), true, ""));
        bottom.Children.Add(Btn("Delete combo", () =>
        {
            if (MessageBox.Show(this, $"Delete the combo \"{c.Name}\"?", "Delete combo", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            Store.RemoveEverywhere(c.ItemId);
            Store.S.Combos.Remove(c);
            selectedCombo = null;
            Changed(); Refresh();
        }, false, ""));
        sp.Children.Add(bottom);
        return Scroll(sp);
    }

    // ---------- Behaviour ----------

    UIElement BehaviourPage()
    {
        var s = Store.S;
        var sp = new StackPanel();
        sp.Children.Add(Header("Behaviour", "How the launcher opens and closes."));
        sp.Children.Add(Row("Close after launching an app", Toggle(s.CloseAfterLaunch, v => { s.CloseAfterLaunch = v; Changed(false); })));
        sp.Children.Add(Row("Close when clicking outside the launcher", Toggle(s.CloseOnClickOutside, v => { s.CloseOnClickOutside = v; Changed(false); }), "Esc also closes it."));
        sp.Children.Add(Row("Lock layout", Toggle(s.LockLayout, v => { s.LockLayout = v; Changed(false); }), "Stops tiles being dragged by accident."));
        sp.Children.Add(Row("Start with Windows", Toggle(s.StartWithWindows, v => { s.StartWithWindows = v; Install.SetStartup(v); Changed(false); }), "Loads quietly at sign-in so the launcher opens instantly."));
        sp.Children.Add(Row("Hotkey: Ctrl + Alt + Space", Toggle(s.Hotkey, v =>
        {
            s.Hotkey = v;
            if (!App.Dock.SetHotkey(v) && v) MessageBox.Show(this, "Another app is already using Ctrl + Alt + Space.", "Launch Dock");
            Changed(false);
        }), "Opens or closes the launcher from anywhere."));
        sp.Children.Add(Section("Shortcuts"));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Btn("Recreate desktop and Start menu shortcuts", () => { Install.CreateShortcuts(); MessageBox.Show(this, "Shortcuts created.", "Launch Dock"); }, false, ""));
        row.Children.Add(Btn("Remove shortcuts and startup entry", () =>
        {
            Install.RemoveIntegration();
            s.StartWithWindows = false;
            Changed(false);
            MessageBox.Show(this, "Removed. Launch Dock itself is in:\n" + Install.InstallDir, "Launch Dock");
        }, false, ""));
        sp.Children.Add(row);
        sp.Children.Add(new TextBlock
        {
            Text = "Tip: to pin Launch Dock to the taskbar or Start, right-click its desktop icon and choose Pin to taskbar (or Pin to Start).",
            Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0),
        });
        return Scroll(sp);
    }

    // ---------- About ----------

    UIElement AboutPage()
    {
        var sp = new StackPanel();
        sp.Children.Add(Header("About", "Launch Dock " + Updater.CurrentText));
        var logo = new Image { Source = Icon, Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 16) };
        sp.Children.Add(logo);
        sp.Children.Add(Section("Updates"));
        var status = new TextBlock { Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
        if (Store.S.LastUpdateCheck is { } last) status.Text = "Last checked " + last.ToLocalTime().ToString("d MMM, HH:mm");
        var checkRow = new StackPanel { Orientation = Orientation.Horizontal };
        checkRow.Children.Add(status);
        Button? checkBtn = null;
        checkBtn = Btn("Check for updates", async () =>
        {
            checkBtn!.IsEnabled = false;
            status.Text = "Checking…";
            status.Text = await Updater.CheckNowAsync();
            checkBtn.IsEnabled = true;
        }, true, "\uE895");
        checkRow.Children.Add(checkBtn);
        sp.Children.Add(Row("Version " + Updater.CurrentText, checkRow));
        sp.Children.Add(Row("Check for updates automatically", Toggle(Store.S.AutoUpdateCheck, v => { Store.S.AutoUpdateCheck = v; Changed(false); }),
            "Checks once a day when Launch Dock starts and asks before installing anything."));
        sp.Children.Add(Section("Files"));
        sp.Children.Add(Row("Settings file", new TextBlock { Text = Store.FilePath, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 }));
        sp.Children.Add(Row("Installed in", new TextBlock { Text = Install.InstallDir, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 420 }));
        var bar = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        bar.Children.Add(Btn("Open settings folder", () => { try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Store.Dir}\"") { UseShellExecute = true }); } catch { } }, false, ""));
        bar.Children.Add(Btn("Export settings…", ExportSettings, false, ""));
        bar.Children.Add(Btn("Import settings…", ImportSettings, false, ""));
        bar.Children.Add(Btn("Exit Launch Dock", () => { Close(); App.ExitApp(); }, false, ""));
        sp.Children.Add(bar);
        return Scroll(sp);
    }

    void ExportSettings()
    {
        var dlg = new SaveFileDialog { FileName = "LaunchDock-settings.json", Filter = "Settings|*.json" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, Store.Serialize(Store.S));
    }

    void ImportSettings()
    {
        var dlg = new OpenFileDialog { Filter = "Settings|*.json" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var s = Store.Deserialize(File.ReadAllText(dlg.FileName));
            if (s == null) throw new InvalidDataException("Empty file");
            Store.Replace(s);
            App.Dock.Rebuild();
            _ = App.RescanAsync();
            Refresh();
        }
        catch (Exception ex) { MessageBox.Show(this, "That file couldn't be read: " + ex.Message, "Launch Dock"); }
    }
}
