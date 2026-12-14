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
    readonly Border preview;
    string? pendingIcon;
    bool iconChanged;

    EditAppWindow(AppEntry a)
    {
        app = a;
        pendingIcon = a.CustomIcon;
        Title = "Edit app";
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
        var reset = new Button { Content = "Use the app's own icon", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 190 };
        reset.Click += (_, _) => { pendingIcon = null; iconChanged = true; ShowPreview(); };
        iconBtns.Children.Add(choose);
        iconBtns.Children.Add(reset);
        iconBtns.Children.Add(new TextBlock { Text = "PNG, JPG, ICO, or another app's .exe", FontSize = 11.5, Opacity = 0.55, Margin = new Thickness(2, 8, 0, 0) });
        iconRow.Children.Add(iconBtns);
        root.Children.Add(iconRow);

        // name
        root.Children.Add(Label("Name"));
        nameBox = new TextBox { Text = a.Name, Margin = new Thickness(0, 0, 0, 18) };
        nameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        root.Children.Add(nameBox);

        // admin
        adminBox = new CheckBox { Content = "Always run as administrator", IsChecked = a.RunAsAdmin };
        root.Children.Add(adminBox);
        bool storeApp = a.Target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && a.ExePath == null;
        root.Children.Add(new TextBlock
        {
            Text = storeApp
                ? "Windows asks for permission each time it opens. Some Microsoft Store apps can't run as administrator."
                : "Windows asks for permission each time it opens.",
            FontSize = 11.5, Opacity = 0.55, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(28, 2, 0, 0),
        });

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
        Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
    }

    static TextBlock Label(string t) => new() { Text = t, FontSize = 13, Opacity = 0.75, Margin = new Thickness(0, 0, 0, 6) };

    void ShowPreview()
    {
        ImageSource? src = null;
        if (!iconChanged) src = Icons.Load(app.Id);
        else if (pendingIcon != null) src = Icons.Preview(pendingIcon);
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
        app.Name = n;
        app.RunAsAdmin = adminBox.IsChecked == true;
        if (iconChanged) app.CustomIcon = pendingIcon;
        Store.Save();
        if (iconChanged)
        {
            var a = app;
            _ = Sta.Run(() => Icons.Extract(a, true)).ContinueWith(_ => Application.Current.Dispatcher.Invoke(() =>
            {
                Icons.Invalidate(a.Id);
                App.Dock.Rebuild();
                App.SettingsWin?.Refresh();
            }));
        }
        DialogResult = true;
    }

    /// <summary>Shows the window. True if anything was saved.</summary>
    public static bool Edit(AppEntry a) => new EditAppWindow(a).ShowDialog() == true;
}
