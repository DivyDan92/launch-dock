using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Shapes = System.Windows.Shapes;

namespace LaunchDock;

/// <summary>The launcher itself: a borderless rounded window with groups of app tiles.</summary>
public class MainWindow : Window
{
    const string DragFormat = "LaunchDock.Item";
    static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    Theme T = Theme.Get("Midnight Deck", "#4AA3FF");
    double tile, iconSize, gap = 12;
    Popup? menu;
    bool dragging;
    Point pressPoint;
    Border? pressTile;
    DispatcherTimer? tabTimer;
    int hoverTab = -1;
    HwndSource? hwndSource;
    Border? binZone;
    DragGhost? ghost;
    /// <summary>Above zero while a dialog opened from the launcher is up, so the launcher doesn't hide behind it.</summary>
    public int Modal;

    sealed record ItemRef(string ItemId, Group Group);

    public MainWindow()
    {
        Title = "Launch Dock";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = true;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/LaunchDock.ico")); } catch { }
        KeyDown += (_, e) => { if (e.Key == Key.Escape) HideLauncher(); };
        Deactivated += (_, _) =>
        {
            if (!Store.S.CloseOnClickOutside || dragging || Modal > 0 || App.SettingsWin != null || App.Picker != null) return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (!IsActive && !dragging) HideLauncher(); });
        };
        SizeChanged += (_, _) => { if (IsVisible) CenterOnScreen(); };
        Closed += (_, _) => closed = true;
    }

    // ---------- showing / hiding ----------

    bool closed;

    public void ShowLauncher()
    {
        if (App.Exiting || closed) return;
        Rebuild();
        if (!IsVisible) Show();
        WindowState = WindowState.Normal;
        UpdateLayout();
        CenterOnScreen();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) Native.SetForegroundWindow(h);
    }

    public void ToggleLauncher()
    {
        if (IsVisible && IsActive) HideLauncher(); else ShowLauncher();
    }

    public void HideLauncher()
    {
        CloseMenu();
        if (App.SettingsWin != null || Modal > 0) return;
        Hide();
    }

    void CenterOnScreen()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Left + Math.Max(0, (wa.Width - ActualWidth) / 2);
        Top = wa.Top + Math.Max(0, (wa.Height - ActualHeight) / 2.2);
    }

    // ---------- hotkey (Ctrl + Alt + Space) ----------

    public void InitHotkey()
    {
        var h = new WindowInteropHelper(this).Handle;
        hwndSource = HwndSource.FromHwnd(h);
        hwndSource?.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0312 && w.ToInt32() == 7) { ToggleLauncher(); handled = true; }
            return IntPtr.Zero;
        });
        SetHotkey(Store.S.Hotkey);
    }

    public bool SetHotkey(bool on)
    {
        var h = new WindowInteropHelper(this).Handle;
        Native.UnregisterHotKey(h, 7);
        if (!on) return true;
        bool ok = Native.RegisterHotKey(h, 7, 0x0002 | 0x0001 | 0x4000, 0x20); // Ctrl+Alt, no repeat, Space
        if (!ok) Log.Write("Hotkey Ctrl+Alt+Space is taken by another app.");
        return ok;
    }

    public void DisposeHotkey() => Native.UnregisterHotKey(new WindowInteropHelper(this).Handle, 7);

    // ---------- building the window ----------

    public void Rebuild()
    {
        CloseMenu();
        var s = Store.S;
        T = Theme.Get(s.Theme, s.Accent);
        tile = Store.TilePx();
        iconSize = Math.Round(tile * 0.49);
        gap = Math.Clamp(Math.Round(tile * 0.12), 12, 24);
        // Big tiles: show fewer per row so the launcher still fits on screen.
        int fitCols = (int)((SystemParameters.WorkArea.Width * 0.94 - 120) / (tile + gap));
        int cols = Math.Clamp(Math.Min(s.Columns, fitCols), 2, 14);
        double panelWidth = cols * (tile + gap);

        var card = new Border
        {
            CornerRadius = new CornerRadius(22),
            Background = T.WindowBg,
            BorderBrush = T.WindowBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24, 20, 24, 20),
            Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 10, Direction = 270, Opacity = T.ShadowOpacity, Color = Colors.Black },
        };
        if (T.Neon)
            card.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.55, Color = T.Accent };

        var layer = new Grid();
        var body = new StackPanel { Width = panelWidth };
        var scroller = new ScrollViewer
        {
            Content = body,
            // Windows' own scrollbar is hidden; a thin themed one is drawn on top instead (see SlimScrollbar).
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(300, SystemParameters.WorkArea.Height * 0.86 - 100),
            Focusable = false,
            Margin = new Thickness(0, 8, 0, 0),
        };
        layer.Children.Add(scroller);
        layer.Children.Add(SlimScrollbar(scroller, card));
        layer.Children.Add(GearButton());
        layer.Children.Add(binZone = BinZone());
        card.Child = layer;

        var groups = s.Groups;
        bool anyItems = groups.Any(g => g.Items.Count > 0);
        if (!anyItems)
        {
            body.Children.Add(EmptyState());
        }
        else if (s.Layout == "Tabs")
        {
            var visible = groups.ToList();
            int idx = Math.Clamp(s.LastTab, 0, Math.Max(0, visible.Count - 1));
            body.Children.Add(TabStrip(visible, idx));
            if (visible.Count > 0) body.Children.Add(GroupPanel(visible[idx], panelWidth));
        }
        else if (s.Layout == "Single grid")
        {
            var wrap = new WrapPanel { Width = panelWidth, Background = Brushes.Transparent };
            wrap.MouseRightButtonUp += (_, e) => { e.Handled = true; if (groups.Count > 0) ShowGroupMenu(wrap, groups[0]); };
            foreach (var g in groups)
                foreach (var id in g.Items.ToList())
                {
                    var t = BuildTile(new ItemRef(id, g));
                    if (t != null) wrap.Children.Add(t);
                }
            body.Children.Add(wrap);
        }
        else
        {
            foreach (var g in groups)
            {
                body.Children.Add(GroupHeader(g));
                body.Children.Add(GroupPanel(g, panelWidth));
            }
        }

        Covers.FetchMissing();

        var outer = new Grid { Margin = new Thickness(30) };
        outer.Children.Add(card);
        Content = outer;
    }

    /// <summary>
    /// A thin rounded scrollbar in the theme's colours. It only shows when there's more to scroll,
    /// fades in while scrolling or when the mouse is over the launcher, and can be dragged.
    /// </summary>
    FrameworkElement SlimScrollbar(ScrollViewer sv, FrameworkElement hoverArea)
    {
        var thumb = new Border
        {
            Width = 6, CornerRadius = new CornerRadius(3), Background = T.SubText, Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
        };
        var track = new Grid { Width = 14, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, -19, 0), Background = Brushes.Transparent };
        track.Children.Add(thumb);
        thumb.HorizontalAlignment = HorizontalAlignment.Center;
        Panel.SetZIndex(track, 5);

        var hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) };
        bool over = false, held = false;
        void Fade(double to)
        {
            thumb.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(to > 0 ? 120 : 300)));
        }
        void Wake()
        {
            Fade(held ? 0.85 : 0.5);
            hide.Stop();
            if (!over && !held) hide.Start();
        }
        hide.Tick += (_, _) => { hide.Stop(); if (!over && !held) Fade(0); };

        void Place()
        {
            double view = sv.ViewportHeight, extent = sv.ExtentHeight;
            if (extent <= view + 1 || view <= 0) { thumb.Visibility = Visibility.Collapsed; return; }
            thumb.Visibility = Visibility.Visible;
            double h = Math.Max(36, view * view / extent);
            double top = sv.VerticalOffset / (extent - view) * (view - h);
            thumb.Height = h;
            thumb.Margin = new Thickness(0, top, 0, 0);
            track.Height = view;
            track.VerticalAlignment = VerticalAlignment.Top;
        }
        sv.ScrollChanged += (_, e) => { Place(); if (e.VerticalChange != 0) Wake(); };
        sv.SizeChanged += (_, _) => Place();

        hoverArea.MouseEnter += (_, _) => { over = true; if (thumb.Visibility == Visibility.Visible) Wake(); };
        hoverArea.MouseLeave += (_, _) => { over = false; Wake(); };

        double startY = 0, startOffset = 0;
        thumb.MouseLeftButtonDown += (_, e) =>
        {
            held = true; startY = e.GetPosition(track).Y; startOffset = sv.VerticalOffset;
            thumb.CaptureMouse(); Wake(); e.Handled = true;
        };
        thumb.MouseMove += (_, e) =>
        {
            if (!held) return;
            double view = sv.ViewportHeight, extent = sv.ExtentHeight, h = thumb.ActualHeight;
            if (view - h <= 0) return;
            sv.ScrollToVerticalOffset(startOffset + (e.GetPosition(track).Y - startY) * (extent - view) / (view - h));
        };
        thumb.MouseLeftButtonUp += (_, e) => { held = false; thumb.ReleaseMouseCapture(); Wake(); e.Handled = true; };
        // Clicking the empty track jumps a page towards the click.
        track.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == thumb) return;
            if (e.GetPosition(track).Y < thumb.Margin.Top) sv.PageUp(); else sv.PageDown();
            e.Handled = true;
        };
        return track;
    }

    UIElement EmptyState()
    {
        var sp = new StackPanel { Margin = new Thickness(10, 50, 10, 50), HorizontalAlignment = HorizontalAlignment.Center };
        string msg = App.Scanning ? "Finding your apps…" : "No apps on your launcher yet";
        sp.Children.Add(new TextBlock { Text = msg, Foreground = T.Text, FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        if (!App.Scanning)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "Open Settings › Apps to choose which apps to show.",
                Foreground = T.SubText, Margin = new Thickness(0, 8, 0, 18), HorizontalAlignment = HorizontalAlignment.Center,
            });
            var btn = MenuRow("", "Open Settings", () => App.OpenSettings("Apps"));
            btn.HorizontalAlignment = HorizontalAlignment.Center;
            btn.Background = T.TileBg;
            sp.Children.Add(btn);
        }
        return sp;
    }

    FrameworkElement GearButton()
    {
        var b = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -10, -12, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand,
            ToolTip = "Menu",
            Child = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 15, Foreground = T.SubText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        Panel.SetZIndex(b, 10);
        b.MouseEnter += (_, _) => b.Background = T.TileHover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            ShowMenu(b, new()
            {
                new("", "Settings", () => App.OpenSettings()),
                new("", "Rescan apps", () => _ = App.RescanAsync()),
                new(Store.S.LockLayout ? "" : "", Store.S.LockLayout ? "Unlock layout" : "Lock layout", () => { Store.S.LockLayout = !Store.S.LockLayout; Store.Save(); }),
                MenuEntry.Sep,
                new("", "Exit Launch Dock", App.ExitApp) { Danger = true, Hint = "Quit fully" },
            }, PlacementMode.Bottom, alignRight: true);
        };
        return b;
    }

    Border BinZone()
    {
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        label.Children.Add(new TextBlock { Text = "\uE74D", FontFamily = IconFont, FontSize = 18, Foreground = T.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        label.Children.Add(new TextBlock { Text = "Drop here to hide", Foreground = T.Text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        var zone = new Border
        {
            Child = label, Padding = new Thickness(22, 12, 24, 12), CornerRadius = new CornerRadius(24),
            Background = T.MenuBg, BorderBrush = T.Line, BorderThickness = new Thickness(1.5),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 4), AllowDrop = true, Visibility = Visibility.Collapsed,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Direction = 270, Opacity = 0.5, Color = Colors.Black },
        };
        Panel.SetZIndex(zone, 20);
        var danger = Theme.B("#E5484D");
        void Hot(bool on)
        {
            zone.Background = on ? danger : T.MenuBg;
            zone.BorderBrush = on ? danger : T.Line;
            foreach (var tb in label.Children.OfType<TextBlock>()) tb.Foreground = on ? Brushes.White : T.Text;
            if (zone.RenderTransform is ScaleTransform st) st.ScaleX = st.ScaleY = on ? 1.08 : 1;
        }
        zone.DragEnter += (_, e) => { Hot(true); e.Handled = true; };
        zone.DragLeave += (_, _) => Hot(false);
        zone.DragOver += (_, e) => { e.Effects = DragDropEffects.Move; e.Handled = true; };
        zone.Drop += (_, e) =>
        {
            e.Handled = true;
            Hot(false);
            if (Payload(e) is not { } p) return;
            p.from.Items.Remove(p.id);
            Store.Save();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { Rebuild(); App.SettingsWin?.Refresh(); });
        };
        return zone;
    }

    FrameworkElement GroupHeader(Group g)
    {
        var grid = new Grid { Margin = new Thickness(gap / 2, 10, gap / 2, 8), Background = Brushes.Transparent, AllowDrop = true };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var dot = new Shapes.Ellipse { Width = 7, Height = 7, Fill = Brush(g.Color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        var name = new TextBlock { Text = g.Name.ToUpperInvariant(), Foreground = T.SubText, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var count = new TextBlock { Text = g.Items.Count.ToString(), Foreground = T.SubText, Opacity = 0.6, FontSize = 11.5, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var line = new Shapes.Rectangle { Height = 1, Fill = T.Line, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 1, 0, 0) };
        Grid.SetColumn(name, 1); Grid.SetColumn(count, 2); Grid.SetColumn(line, 3);
        grid.Children.Add(dot); grid.Children.Add(name); grid.Children.Add(count); grid.Children.Add(line);
        grid.DragOver += (_, e) => { e.Effects = Store.S.LockLayout ? DragDropEffects.None : DragDropEffects.Move; e.Handled = true; };
        grid.Drop += (_, e) => { if (Payload(e) is { } p) { MoveItem(p.id, p.from, g, g.Items.Count); } e.Handled = true; };
        grid.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowGroupMenu(grid, g); };
        return grid;
    }

    FrameworkElement GroupPanel(Group g, double width)
    {
        var wrap = new WrapPanel { Width = width };
        foreach (var id in g.Items.ToList())
        {
            var t = BuildTile(new ItemRef(id, g));
            if (t != null) wrap.Children.Add(t);
        }
        if (wrap.Children.Count == 0)
        {
            wrap.Children.Add(new Border
            {
                Width = width - gap, Height = 54, Margin = new Thickness(gap / 2), CornerRadius = new CornerRadius(12),
                BorderBrush = T.Line, BorderThickness = new Thickness(1.5),
                Child = new TextBlock { Text = "Drag apps here, or right-click to add", Foreground = T.SubText, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        }
        var host = new Border { Background = Brushes.Transparent, AllowDrop = true, Child = wrap, Margin = new Thickness(0, 0, 0, 6) };
        host.DragOver += (_, e) => { e.Effects = Store.S.LockLayout ? DragDropEffects.None : DragDropEffects.Move; e.Handled = true; };
        host.Drop += (_, e) => { if (Payload(e) is { } p) MoveItem(p.id, p.from, g, g.Items.Count); e.Handled = true; };
        host.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowGroupMenu(host, g); };
        return host;
    }

    FrameworkElement TabStrip(List<Group> groups, int selected)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(gap / 2 - 4, 0, 0, 12) };
        for (int i = 0; i < groups.Count; i++)
        {
            int index = i;
            var g = groups[i];
            bool on = i == selected;
            var label = new TextBlock { Text = g.Name, FontSize = 13, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Foreground = on ? T.Text : T.SubText };
            var underline = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = on ? T.AccentBrush : Brushes.Transparent, Margin = new Thickness(0, 5, 0, 0) };
            var stack = new StackPanel();
            stack.Children.Add(label);
            stack.Children.Add(underline);
            var tab = new Border
            {
                Padding = new Thickness(12, 6, 12, 4), CornerRadius = new CornerRadius(8), Cursor = Cursors.Hand,
                Background = on ? T.TileHover : Brushes.Transparent, Child = stack, Margin = new Thickness(0, 0, 4, 0), AllowDrop = true,
            };
            tab.MouseLeftButtonUp += (_, _) => { Store.S.LastTab = index; Store.Save(); Rebuild(); };
            tab.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowGroupMenu(tab, g); };
            tab.DragEnter += (_, e) =>
            {
                tab.Background = T.AccentBrush;
                hoverTab = index;
                tabTimer?.Stop();
                tabTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                tabTimer.Tick += (_, _) => { tabTimer?.Stop(); if (hoverTab == index && Store.S.LastTab != index) { Store.S.LastTab = index; Rebuild(); } };
                tabTimer.Start();
            };
            tab.DragLeave += (_, _) => { hoverTab = -1; tabTimer?.Stop(); tab.Background = on ? T.TileHover : Brushes.Transparent; };
            tab.DragOver += (_, e) => { e.Effects = DragDropEffects.Move; e.Handled = true; };
            tab.Drop += (_, e) => { tabTimer?.Stop(); if (Payload(e) is { } p) MoveItem(p.id, p.from, g, g.Items.Count); e.Handled = true; };
            sp.Children.Add(tab);
        }
        return sp;
    }

    // ---------- tiles ----------

    Border? BuildTile(ItemRef r)
    {
        // Each group can have its own tile size.
        tile = r.Group.Px;
        iconSize = Math.Round(tile * 0.49);

        bool isCombo = r.ItemId.StartsWith("combo:");
        string name;
        if (isCombo)
        {
            var c = Store.ComboByItem(r.ItemId);
            if (c == null) return null;
            name = c.Name;
        }
        else
        {
            var a = Store.App(r.ItemId);
            if (a == null) return null;
            name = a.Name;
        }

        var shape = Store.S.TileShape;
        bool showBg = Store.S.ShowTileBackground;
        bool plateStyle = showBg && (T.Neon || shape == "Circle");

        // Without names a square tile is a little smaller, so the icons sit tighter.
        double side = r.Group.NamesShown ? tile : tile - Math.Round(tile * 0.15);
        var tileBorder = new Border
        {
            Width = side, Height = side, Margin = new Thickness(gap / 2),
            CornerRadius = new CornerRadius(shape == "Square" && showBg && !plateStyle ? 5 : Math.Max(16, tile * 0.17)),
            Background = plateStyle || !showBg ? Brushes.Transparent : TileFill(r, name, isCombo),
            BorderBrush = plateStyle || !showBg ? Brushes.Transparent : T.TileBorder,
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            AllowDrop = true,
            Tag = r,
            ToolTip = name,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
        };
        ToolTipService.SetInitialShowDelay(tileBorder, 900);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        FrameworkElement icon = isCombo ? ComboIcon(Store.ComboByItem(r.ItemId)!) : AppIcon(r.ItemId, name, iconSize);
        if (plateStyle)
        {
            var plate = new Border
            {
                Width = iconSize + 18, Height = iconSize + 18,
                CornerRadius = new CornerRadius(shape == "Square" ? 8 : shape == "Rounded" && !T.Neon ? 14 : (iconSize + 18) / 2),
                Background = T.Neon ? T.Plate : T.TileBg,
                BorderBrush = T.Neon ? T.AccentBrush : T.TileBorder,
                BorderThickness = new Thickness(T.Neon ? 2 : 1),
                Child = icon, HorizontalAlignment = HorizontalAlignment.Center,
            };
            if (T.Neon) plate.Effect = new DropShadowEffect { Color = T.Accent, BlurRadius = 16, ShadowDepth = 0, Opacity = 0.9 };
            icon.Width = icon.Height = iconSize * 0.82;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            stack.Children.Add(plate);
        }
        else stack.Children.Add(icon);

        if (r.Group.NamesShown)
        {
            stack.Children.Add(new TextBlock
            {
                Text = name, Foreground = T.Text, FontSize = Math.Clamp(Math.Round(tile / 8.0), 11, 20),
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = tile - 10,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, plateStyle ? 6 : 8, 0, 0),
            });
        }

        if (isCombo)
        {
            var c = Store.ComboByItem(r.ItemId)!;
            var grid = new Grid();
            grid.Children.Add(stack);
            grid.Children.Add(new Border
            {
                Background = T.AccentBrush, CornerRadius = new CornerRadius(6), Padding = new Thickness(5, 1, 5, 1),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0),
                Child = new TextBlock { Text = c.AppIds.Count.ToString(), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.White },
            });
            tileBorder.Child = grid;
        }
        else tileBorder.Child = stack;

        // Tall tiles and Covers: a tall card instead of the square tile. hv is the part that lights up on hover.
        Border hv = tileBorder;
        bool tallMode = r.Group.Style is "Tall" or "Covers";
        if (tallMode) hv = BuildTallCard(tileBorder, r, name, isCombo);

        var normalBg = hv.Background;
        var normalBorder = hv.BorderBrush;
        void Reset() { hv.Background = normalBg; hv.BorderBrush = normalBorder; hv.BorderThickness = new Thickness(tallMode ? 1.5 : 1); }

        tileBorder.MouseEnter += (_, _) =>
        {
            if (dragging) return;
            if (tallMode) { hv.BorderBrush = T.AccentBrush; hv.BorderThickness = new Thickness(2.5); return; }
            // A theme-coloured tile lightens on hover; solid and app colours keep their colour and just get the outline.
            if (!showBg || r.Group.Colour == "Theme") tileBorder.Background = T.TileHover;
            // With the tile background off, hover shows a soft highlight only, no outline.
            if (showBg) tileBorder.BorderBrush = T.AccentBrush;
        };
        tileBorder.MouseLeave += (_, _) => { Reset(); Scale(tileBorder, 1); };
        tileBorder.MouseLeftButtonDown += (_, e) => { pressTile = tileBorder; pressPoint = e.GetPosition(this); Scale(tileBorder, 0.95); e.Handled = true; };
        tileBorder.MouseMove += (_, e) =>
        {
            if (pressTile != tileBorder || e.LeftButton != MouseButtonState.Pressed || Store.S.LockLayout) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - pressPoint.X) < 6 && Math.Abs(p.Y - pressPoint.Y) < 6) return;
            pressTile = null;
            Scale(tileBorder, 1);
            StartDrag(tileBorder, r);
        };
        tileBorder.MouseLeftButtonUp += (_, e) =>
        {
            Scale(tileBorder, 1);
            if (pressTile == tileBorder) { pressTile = null; ActivateItem(r.ItemId); }
            e.Handled = true;
        };
        tileBorder.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowTileMenu(tileBorder, r); };

        tileBorder.DragOver += (_, e) =>
        {
            var p = Payload(e);
            if (p == null || p.Value.id == r.ItemId || Store.S.LockLayout) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            e.Effects = DragDropEffects.Move;
            bool after = e.GetPosition(tileBorder).X > tileBorder.ActualWidth / 2;
            hv.BorderBrush = T.AccentBrush;
            hv.BorderThickness = after ? new Thickness(1, 1, 4, 1) : new Thickness(4, 1, 1, 1);
            e.Handled = true;
        };
        tileBorder.DragLeave += (_, _) => Reset();
        tileBorder.Drop += (_, e) =>
        {
            Reset();
            e.Handled = true;
            if (Payload(e) is not { } p || p.id == r.ItemId) return;
            bool after = e.GetPosition(tileBorder).X > tileBorder.ActualWidth / 2;
            p.from.Items.Remove(p.id);
            int idx = r.Group.Items.IndexOf(r.ItemId);
            idx = idx < 0 ? r.Group.Items.Count : idx + (after ? 1 : 0);
            MoveItem(p.id, p.from, r.Group, idx);
        };
        return tileBorder;
    }

    /// <summary>A square tile's background: the theme's, a solid colour, or a gradient from the app's icon.</summary>
    Brush TileFill(ItemRef r, string name, bool isCombo)
    {
        switch (r.Group.Colour)
        {
            case "Solid":
                return Brush(r.Group.Solid);
            case "App":
                var tint = isCombo ? T.Accent : Covers.Tint(r.ItemId, name);
                return new LinearGradientBrush(Covers.Shade(tint, 0.95), Covers.Shade(tint, 0.5), new Point(0.2, 0), new Point(0.8, 1));
            default:
                return T.TileBg;
        }
    }

    /// <summary>Turns tileBorder into a Tall tile or Cover and returns the card inside it.</summary>
    Border BuildTallCard(Border tileBorder, ItemRef r, string name, bool isCombo)
    {
        bool covers = r.Group.Style == "Covers";
        double tw = Math.Round(tile * 1.45), th = Math.Round(tw * 1.5);
        var app = isCombo ? null : Store.App(r.ItemId);
        ImageSource? art = covers && app != null ? Covers.Load(app) : null;
        double radius = Math.Max(10, tw * 0.08);
        double nameSize = Math.Clamp(Math.Round(tw / 10.5), 11, 20);

        var card = new Border
        {
            Width = tw, Height = th, CornerRadius = new CornerRadius(radius),
            BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 6, Direction = 270, Opacity = 0.45, Color = Colors.Black },
        };
        var layer = new Grid();
        if (art != null)
        {
            card.Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
        }
        else
        {
            var tint = isCombo ? T.Accent : Covers.Tint(r.ItemId, name);
            card.Background = new LinearGradientBrush(Covers.Shade(tint, 1.18), Covers.Shade(tint, 0.32), new Point(0.2, 0), new Point(0.8, 1));
            double big = Math.Round(tw * 0.52);
            FrameworkElement icon = isCombo
                ? new Viewbox { Width = big, Height = big, Child = ComboIcon(Store.ComboByItem(r.ItemId)!) }
                : AppIcon(r.ItemId, name, big);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, th * 0.22, 0, 0);
            icon.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Direction = 270, Opacity = 0.4, Color = Colors.Black };
            layer.Children.Add(icon);
            if (!covers && r.Group.NamesShown)
            {
                layer.Children.Add(new Border
                {
                    VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(0, 0, radius, radius),
                    Padding = new Thickness(8, th * 0.12, 8, th * 0.07),
                    Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0x70, 0, 0, 0), 90),
                    Child = new TextBlock
                    {
                        Text = name, Foreground = Brushes.White, FontSize = nameSize, FontWeight = FontWeights.SemiBold,
                        TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center,
                    },
                });
            }
        }
        if (isCombo && Store.ComboByItem(r.ItemId) is { } c)
        {
            layer.Children.Add(new Border
            {
                Background = T.AccentBrush, CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 1, 6, 1),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0),
                Child = new TextBlock { Text = c.AppIds.Count.ToString(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White },
            });
        }
        card.Child = layer;

        var stack = new StackPanel();
        stack.Children.Add(card);
        bool nameBelow = covers && r.Group.NamesShown;
        if (nameBelow)
        {
            stack.Children.Add(new TextBlock
            {
                Text = name, Foreground = T.Text, FontSize = Math.Clamp(nameSize - 1, 11, 18), Opacity = 0.9,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = tw - 6,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0),
            });
        }
        tileBorder.Width = tw;
        tileBorder.Height = th + (nameBelow ? nameSize + 14 : 0);
        tileBorder.Background = Brushes.Transparent;
        tileBorder.BorderBrush = Brushes.Transparent;
        tileBorder.BorderThickness = new Thickness(0);
        tileBorder.CornerRadius = new CornerRadius(radius);
        tileBorder.Child = stack;
        return card;
    }

    static void Scale(Border b, double v)
    {
        if (b.RenderTransform is ScaleTransform st) { st.ScaleX = v; st.ScaleY = v; }
    }

    FrameworkElement AppIcon(string id, string name, double size)
    {
        var src = Icons.Load(id);
        if (src != null)
        {
            var img = new Image { Source = src, Width = size, Height = size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        var hue = Math.Abs(name.GetHashCode()) % Theme.Accents.Length;
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.26),
            Background = Brush(Theme.Accents[hue == 6 ? 0 : hue]),
            Child = new TextBlock
            {
                Text = name.Length > 0 ? name[..1].ToUpperInvariant() : "?", Foreground = Brushes.White,
                FontSize = size * 0.45, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    FrameworkElement ComboIcon(Combo c)
    {
        var grid = new UniformGrid { Rows = 2, Columns = 2, Margin = new Thickness(5) };
        foreach (var id in c.AppIds.Take(4))
        {
            var a = Store.App(id);
            var mini = AppIcon(id, a?.Name ?? "?", iconSize * 0.36);
            mini.Margin = new Thickness(1.5);
            grid.Children.Add(mini);
        }
        return new Border
        {
            Width = iconSize, Height = iconSize, CornerRadius = new CornerRadius(iconSize * 0.26),
            Background = T.Plate, BorderBrush = T.TileBorder, BorderThickness = new Thickness(1), Child = grid,
        };
    }

    // ---------- actions ----------

    void ActivateItem(string id)
    {
        if (id.StartsWith("combo:"))
        {
            var c = Store.ComboByItem(id);
            if (c == null) return;
            Launcher.LaunchCombo(c);
        }
        else
        {
            var a = Store.App(id);
            if (a == null || !Launcher.Launch(a)) return;
        }
        if (Store.S.CloseAfterLaunch && App.SettingsWin == null) HideLauncher();
    }

    void StartDrag(Border tileBorder, ItemRef r)
    {
        dragging = true;
        GiveFeedbackEventHandler follow = (_, e) => { ghost?.Follow(); e.UseDefaultCursors = false; Mouse.SetCursor(Cursors.Hand); e.Handled = true; };
        try
        {
            tileBorder.Background = T.TileHover;
            tileBorder.BorderBrush = T.AccentBrush;
            ghost = new DragGhost(tileBorder, Mouse.GetPosition(tileBorder));
            ghost.Follow();
            ghost.Show();
            ghost.Follow();
        }
        catch (Exception ex) { Log.Write("Drag ghost failed: " + ex.Message); ghost = null; }
        tileBorder.Opacity = 0.2;
        if (binZone != null) binZone.Visibility = Visibility.Visible;
        DragDrop.AddGiveFeedbackHandler(tileBorder, follow);
        try
        {
            var data = new DataObject(DragFormat, r.ItemId + "\n" + r.Group.Id);
            DragDrop.DoDragDrop(tileBorder, data, DragDropEffects.Move);
        }
        finally
        {
            DragDrop.RemoveGiveFeedbackHandler(tileBorder, follow);
            ghost?.Close();
            ghost = null;
            dragging = false;
            tileBorder.Opacity = 1;
            if (binZone != null) binZone.Visibility = Visibility.Collapsed;
            tabTimer?.Stop();
        }
    }

    static (string id, Group from)? Payload(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DragFormat)) return null;
        var parts = ((string)e.Data.GetData(DragFormat)).Split('\n');
        var g = Store.S.Groups.FirstOrDefault(x => x.Id == parts[1]) ?? Store.GroupOf(parts[0]);
        return g == null ? null : (parts[0], g);
    }

    void MoveItem(string id, Group from, Group to, int index)
    {
        from.Items.Remove(id);
        to.Items.Remove(id);
        to.Items.Insert(Math.Clamp(index, 0, to.Items.Count), id);
        Store.Save();
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { Rebuild(); App.SettingsWin?.Refresh(); });
    }

    void WithDialog(Action a)
    {
        Modal++;
        try { a(); }
        finally { Modal--; }
        ShowLauncher();
    }

    void ShowTileMenu(Border anchor, ItemRef r)
    {
        bool isCombo = r.ItemId.StartsWith("combo:");
        var app = isCombo ? null : Store.App(r.ItemId);
        var combo = isCombo ? Store.ComboByItem(r.ItemId) : null;
        var entries = new List<MenuEntry>
        {
            MenuEntry.Header(Store.DisplayName(r.ItemId)),
            new("\uE768", isCombo ? "Launch all" : "Open", () => ActivateItem(r.ItemId)),
        };
        if (app != null)
            entries.Add(new("\uE70F", app.IsWebsite ? "Edit website…" : "Edit app…", () => WithDialog(() => { if (EditAppWindow.Edit(app)) { Rebuild(); App.SettingsWin?.Refresh(); } })));
        else
            entries.Add(new("\uE8AC", "Rename", () => WithDialog(() => { if (AppActions.Rename(r.ItemId)) { Rebuild(); App.SettingsWin?.Refresh(); } })));
        if (combo != null)
            entries.Add(new("\uE70F", "Edit combo", () => App.OpenSettings("Combos")));

        entries.Add(MenuEntry.Sep);
        entries.Add(MenuEntry.Header("Group"));
        foreach (var g in Store.S.Groups)
        {
            var target = g;
            bool current = g == r.Group;
            entries.Add(new("\u25CF", g.Name, () => { if (!current) MoveItem(r.ItemId, r.Group, target, target.Items.Count); }) { GlyphColor = g.Color, Checked = current });
        }
        entries.Add(new("\uE710", "New group…", () => WithDialog(() =>
        {
            var g = AppActions.NewGroup();
            if (g != null) MoveItem(r.ItemId, r.Group, g, 0);
        })));

        entries.Add(MenuEntry.Sep);
        if (app != null && app.IsWebsite)
        {
            entries.Add(new("\uE8C8", "Copy web address", () => { try { Clipboard.SetText(app.Target); } catch { } }));
        }
        else if (app != null)
        {
            entries.Add(new("\uEA18", "Always run as administrator", () => { app.RunAsAdmin = !app.RunAsAdmin; Store.Save(); }) { Checked = app.RunAsAdmin });
            var loc = app.ExePath ?? (File.Exists(app.Target) ? app.Target : null);
            if (loc != null)
                entries.Add(new("\uE838", "Open file location", () =>
                {
                    try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{loc}\"") { UseShellExecute = true }); } catch { }
                    HideLauncher();
                }));
        }
        int idx = r.Group.Items.IndexOf(r.ItemId);
        if (idx > 0)
            entries.Add(new("\uE74A", "Move to start of group", () => MoveItem(r.ItemId, r.Group, r.Group, 0)));
        entries.Add(new("\uE711", "Remove from launcher", () => { r.Group.Items.Remove(r.ItemId); Store.Save(); Rebuild(); App.SettingsWin?.Refresh(); }) { Danger = true, });
        if (combo != null)
            entries.Add(new("\uE74D", "Delete combo", () => WithDialog(() =>
            {
                if (MessageBox.Show($"Delete the combo \"{combo.Name}\"?", "Launch Dock", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                Store.RemoveEverywhere(combo.ItemId);
                Store.S.Combos.Remove(combo);
                Store.Save();
                Rebuild();
                App.SettingsWin?.Refresh();
            })) { Danger = true });
        ShowMenu(anchor, entries, PlacementMode.MousePoint);
    }

    void ShowGroupMenu(FrameworkElement anchor, Group g)
    {
        var entries = new List<MenuEntry>
        {
            MenuEntry.Header(g.Name),
            new("\uE710", "Add apps…", () => App.OpenPicker(g)),
            new("\uE774", "Add website…", () => WithDialog(() =>
            {
                if (AddWebsiteWindow.Add(g) == null) return;
                Rebuild();
                App.SettingsWin?.Refresh();
            })),
            new("\uE8AC", "Rename group", () => WithDialog(() =>
            {
                var n = InputDialog.Ask("Rename group", "Group name", g.Name);
                if (string.IsNullOrWhiteSpace(n)) return;
                g.Name = n;
                Store.Save();
                App.SettingsWin?.Refresh();
            })),
            MenuEntry.Sep,
            MenuEntry.Header("Tile style"),
            StyleEntry(g, "Square"),
            StyleEntry(g, "Tall"),
            StyleEntry(g, "Covers"),
            MenuEntry.Sep,
            new("\uE8D2", "Show names", () =>
            {
                g.ShowNames = !g.NamesShown;
                Store.Save();
                Rebuild();
                App.SettingsWin?.Refresh();
            }) { Checked = g.NamesShown },
            new("\uE740", $"Tile size…  ({g.Px} px)", () => WithDialog(() => GroupSettingsWindow.Edit(g))),
        };
        if (g.Style == "Covers")
            entries.Add(new("\uE72C", "Look for covers again", () => { Covers.RetryAll(); Rebuild(); }));
        entries.Add(MenuEntry.Sep);
        entries.Add(new("\uE713", "Group settings…", () => WithDialog(() => GroupSettingsWindow.Edit(g))));
        if (g.HasOverrides)
            entries.Add(new("\uE777", "Reset to global settings", () =>
            {
                g.ResetToGlobal();
                Store.Save();
                Rebuild();
                App.SettingsWin?.Refresh();
            }));
        ShowMenu(anchor, entries, PlacementMode.MousePoint);
    }

    MenuEntry StyleEntry(Group g, string style)
    {
        string glyph = style switch { "Tall" => "\uE8A9", "Covers" => "\uE8B9", _ => "\uE80A" };
        return new(glyph, Group.StyleLabel(style), () =>
        {
            if (g.Style == style) return;
            g.TileStyle = style;
            Store.Save();
            Rebuild();
            App.SettingsWin?.Refresh();
        }) { Checked = g.Style == style };
    }

    // ---------- themed popup menu ----------

    public sealed class MenuEntry
    {
        public string Glyph, Text; public Action? Action;
        public bool Danger, Checked, IsSeparator, IsHeader; public string? Hint, GlyphColor;
        public MenuEntry(string glyph, string text, Action? action) { Glyph = glyph; Text = text; Action = action; }
        public static MenuEntry Sep => new("", "", null) { IsSeparator = true };
        public static MenuEntry Header(string t) => new("", t, null) { IsHeader = true };
    }

    Border MenuRow(string glyph, string text, Action act, Brush? fg = null, string? glyphColor = null, bool isChecked = false)
    {
        fg ??= T.Text;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = glyph == "●" ? FontFamily : IconFont, FontSize = glyph == "●" ? 11 : 14,
            Foreground = glyphColor != null ? Brush(glyphColor) : fg, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.9,
        });
        var tb = new TextBlock { Text = text, Foreground = fg, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(tb, 1);
        g.Children.Add(tb);
        if (isChecked)
        {
            var ck = new TextBlock { Text = "", FontFamily = IconFont, Foreground = T.AccentBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(ck, 2);
            g.Children.Add(ck);
        }
        var row = new Border { Padding = new Thickness(10, 8, 12, 8), CornerRadius = new CornerRadius(7), Background = Brushes.Transparent, Child = g, Cursor = Cursors.Hand };
        row.MouseEnter += (_, _) => row.Background = T.MenuHover;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseMenu(); act(); };
        return row;
    }

    void ShowMenu(FrameworkElement anchor, List<MenuEntry> entries, PlacementMode mode, bool alignRight = false)
    {
        CloseMenu();
        const double width = 232;
        var sp = new StackPanel();
        foreach (var en in entries)
        {
            if (en.IsSeparator) sp.Children.Add(new Border { Height = 1, Background = T.Line, Margin = new Thickness(8, 5, 8, 5) });
            else if (en.IsHeader) sp.Children.Add(new TextBlock { Text = en.Text, Foreground = T.SubText, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 6, 12, 4), TextTrimming = TextTrimming.CharacterEllipsis });
            else sp.Children.Add(MenuRow(en.Glyph, en.Text, en.Action ?? (() => { }), en.Danger ? T.Danger : null, en.GlyphColor, en.Checked));
        }
        var box = new Border
        {
            Width = width, Background = T.MenuBg, CornerRadius = new CornerRadius(12), Padding = new Thickness(5),
            BorderBrush = T.WindowBorder, BorderThickness = new Thickness(1), Child = sp,
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.45, Color = Colors.Black },
        };
        menu = new Popup
        {
            PlacementTarget = anchor, Placement = mode, AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade,
            Child = new Border { Padding = new Thickness(14), Child = box },
            HorizontalOffset = alignRight ? -(width + 28 - anchor.ActualWidth) + 14 : -14,
            VerticalOffset = mode == PlacementMode.Bottom ? -8 : -14,
        };
        menu.IsOpen = true;
    }

    void CloseMenu()
    {
        if (menu != null) { menu.IsOpen = false; menu = null; }
    }

    static SolidColorBrush Brush(string hex)
    {
        try { return Theme.B(hex); } catch { return Theme.B("#4AA3FF"); }
    }
}
