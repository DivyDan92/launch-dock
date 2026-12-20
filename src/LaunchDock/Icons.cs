using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LaunchDock;

/// <summary>
/// Pulls each app's own icon from Windows at 256px. Launch Dock draws its own tiles, so the
/// shortcut-arrow overlay Explorer adds is never part of the image.
/// </summary>
public static class Icons
{
    static readonly Dictionary<string, ImageSource?> Mem = new();

    public static string CachePath(string id) => Path.Combine(Store.IconDir, id + ".png");

    public static void Extract(AppEntry a, bool force = false)
    {
        var path = CachePath(a.Id);
        if (!force && File.Exists(path)) return;
        try
        {
            BitmapSource? bmp = null;
            var custom = a.CustomIcon;
            if (!string.IsNullOrEmpty(custom) && File.Exists(custom))
            {
                var ext = Path.GetExtension(custom).ToLowerInvariant();
                if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".ico")
                    bmp = LoadImageFile(custom);
                else
                    bmp = GetShellImage(custom, 256);
            }
            if (bmp == null && a.IsWebsite)
            {
                bmp = Task.Run(() => Favicons.Fetch(a.Target)).GetAwaiter().GetResult();
                if (bmp == null) return;
            }
            bmp ??= GetShellImage(a.Target, 256);
            if (bmp == null && a.ExePath != null) bmp = GetShellImage(a.ExePath, 256);
            if (bmp == null) return;
            Directory.CreateDirectory(Store.IconDir);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
        }
        catch (Exception ex) { Log.Write($"Icon failed for {a.Name}: {ex.Message}"); }
    }

    /// <summary>A picture of what an icon file will look like, for the Edit app window. Null if it can't be read.</summary>
    public static BitmapSource? Preview(string file)
    {
        try
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            return ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".ico" ? LoadImageFile(file) : GetShellImage(file, 256);
        }
        catch { return null; }
    }

    static BitmapSource? LoadImageFile(string file)
    {
        var dec = BitmapDecoder.Create(new Uri(file), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var best = dec.Frames.OrderByDescending(f => f.PixelWidth).First();
        best.Freeze();
        return best;
    }

    static BitmapSource? GetShellImage(string parsingName, int size)
    {
        var iid = typeof(Native.IShellItemImageFactory).GUID;
        if (Native.SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var factory) != 0 || factory == null)
            return null;
        try
        {
            int hr = factory.GetImage(new Native.SIZE { cx = size, cy = size },
                Native.SIIGBF_BIGGERSIZEOK | Native.SIIGBF_ICONONLY, out var hbm);
            if (hr != 0 || hbm == IntPtr.Zero) return null;
            try { return FromHBitmap(hbm); }
            finally { Native.DeleteObject(hbm); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }

    static BitmapSource? FromHBitmap(IntPtr hbm)
    {
        var bm = new Native.BITMAP();
        if (Native.GetObject(hbm, Marshal.SizeOf<Native.BITMAP>(), ref bm) == 0) return null;
        int w = bm.bmWidth, h = Math.Abs(bm.bmHeight);
        if (w <= 0 || h <= 0) return null;

        var bi = new Native.BITMAPINFO();
        bi.bmiHeader.biSize = (uint)Marshal.SizeOf<Native.BITMAPINFOHEADER>();
        bi.bmiHeader.biWidth = w;
        bi.bmiHeader.biHeight = -h; // top-down
        bi.bmiHeader.biPlanes = 1;
        bi.bmiHeader.biBitCount = 32;
        var px = new byte[w * h * 4];
        var hdc = Native.GetDC(IntPtr.Zero);
        try { if (Native.GetDIBits(hdc, hbm, 0, (uint)h, px, ref bi, 0) == 0) return null; }
        finally { Native.ReleaseDC(IntPtr.Zero, hdc); }

        bool anyAlpha = false;
        for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;

        // Apps without a large icon come back as a small icon in the middle of a big empty canvas.
        // Crop to the visible part so every tile's icon fills its space.
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 10)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        int cx = 0, cy = 0, cw = w, ch = h;
        if (maxX >= 0)
        {
            int bw = maxX - minX + 1, bh = maxY - minY + 1;
            int side = Math.Max(bw, bh);
            if (side < w * 0.7)
            {
                side = Math.Min(w, side + Math.Max(2, side / 12));
                cx = Math.Clamp(minX + bw / 2 - side / 2, 0, w - side);
                cy = Math.Clamp(minY + bh / 2 - side / 2, 0, h - side);
                cw = ch = side;
            }
        }
        var outPx = new byte[cw * ch * 4];
        for (int y = 0; y < ch; y++)
            Buffer.BlockCopy(px, ((cy + y) * w + cx) * 4, outPx, y * cw * 4, cw * 4);

        var src = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Pbgra32, null, outPx, cw * 4);
        src.Freeze();
        return src;
    }

    public static ImageSource? Load(string id)
    {
        if (Mem.TryGetValue(id, out var cached)) return cached;
        ImageSource? img = null;
        var p = CachePath(id);
        if (File.Exists(p))
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bi.UriSource = new Uri(p);
                bi.EndInit();
                bi.Freeze();
                img = bi;
            }
            catch { }
        }
        if (img != null) Mem[id] = img;
        return img;
    }

    public static void Invalidate(string? id = null)
    {
        if (id == null) Mem.Clear(); else Mem.Remove(id);
    }
}
