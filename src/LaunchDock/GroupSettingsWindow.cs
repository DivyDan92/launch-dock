using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LaunchDock;

/// <summary>
/// One group's own settings: tile style, tile size and app names. Each can follow the global setting
/// (Settings › Appearance) or be set just for this group. Changes show on the launcher straight away.
/// </summary>
public class GroupSettingsWindow : Window
{
    readonly Group g;
    readonly ComboBox style = new() { Width = 230 };
    readonly CheckBox sizeGlobal = new();
    readonly Slider size = new() { Minimum = Store.MinTile, Maximum = Store.MaxTile, Width = 230, IsSnapToTickEnabled = true, TickFrequency = 2, SmallChange = 2, LargeChange = 16 };
    readonly TextBlock sizeLabel = new() { Width = 56, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
    readonly ComboBox names = new() { Width = 230 };
    readonly ComboBox colour = new() { Width = 230 };
    readonly ContentControl swatches = new();
    readonly TextBlock colourNote = new() { FontSize = 12, Opacity = 0.55, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly DispatcherTimer redraw = new() { Interval = TimeSpan.FromMilliseconds(120) };
    bool loading;

    GroupSettingsWindow(Group group)
    {
        g = group;
        Title = $"{g.Name}: group settings";
        Width = 470;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ThemeMode = ThemeMode.Dark;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }
        // Sit at the side so the launcher stays visible while you change things.
        var wa = SystemParameters.WorkArea;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = wa.Right - Width - 28;
        Top = wa.Top + 90;

        redraw.Tick += (_, _) => { redraw.Stop(); Apply(); };

        var root = new StackPanel { Margin = new Thickness(24, 18, 24, 20) };
        root.Children.Add(new TextBlock { Text = g.Name, FontSize = 22, FontWeight = FontWeights.SemiBold });
        root.Children.Add(new TextBlock
        {
            Text = "Settings for this group only. \"Use global\" follows Settings › Appearance.",
            Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 14),
        });

        root.Children.Add(Row("Tile style", style));
        style.SelectionChanged += (_, _) => { if (!loading) { g.TileStyle = style.SelectedIndex <= 0 ? null : Group.Styles[style.SelectedIndex - 1]; Apply(); } };

        var sizeRow = new StackPanel();
        sizeRow.Children.Add(sizeGlobal);
        var sliderRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        sliderRow.Children.Add(size);
        sliderRow.Children.Add(sizeLabel);
        sizeRow.Children.Add(sliderRow);
        root.Children.Add(Row("Tile size", sizeRow));
        sizeGlobal.Checked += (_, _) => { if (!loading) { g.TilePx = null; Apply(); } };
        sizeGlobal.Unchecked += (_, _) => { if (!loading) { g.TilePx = (int)size.Value; Apply(); } };
        size.ValueChanged += (_, _) =>
        {
            sizeLabel.Text = $"{(int)size.Value} px";
            if (loading) return;
            if (sizeGlobal.IsChecked == true) { loading = true; sizeGlobal.IsChecked = false; loading = false; }
            g.TilePx = (int)size.Value;
            redraw.Stop(); redraw.Start();
        };

        root.Children.Add(Row("App names", names));
        names.SelectionChanged += (_, _) => { if (!loading) { g.ShowNames = names.SelectedIndex switch { 1 => true, 2 => false, _ => null }; Apply(); } };

        var colourBox = new StackPanel();
        colourBox.Children.Add(colour);
        colourBox.Children.Add(swatches);
        colourBox.Children.Add(colourNote);
        root.Children.Add(Row("Tile colour", colourBox));
        colour.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            g.TileColour = colour.SelectedIndex <= 0 ? null : Group.Colours[colour.SelectedIndex - 1];
            Apply();
        };

        var buttons = new Grid { Margin = new Thickness(0, 20, 0, 0) };
        var reset = new Button { Content = "Reset to global", Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) => { g.ResetToGlobal(); Apply(); };
        var done = new Button { Content = "Done", MinWidth = 90, IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        if (TryFindResource("AccentButtonStyle") is Style s) done.Style = s;
        done.Click += (_, _) => Close();
        buttons.Children.Add(reset);
        buttons.Children.Add(done);
        root.Children.Add(buttons);

        Content = root;
        Load();
        Closed += (_, _) => { if (redraw.IsEnabled) { redraw.Stop(); Apply(); } };
    }

    static FrameworkElement Row(string label, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var t = new TextBlock { Text = label, FontSize = 14, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
        grid.Children.Add(t);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    /// <summary>Fill the controls from the group (and the current global values for the "Use global" labels).</summary>
    void Load()
    {
        loading = true;
        var s = Store.S;
        style.Items.Clear();
        style.Items.Add($"Use global ({Group.StyleLabel(s.TileStyle)})");
        foreach (var st in Group.Styles) style.Items.Add(Group.StyleLabel(st));
        style.SelectedIndex = g.TileStyle == null ? 0 : Array.IndexOf(Group.Styles, g.TileStyle) + 1;

        sizeGlobal.Content = $"Use global size ({Store.TilePx()} px)";
        sizeGlobal.IsChecked = g.TilePx == null;
        size.Value = g.Px;
        sizeLabel.Text = $"{g.Px} px";

        names.Items.Clear();
        names.Items.Add($"Use global ({(s.ShowNames ? "show" : "hide")})");
        names.Items.Add("Show");
        names.Items.Add("Hide");
        names.SelectedIndex = g.ShowNames switch { true => 1, false => 2, _ => 0 };

        colour.Items.Clear();
        colour.Items.Add($"Use global ({Group.ColourLabel(s.TileColour)})");
        foreach (var c in Group.Colours) colour.Items.Add(Group.ColourLabel(c));
        colour.SelectedIndex = g.TileColour == null ? 0 : Array.IndexOf(Group.Colours, g.TileColour) + 1;
        var sw = SettingsWindow.SolidSwatchRow(g.Solid, hex => { g.SolidColour = hex; Apply(); });
        sw.HorizontalAlignment = HorizontalAlignment.Left;
        ((StackPanel)sw).HorizontalAlignment = HorizontalAlignment.Left;
        swatches.Content = g.Colour == "Solid" ? sw : null;
        colour.IsEnabled = s.ShowTileBackground;
        colourNote.Text = !s.ShowTileBackground ? "Tile background is off in Settings › Appearance, so tiles have no colour."
            : g.Style != "Square" ? "Used by Square icons. Tall tiles and Covers have their own look." : "";
        colourNote.Visibility = colourNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        loading = false;
    }

    void Apply()
    {
        Store.Save();
        App.Dock.Rebuild();
        App.SettingsWin?.Refresh();
        Load();
    }

    public static void Edit(Group g) => new GroupSettingsWindow(g).ShowDialog();
}
