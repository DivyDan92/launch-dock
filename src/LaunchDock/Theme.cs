using System.Windows;
using System.Windows.Media;

namespace LaunchDock;

public sealed class Theme
{
    public string Name = "";
    public Brush WindowBg = Brushes.Black, WindowBorder = Brushes.Transparent, TileBg = Brushes.Black, TileHover = Brushes.Black,
        TileBorder = Brushes.Transparent, Text = Brushes.White, SubText = Brushes.Gray, Line = Brushes.Gray,
        MenuBg = Brushes.Black, MenuHover = Brushes.Gray, Plate = Brushes.Gray, Danger = B("#FF6B6B");
    public bool Neon;
    public double ShadowOpacity = 0.55;
    public Color Accent;
    public Brush AccentBrush = Brushes.DodgerBlue;
    public Color PreviewBg, PreviewTile;

    public static readonly string[] Names = { "Midnight Deck", "Frosted Glass", "Clean Light", "Neon" };
    public static readonly string[] Accents = { "#4AA3FF", "#2FD38B", "#FF5BD6", "#FFB020", "#FF5A5A", "#A78BFA", "#FFFFFF" };

    public static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static LinearGradientBrush G(string a, string b, bool diagonal = false)
    {
        var g = new LinearGradientBrush(C(a), C(b), diagonal ? new Point(0, 0) : new Point(0.5, 0), diagonal ? new Point(1, 1) : new Point(0.5, 1));
        g.Freeze();
        return g;
    }

    public static Theme Get(string name, string accentHex)
    {
        Color accent;
        try { accent = C(accentHex); } catch { accent = C("#4AA3FF"); }
        var ab = new SolidColorBrush(accent); ab.Freeze();
        var t = name switch
        {
            "Frosted Glass" => new Theme
            {
                WindowBg = G("#EE7B5CC9", "#EE2E8FA8", true), WindowBorder = B("#55FFFFFF"),
                TileBg = B("#2EFFFFFF"), TileHover = B("#4DFFFFFF"), TileBorder = B("#40FFFFFF"),
                Text = Brushes.White, SubText = B("#E6FFFFFF"), Line = B("#40FFFFFF"),
                MenuBg = B("#F23A2F6E"), MenuHover = B("#33FFFFFF"), Plate = B("#38FFFFFF"), ShadowOpacity = 0.35,
                PreviewBg = C("#8A6BD8"), PreviewTile = C("#B3FFFFFF"),
            },
            "Clean Light" => new Theme
            {
                WindowBg = B("#F6F7F9"), WindowBorder = B("#14000000"),
                TileBg = Brushes.White, TileHover = B("#EEF3FF"), TileBorder = B("#14000000"),
                Text = B("#2A2D34"), SubText = B("#7A7F8A"), Line = B("#E3E5EA"),
                MenuBg = Brushes.White, MenuHover = B("#EEF0F4"), Plate = B("#ECEEF2"), ShadowOpacity = 0.25, Danger = B("#D93636"),
                PreviewBg = C("#EEF0F3"), PreviewTile = C("#FFFFFF"),
            },
            "Neon" => new Theme
            {
                WindowBg = B("#F50A0616"), WindowBorder = new SolidColorBrush(Color.FromArgb(0x90, accent.R, accent.G, accent.B)),
                TileBg = Brushes.Transparent, TileHover = B("#14FFFFFF"), TileBorder = Brushes.Transparent,
                Text = B("#E8DCFF"), SubText = B("#C9A8FF"), Line = new SolidColorBrush(Color.FromArgb(0x40, accent.R, accent.G, accent.B)),
                MenuBg = B("#F21A1030"), MenuHover = B("#26FFFFFF"), Plate = B("#80000000"), Neon = true, ShadowOpacity = 0.6,
                PreviewBg = C("#0A0616"), PreviewTile = C("#00000000"),
            },
            _ => new Theme
            {
                WindowBg = B("#FA0C0D11"), WindowBorder = B("#14FFFFFF"),
                TileBg = G("#22232A", "#16171C"), TileHover = G("#2C2E37", "#1E1F25"), TileBorder = B("#12FFFFFF"),
                Text = B("#D9DBE1"), SubText = B("#8A8E99"), Line = B("#1F2026"),
                MenuBg = B("#1C1D23"), MenuHover = B("#2A2C35"), Plate = B("#2A2C34"),
                PreviewBg = C("#0C0D11"), PreviewTile = C("#22232A"),
            },
        };
        t.Name = Names.Contains(name) ? name : "Midnight Deck";
        t.Accent = accent;
        t.AccentBrush = ab;
        return t;
    }
}
