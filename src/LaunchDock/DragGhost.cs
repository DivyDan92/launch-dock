using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace LaunchDock;

/// <summary>A click-through picture of the tile that follows the mouse while it's being dragged.</summary>
public class DragGhost : Window
{
    const double Pad = 24;
    readonly Point grab;

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    public DragGhost(FrameworkElement tile, Point grabPoint)
    {
        grab = grabPoint;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        SizeToContent = SizeToContent.WidthAndHeight;

        double w = tile.ActualWidth, h = tile.ActualHeight;
        var dpi = VisualTreeHelper.GetDpi(tile);
        var rtb = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(w * dpi.DpiScaleX)), Math.Max(1, (int)Math.Ceiling(h * dpi.DpiScaleY)),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(tile), null, new Rect(0, 0, w, h));
        rtb.Render(dv);
        rtb.Freeze();

        Content = new Border
        {
            Margin = new Thickness(Pad),
            Child = new Image { Source = rtb, Width = w, Height = h },
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new TransformGroup { Children = { new ScaleTransform(1.08, 1.08), new RotateTransform(-4) } },
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 12, Direction = 270, Opacity = 0.55, Color = Colors.Black },
            Opacity = 0.95,
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            // transparent to the mouse, never activates, no taskbar/alt-tab entry
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x20 | 0x80 | 0x08000000 | 0x80000);
        };
    }

    public void Follow()
    {
        if (!GetCursorPos(out var p)) return;
        var src = PresentationSource.FromVisual(App.Dock);
        var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var pt = m.Transform(new Point(p.X, p.Y));
        Left = pt.X - grab.X - Pad;
        Top = pt.Y - grab.Y - Pad;
    }
}
