using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace LaunchDock;

/// <summary>Small progress window shown while an update downloads, installs and restarts Launch Dock.</summary>
public class UpdateWindow : Window
{
    readonly TextBlock status = new() { FontSize = 13, Opacity = 0.75, Margin = new Thickness(0, 10, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    readonly ProgressBar bar = new() { Height = 6, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 14, 0, 0) };
    readonly Button cancel = new() { Content = "Cancel", MinWidth = 84, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
    public event Action? CancelRequested;

    public UpdateWindow(string title)
    {
        Title = "Updating Launch Dock";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = true;
        Topmost = true;
        ThemeMode = ThemeMode.Dark;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }

        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new Image { Source = Icon, Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) });
        head.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });

        var sp = new StackPanel();
        sp.Children.Add(head);
        sp.Children.Add(bar);
        sp.Children.Add(status);
        cancel.Click += (_, _) => { cancel.IsEnabled = false; CancelRequested?.Invoke(); };
        sp.Children.Add(cancel);
        status.Foreground = Brushes.White;

        Content = new Border
        {
            Margin = new Thickness(20), Padding = new Thickness(24, 22, 24, 20), CornerRadius = new CornerRadius(16),
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1A)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.55, Color = Colors.Black },
            Child = sp,
        };
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
    }

    /// <summary>percent null = busy, no exact progress.</summary>
    public void Set(string text, double? percent, bool canCancel = false)
    {
        status.Text = text;
        bar.IsIndeterminate = percent == null;
        if (percent is { } p) bar.Value = Math.Clamp(p, 0, 100);
        cancel.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
    }
}
