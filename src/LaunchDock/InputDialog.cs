using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LaunchDock;

public class InputDialog : Window
{
    readonly TextBox _box;

    InputDialog(string title, string prompt, string initial)
    {
        Title = title;
        Width = 380;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        ThemeMode = ThemeMode.Dark;
        var sp = new StackPanel { Margin = new Thickness(20) };
        sp.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 8) });
        _box = new TextBox { Text = initial };
        _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { DialogResult = true; } };
        sp.Children.Add(_box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var ok = new Button { Content = "Save", MinWidth = 84, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        if (TryFindResource("AccentButtonStyle") is Style s) ok.Style = s;
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Cancel", MinWidth = 84, IsCancel = true };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        sp.Children.Add(buttons);
        Content = sp;
        Loaded += (_, _) => { _box.Focus(); _box.SelectAll(); };
    }

    public static string? Ask(string title, string prompt, string initial)
    {
        var d = new InputDialog(title, prompt, initial);
        return d.ShowDialog() == true ? d._box.Text.Trim() : null;
    }
}
