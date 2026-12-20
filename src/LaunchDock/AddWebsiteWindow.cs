using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LaunchDock;

/// <summary>Add website: type an address, and the site's name and own icon are filled in for you.</summary>
public class AddWebsiteWindow : Window
{
    readonly TextBox urlBox;
    readonly TextBox nameBox;
    readonly ComboBox groupBox;
    readonly Border preview;
    readonly TextBlock status;
    readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(700) };
    bool nameTyped;
    bool settingName;
    string? lookedUp;
    int lookup;
    BitmapSource? icon;
    string? suggestedName;
    AppEntry? result;

    AddWebsiteWindow(Group? group)
    {
        Title = "Add website";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        ThemeMode = ThemeMode.Dark;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };

        root.Children.Add(Label("Web address"));
        urlBox = new TextBox { Margin = new Thickness(0, 0, 0, 4) };
        urlBox.TextChanged += (_, _) => { debounce.Stop(); debounce.Start(); };
        urlBox.LostFocus += (_, _) => Lookup();
        urlBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        root.Children.Add(urlBox);
        root.Children.Add(new TextBlock { Text = "For example youtube.com or https://mail.google.com", FontSize = 11.5, Opacity = 0.55, Margin = new Thickness(2, 0, 0, 18) });
        debounce.Tick += (_, _) => { debounce.Stop(); Lookup(); };

        var row = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        preview = new Border
        {
            Width = 92, Height = 92, CornerRadius = new CornerRadius(18), Padding = new Thickness(14),
            Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), BorderThickness = new Thickness(1),
        };
        row.Children.Add(preview);
        var right = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(Label("Name"));
        nameBox = new TextBox();
        nameBox.TextChanged += (_, _) => { if (!settingName) nameTyped = nameBox.Text.Trim().Length > 0; };
        nameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        right.Children.Add(nameBox);
        status = new TextBlock { FontSize = 11.5, Opacity = 0.55, Margin = new Thickness(2, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        right.Children.Add(status);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        root.Children.Add(row);

        root.Children.Add(Label("Group"));
        groupBox = new ComboBox { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var g in Store.S.Groups) groupBox.Items.Add(g.Name);
        var start = group ?? Store.S.Groups.FirstOrDefault(x => x.Name != "Quick Launch") ?? Store.S.Groups.FirstOrDefault();
        groupBox.SelectedItem = start?.Name;
        if (groupBox.SelectedIndex < 0 && groupBox.Items.Count > 0) groupBox.SelectedIndex = 0;
        root.Children.Add(groupBox);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        var ok = new Button { Content = "Add", MinWidth = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        if (TryFindResource("AccentButtonStyle") is Style s) ok.Style = s;
        ok.Click += (_, _) => Save();
        var cancel = new Button { Content = "Cancel", MinWidth = 90, IsCancel = true };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);

        Content = root;
        ShowIcon();
        Loaded += (_, _) =>
        {
            // Start with a web address on the clipboard, if there is one.
            try
            {
                if (Clipboard.ContainsText() && Clipboard.GetText().Trim() is { } clip && clip.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Favicons.Normalize(clip) != null)
                {
                    urlBox.Text = clip;
                    urlBox.SelectAll();
                }
            }
            catch { }
            urlBox.Focus();
        };
    }

    static TextBlock Label(string t) => new() { Text = t, FontSize = 13, Opacity = 0.75, Margin = new Thickness(0, 0, 0, 6) };

    async void Lookup()
    {
        var url = Favicons.Normalize(urlBox.Text);
        if (url == null || url == lookedUp) return;
        lookedUp = url;
        int mine = ++lookup;
        icon = null;
        suggestedName = Favicons.NameFromUrl(url);
        SetName(suggestedName);
        status.Text = "Looking up the site…";
        ShowIcon();
        var page = await Favicons.ReadPage(url);
        if (mine != lookup) return;
        if (page.Name != null) { suggestedName = page.Name; SetName(page.Name); }
        var img = await Favicons.Fetch(url, page);
        if (mine != lookup) return;
        icon = img;
        status.Text = img != null ? "Using the site's own icon." : "No icon found. You can pick one later with Edit website.";
        ShowIcon();
    }

    void SetName(string n)
    {
        if (nameTyped) return;
        settingName = true;
        nameBox.Text = n;
        settingName = false;
    }

    void ShowIcon()
    {
        if (icon != null)
        {
            var img = new Image { Source = icon, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            preview.Child = img;
        }
        else
        {
            var n = nameBox.Text.Trim();
            preview.Child = new TextBlock
            {
                Text = n.Length > 0 ? n[..1].ToUpperInvariant() : "\uE774",
                FontFamily = n.Length > 0 ? FontFamily : new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 34, FontWeight = FontWeights.Bold, Opacity = n.Length > 0 ? 1 : 0.5,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
        }
    }

    void Save()
    {
        var url = Favicons.Normalize(urlBox.Text);
        if (url == null)
        {
            status.Text = "That doesn't look like a web address.";
            urlBox.Focus();
            return;
        }
        var name = nameBox.Text.Trim();
        if (name.Length == 0) name = suggestedName ?? Favicons.NameFromUrl(url);

        var id = Store.Hash("w|" + url);
        if (!Store.S.Apps.TryGetValue(id, out var a))
        {
            a = new AppEntry { Id = id, Target = url, Source = "Website" };
            Store.S.Apps[id] = a;
        }
        a.Name = name;
        a.Missing = false;
        var group = Store.S.Groups.FirstOrDefault(g => g.Name == groupBox.SelectedItem as string)
                    ?? Store.S.Groups.FirstOrDefault() ?? Store.EnsureGroup("Apps", "#4AA3FF");
        Store.RemoveEverywhere(id);
        group.Items.Add(id);
        Store.Save();

        bool haveIcon = false;
        if (icon != null && lookedUp == url)
        {
            try
            {
                Directory.CreateDirectory(Store.IconDir);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(icon));
                using (var fs = File.Create(Icons.CachePath(id))) enc.Save(fs);
                haveIcon = true;
            }
            catch (Exception ex) { Log.Write($"Couldn't save icon for {name}: {ex.Message}"); }
        }
        Icons.Invalidate(id);
        Covers.InvalidateTint(id);
        result = a;
        if (!haveIcon)
        {
            var entry = a;
            _ = Sta.Run(() => Icons.Extract(entry, true)).ContinueWith(_ => Application.Current.Dispatcher.Invoke(() =>
            {
                Icons.Invalidate(entry.Id);
                Covers.InvalidateTint(entry.Id);
                App.Dock.Rebuild();
                App.SettingsWin?.Refresh();
            }));
        }
        DialogResult = true;
    }

    /// <summary>Shows the window. Returns the new website, or null if cancelled.</summary>
    public static AppEntry? Add(Group? group = null, Window? owner = null)
    {
        var w = new AddWebsiteWindow(group);
        if (owner != null && owner.IsVisible) { w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        return w.ShowDialog() == true ? w.result : null;
    }
}
