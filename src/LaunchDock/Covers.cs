using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LaunchDock;

/// <summary>
/// Tall cover art for the "Covers" tile style. Steam games get their official 600x900 library art
/// downloaded once; any app can have a cover picked by hand in Edit app.
/// </summary>
public static class Covers
{
    public static string Dir => Path.Combine(Store.LocalDir, "covers");
    static readonly Dictionary<string, ImageSource?> Mem = new();
    static readonly Dictionary<string, Color> Tints = new();
    static readonly HashSet<string> Tried = new();
    static readonly HttpClient Http = MakeClient();
    static bool fetching;

    static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LaunchDock");
        return c;
    }

    static string CachePath(string id) => Path.Combine(Dir, id + ".jpg");

    public static string? PathFor(AppEntry a)
    {
        if (!string.IsNullOrEmpty(a.CustomCover) && File.Exists(a.CustomCover)) return a.CustomCover;
        var p = CachePath(a.Id);
        return File.Exists(p) ? p : null;
    }

    public static ImageSource? Load(AppEntry a)
    {
        if (Mem.TryGetValue(a.Id, out var c)) return c;
        var p = PathFor(a);
        ImageSource? img = p == null ? null : LoadFile(p);
        if (img != null) Mem[a.Id] = img;
        return img;
    }

    public static ImageSource? LoadFile(string path)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bi.UriSource = new Uri(path);
            bi.DecodePixelWidth = 600;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    public static void Invalidate(string id) { Mem.Remove(id); Tried.Remove(id); }

    /// <summary>Copies a picked image into Launch Dock's own folder, so moving the original doesn't lose it.</summary>
    public static string? Import(string file, string id)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var dest = Path.Combine(Dir, id + "-custom" + Path.GetExtension(file).ToLowerInvariant());
            File.Copy(file, dest, true);
            return dest;
        }
        catch (Exception ex) { Log.Write("Cover copy failed: " + ex.Message); return file; }
    }

    // ---------- Steam ----------

    static readonly Regex RunGameId = new(@"steam://(?:rungameid|run)/(\d+)", RegexOptions.IgnoreCase);

    public static string? SteamAppId(AppEntry a)
    {
        try
        {
            var m = RunGameId.Match(a.Target);
            if (m.Success) return m.Groups[1].Value;
            if (a.Target.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && File.Exists(a.Target))
            {
                m = RunGameId.Match(File.ReadAllText(a.Target));
                if (m.Success) return m.Groups[1].Value;
            }
            // An exe inside ...\steamapps\common\<folder>\ : look up that folder in the Steam library's app manifests.
            var exe = a.ExePath ?? (a.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a.Target : null);
            if (exe == null) return null;
            int i = exe.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            var steamapps = exe[..(i + 10)];
            var rest = exe[(i + 18)..];
            var folder = rest.Split('\\')[0];
            foreach (var acf in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(acf);
                var dir = Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
                if (dir.Success && dir.Groups[1].Value.Equals(folder, StringComparison.OrdinalIgnoreCase))
                {
                    var id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"");
                    if (id.Success) return id.Groups[1].Value;
                }
            }
        }
        catch { }
        return null;
    }

    /// <summary>Downloads Steam covers for the apps in Covers groups that don't have one yet, then redraws the launcher.</summary>
    public static async void FetchMissing()
    {
        if (fetching) return;
        var want = Store.S.Groups.Where(g => g.TileStyle == "Covers").SelectMany(g => g.Items)
            .Select(Store.App).OfType<AppEntry>()
            .Where(a => PathFor(a) == null && !Tried.Contains(a.Id)).ToList();
        if (want.Count == 0) return;
        fetching = true;
        bool any = false;
        try
        {
            foreach (var a in want)
            {
                Tried.Add(a.Id);
                var appId = await Task.Run(() => SteamAppId(a));
                if (appId == null) continue;
                foreach (var url in new[]
                {
                    $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg",
                    $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg",
                    $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg",
                })
                {
                    try
                    {
                        using var resp = await Http.GetAsync(url);
                        if (!resp.IsSuccessStatusCode) continue;
                        var bytes = await resp.Content.ReadAsByteArrayAsync();
                        if (bytes.Length < 2000) continue;
                        Directory.CreateDirectory(Dir);
                        await File.WriteAllBytesAsync(CachePath(a.Id), bytes);
                        Mem.Remove(a.Id);
                        any = true;
                        break;
                    }
                    catch (Exception ex) { Log.Write($"Cover download failed for {a.Name}: {ex.Message}"); }
                }
            }
        }
        finally { fetching = false; }
        if (any) _ = Application.Current.Dispatcher.BeginInvoke(() => App.Dock.Rebuild());
    }

    // ---------- colours for Tall tiles ----------

    /// <summary>The main colour of an app's icon, for its Tall tile's gradient.</summary>
    public static Color Tint(string id, string name)
    {
        if (Tints.TryGetValue(id, out var c)) return c;
        // Only remember colours taken from a real icon: the icon may still be on its way.
        if (FromIcon(id) is { } fromIcon) { Tints[id] = fromIcon; return fromIcon; }
        return Fallback(name);
    }

    public static void InvalidateTint(string id) => Tints.Remove(id);

    static Color Fallback(string name)
    {
        var hue = Math.Abs(name.GetHashCode()) % Theme.Accents.Length;
        return ((SolidColorBrush)Theme.B(Theme.Accents[hue])).Color;
    }

    static Color? FromIcon(string id)
    {
        try
        {
            var p = Icons.CachePath(id);
            if (!File.Exists(p)) return null;
            var dec = BitmapDecoder.Create(new Uri(p), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
            BitmapSource src = new FormatConvertedBitmap(dec.Frames[0], PixelFormats.Bgra32, null, 0);
            if (src.PixelWidth > 64) src = new TransformedBitmap(src, new ScaleTransform(64.0 / src.PixelWidth, 64.0 / src.PixelHeight));
            int w = src.PixelWidth, h = src.PixelHeight;
            var px = new byte[w * h * 4];
            src.CopyPixels(px, w * 4, 0);
            // Weight each visible pixel by how colourful it is, so a logo's brand colour wins over white or black.
            double r = 0, g = 0, b = 0, wsum = 0, gr = 0, gg = 0, gb = 0, gw = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double a = px[i + 3] / 255.0;
                if (a < 0.5) continue;
                double B = px[i], G = px[i + 1], R = px[i + 2];
                double max = Math.Max(R, Math.Max(G, B)), min = Math.Min(R, Math.Min(G, B));
                double sat = max == 0 ? 0 : (max - min) / max;
                double wt = sat * sat * (max / 255.0);
                r += R * wt; g += G * wt; b += B * wt; wsum += wt;
                gr += R; gg += G; gb += B; gw++;
            }
            if (wsum > gw * 0.02 && wsum > 0) return Color.FromRgb((byte)(r / wsum), (byte)(g / wsum), (byte)(b / wsum));
            if (gw > 0) return Color.FromRgb((byte)(gr / gw), (byte)(gg / gw), (byte)(gb / gw));
        }
        catch { }
        return null;
    }

    public static Color Shade(Color c, double f) =>
        f >= 1
            ? Color.FromRgb((byte)(c.R + (255 - c.R) * (f - 1)), (byte)(c.G + (255 - c.G) * (f - 1)), (byte)(c.B + (255 - c.B) * (f - 1)))
            : Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
}
