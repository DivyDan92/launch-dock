using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace LaunchDock;

/// <summary>Right-click › Edit app: change one app's icon, name and "always run as administrator".</summary>
public class EditAppWindow : Window
{
    readonly AppEntry app;
    readonly TextBox nameBox;
    readonly CheckBox adminBox;
    readonly TextBox? urlBox;
    readonly Border preview;
    string? pendingIcon;
    bool iconChanged;
    readonly Border coverPreview;
    string? pendingCover;
    bool coverChanged;

    EditAppWindow(AppEntry a)
    {
        app = a;
        pendingIcon = a.CustomIcon;
        pendingCover = a.CustomCover;
        Title = a.IsWebsite ? "Edit website" : "Edit app";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        ThemeMode = ThemeMode.Dark;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };

        // icon
        root.Children.Add(Label("Icon"));
        var iconRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        preview = new Border
        {
            Width = 92, Height = 92, CornerRadius = new CornerRadius(18), Padding = new Thickness(14),
            Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), BorderThickness = new Thickness(1),
        };
        iconRow.Children.Add(preview);
        var iconBtns = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        var choose = new Button { Content = "Choose an icon…", Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 190 };
        choose.Click += (_, _) => ChooseIcon();
        var reset = new Button { Content = a.IsWebsite ? "Use the site's own icon" : "Use the app's own icon", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 190 };
        reset.Click += (_, _) => { pendingIcon = null; iconChanged = true; ShowPreview(); };
        iconBtns.Children.Add(choose);
        iconBtns.Children.Add(reset);
        iconBtns.Children.Add(new TextBlock { Text = "PNG, JPG, ICO, or another app's .exe", FontSize = 11.5, Opacity = 0.55, Margin = new Thickness(2, 8, 0, 0) });
        iconRow.Children.Add(iconBtns);
        root.Children.Add(iconRow);

        // cover
        root.Children.Add(Label("Cover (for groups using the Covers tile style)"));
        var coverRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        coverPreview = new Border
        {
            Width = 62, Height = 92, CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), BorderThickness = new Thickness(1),
        };
        coverRow.Children.Add(coverPreview);
        var coverBtns = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(46, 0, 0, 0) };
        var chooseCover = new Button { Content = "Choose a cover…", Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 190 };
        chooseCover.Click += (_, _) => ChooseCover();
        var resetCover = new Button { Content = "Remove my cover", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 190 };
        resetCover.Click += (_, _) => { pendingCover = null; coverChanged = true; ShowCover(); };
        coverBtns.Children.Add(chooseCover);
        coverBtns.Children.Add(resetCover);
        coverBtns.Children.Add(new TextBlock
        {
            Text = Covers.SteamAppId(a) != null ? "Steam game: its cover art is fetched automatically." : "A tall image works best (2:3, like 600 × 900).",
            FontSize = 11.5, Opacity = 0.55, Margin = new Thickness(2, 8, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 260,
        });
        coverRow.Children.Add(coverBtns);
        root.Children.Add(coverRow);

        // name
        root.Children.Add(Label("Name"));
        nameBox = new TextBox { Text = a.Name, Margin = new Thickness(0, 0, 0, 18) };
        nameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        root.Children.Add(nameBox);

        // web address (websites) or admin (apps)
        adminBox = new CheckBox { Content = "Always run as administrator", IsChecked = a.RunAsAdmin };
        if (a.IsWebsite)
        {
            root.Children.Add(Label("Web address"));
            urlBox = new TextBox { Text = a.Target };
            urlBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
            root.Children.Add(urlBox);
        }
        else
        {
        root.Children.Add(adminBox);
        bool storeApp = a.Target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && a.ExePath == null;
        root.Children.Add(new TextBlock
        {
            Text = storeApp
                ? "Windows asks for permission each time it opens. Some Microsoft Store apps can't run as administrator."
                : "Windows asks for permission each time it opens.",
            FontSize = 11.5, Opacity = 0.55, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 2, 0, 0),
        });
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        var ok = new Button { Content = "Save", MinWidth = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        if (TryFindResource("AccentButtonStyle") is Style s) ok.Style = s;
        ok.Click += (_, _) => Save();
        var cancel = new Button { Content = "Cancel", MinWidth = 90, IsCancel = true };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);

        Content = root;
        ShowPreview();
        ShowCover();
        Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
    }

    static TextBlock Label(string t) => new() { Text = t, FontSize = 13, Opacity = 0.75, Margin = new Thickness(0, 0, 0, 6) };

    void ShowPreview()
    {
        ImageSource? src = null;
        if (!iconChanged) src = Icons.Load(app.Id);
        else if (pendingIcon != null) src = Icons.Preview(pendingIcon);
        else if (app.IsWebsite)
        {
            ShowSiteIcon();
            return;
        }
        else
        {
            src = Icons.Preview(app.Target);
            if (src == null && app.ExePath != null) src = Icons.Preview(app.ExePath);
        }
        if (src != null)
        {
            var img = new Image { Source = src, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            preview.Child = img;
        }
        else
        {
            preview.Child = new TextBlock
            {
                Text = app.Name.Length > 0 ? app.Name[..1].ToUpperInvariant() : "?", FontSize = 34, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
        }
    }

    int siteLookup;

    /// <summary>Websites: fetch the site's own icon for the preview.</summary>
    async void ShowSiteIcon()
    {
        int mine = ++siteLookup;
        preview.Child = new TextBlock { Text = "…", FontSize = 28, Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var url = Favicons.Normalize(urlBox?.Text) ?? app.Target;
        var img = await Favicons.Fetch(url);
        if (mine != siteLookup || pendingIcon != null) return;
        if (img != null)
        {
            var i = new Image { Source = img, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            preview.Child = i;
        }
        else
            preview.Child = new TextBlock
            {
                Text = app.Name.Length > 0 ? app.Name[..1].ToUpperInvariant() : "?", FontSize = 34, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
    }

    void ShowCover()
    {
        ImageSource? src = null;
        if (!coverChanged) src = Covers.Load(app);
        else if (pendingCover != null) src = Covers.LoadFile(pendingCover);
        else
        {
            var cached = System.IO.Path.Combine(Covers.Dir, app.Id + ".jpg");
            if (File.Exists(cached)) src = Covers.LoadFile(cached);
        }
        coverPreview.Background = src != null
            ? new ImageBrush(src) { Stretch = Stretch.UniformToFill }
            : new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255));
        coverPreview.Child = src != null ? null : new TextBlock { Text = "None", FontSize = 11, Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    void ChooseCover()
    {
        var dlg = new OpenFileDialog { Title = $"Choose a cover for {app.Name}", Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        pendingCover = dlg.FileName;
        coverChanged = true;
        ShowCover();
    }

    void ChooseIcon()
    {
        var dlg = new OpenFileDialog { Title = $"Choose an icon for {app.Name}", Filter = "Images and icons|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.exe;*.dll|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        pendingIcon = dlg.FileName;
        iconChanged = true;
        ShowPreview();
    }

    void Save()
    {
        var n = nameBox.Text.Trim();
        if (n.Length == 0) { nameBox.Focus(); return; }
        if (urlBox != null)
        {
            var url = Favicons.Normalize(urlBox.Text);
            if (url == null) { urlBox.Focus(); urlBox.SelectAll(); return; }
            if (url != app.Target)
            {
                app.Target = url;
                // A new address means a new site icon, unless the user picked their own.
                if (pendingIcon == null) iconChanged = true;
            }
        }
        app.Name = n;
        if (!app.IsWebsite) app.RunAsAdmin = adminBox.IsChecked == true;
        if (iconChanged) app.CustomIcon = pendingIcon;
        if (coverChanged)
        {
            app.CustomCover = pendingCover != null ? Covers.Import(pendingCover, app.Id) : null;
            Covers.Invalidate(app.Id);
        }
        Store.Save();
        if (iconChanged)
        {
            var a = app;
            _ = Sta.Run(() => Icons.Extract(a, true)).ContinueWith(_ => Application.Current.Dispatcher.Invoke(() =>
            {
                Icons.Invalidate(a.Id);
                Covers.InvalidateTint(a.Id);
                App.Dock.Rebuild();
                App.SettingsWin?.Refresh();
            }));
        }
        DialogResult = true;
    }

    /// <summary>Shows the window. True if anything was saved.</summary>
    public static bool Edit(AppEntry a) => new EditAppWindow(a).ShowDialog() == true;
}
