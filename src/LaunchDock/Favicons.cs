using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace LaunchDock;

/// <summary>
/// Website bookmarks: tidies typed addresses, reads a page's name, and finds the site's own icon.
/// The icon search reads the page's &lt;link rel="icon"&gt; and apple-touch-icon tags and its web app manifest,
/// tries the biggest first, then /favicon.ico, then Google's favicon service as a last resort.
/// </summary>
public static class Favicons
{
    static readonly HttpClient Http = MakeClient();

    static HttpClient MakeClient()
    {
        var h = new HttpClientHandler { AllowAutoRedirect = true, AutomaticDecompression = DecompressionMethods.All };
        var c = new HttpClient(h) { Timeout = TimeSpan.FromSeconds(12) };
        // Some sites only send their full page (and icon tags) to a normal browser.
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        c.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,image/*;q=0.9,*/*;q=0.8");
        return c;
    }

    /// <summary>Turns "youtube.com" into "https://youtube.com/". Null if it isn't a web address.</summary>
    public static string? Normalize(string? input)
    {
        var s = input?.Trim() ?? "";
        if (s.Length == 0 || s.Contains(' ')) return null;
        if (!Regex.IsMatch(s, @"^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase)) s = "https://" + s;
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        if (!u.Host.Contains('.') && u.Host != "localhost") return null;
        return u.AbsoluteUri;
    }

    /// <summary>A short name from the address alone: "www.youtube.com" becomes "Youtube".</summary>
    public static string NameFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        var host = u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
        var parts = host.Split('.');
        var main = parts.Length >= 2 ? parts[^2] : parts[0];
        if (parts.Length >= 3 && main.Length <= 3 && parts[^1].Length == 2) main = parts[^3]; // bbc.co.uk
        return main.Length > 0 ? char.ToUpperInvariant(main[0]) + main[1..] : host;
    }

    public record PageInfo(string Url, string? Name, string? Html);

    /// <summary>Downloads the page and reads its name. Never throws.</summary>
    public static async Task<PageInfo> ReadPage(string url)
    {
        try
        {
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            var final = resp.RequestMessage?.RequestUri?.AbsoluteUri ?? url;
            if (!resp.IsSuccessStatusCode) return new PageInfo(final, null, null);
            var type = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (!type.Contains("html")) return new PageInfo(final, null, null);
            // The head is all we need; cap the read so a huge page can't stall us.
            await using var stream = await resp.Content.ReadAsStreamAsync();
            var buf = new byte[768 * 1024];
            int total = 0, n;
            while (total < buf.Length && (n = await stream.ReadAsync(buf.AsMemory(total))) > 0) total += n;
            var html = System.Text.Encoding.UTF8.GetString(buf, 0, total);
            return new PageInfo(final, PageName(html), html);
        }
        catch (Exception ex)
        {
            Log.Write($"Couldn't read {url}: {ex.Message}");
            return new PageInfo(url, null, null);
        }
    }

    static string? PageName(string html)
    {
        string? Clean(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = Regex.Replace(WebUtility.HtmlDecode(s), @"\s+", " ").Trim();
            return s.Length == 0 ? null : s;
        }
        var site = Clean(MetaContent(html, "og:site_name") ?? MetaContent(html, "application-name"));
        if (site != null && site.Length <= 40) return site;
        var m = Regex.Match(html, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var title = Clean(m.Success ? m.Groups[1].Value : null);
        if (title == null) return null;
        // "Inbox (3) - Gmail" or "Home | Netflix": long titles keep the shortest part, which is usually the site.
        if (title.Length > 28)
        {
            var parts = Regex.Split(title, @"\s+[-|–—·:]\s+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            if (parts.Count > 1) title = parts.OrderBy(p => p.Length).First();
        }
        return title.Length > 40 ? title[..40].Trim() : title;
    }

    static string? MetaContent(string html, string key)
    {
        foreach (Match m in Regex.Matches(html, @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = m.Value;
            var prop = Attr(tag, "property") ?? Attr(tag, "name");
            if (prop != null && prop.Equals(key, StringComparison.OrdinalIgnoreCase)) return Attr(tag, "content");
        }
        return null;
    }

    static string? Attr(string tag, string name)
    {
        var m = Regex.Match(tag, $@"\b{name}\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return WebUtility.HtmlDecode(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
    }

    record Candidate(string Url, int Size);

    /// <summary>The site's icon, as big as it offers. Null if none could be found. Never throws.</summary>
    public static async Task<BitmapSource?> Fetch(string url, PageInfo? page = null)
    {
        try
        {
            page ??= await ReadPage(url);
            var baseUri = new Uri(page.Url);
            var list = new List<Candidate>();
            if (page.Html != null)
            {
                var b = Regex.Match(page.Html, @"<base\b[^>]*>", RegexOptions.IgnoreCase);
                if (b.Success && Attr(b.Value, "href") is { } bh && Uri.TryCreate(baseUri, bh, out var bu)) baseUri = bu;
                list.AddRange(LinkIcons(page.Html, baseUri));
                list.AddRange(await ManifestIcons(page.Html, baseUri));
            }
            var root = new Uri(baseUri.GetLeftPart(UriPartial.Authority) + "/");
            list.Add(new Candidate(new Uri(root, "apple-touch-icon.png").AbsoluteUri, 180));
            list.Add(new Candidate(new Uri(root, "favicon.ico").AbsoluteUri, 32));

            BitmapSource? best = null;
            var tried = new HashSet<string>();
            foreach (var c in list.OrderByDescending(c => c.Size))
            {
                if (!tried.Add(c.Url)) continue;
                var img = await Download(c.Url);
                if (img == null) continue;
                if (best == null || img.PixelWidth > best.PixelWidth) best = img;
                if (best.PixelWidth >= 96) break;
            }
            if (best == null || best.PixelWidth < 64)
            {
                var g = await Download($"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(baseUri.Host)}&sz=256");
                // Google sends a plain globe (16px) when it knows nothing about the site; only use real icons.
                if (g != null && g.PixelWidth > (best?.PixelWidth ?? 16)) best = g;
            }
            return best;
        }
        catch (Exception ex)
        {
            Log.Write($"Favicon failed for {url}: {ex.Message}");
            return null;
        }
    }

    static IEnumerable<Candidate> LinkIcons(string html, Uri baseUri)
    {
        foreach (Match m in Regex.Matches(html, @"<link\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = m.Value;
            var rel = Attr(tag, "rel")?.ToLowerInvariant();
            var href = Attr(tag, "href");
            if (rel == null || href == null || !rel.Contains("icon") || rel.Contains("mask-icon")) continue;
            if (IsSvg(href, Attr(tag, "type"))) continue;
            if (!Uri.TryCreate(baseUri, href, out var u) || (u.Scheme != "http" && u.Scheme != "https")) continue;
            int size = ParseSizes(Attr(tag, "sizes"));
            if (size == 0) size = rel.Contains("apple-touch-icon") ? 180 : 32;
            yield return new Candidate(u.AbsoluteUri, size);
        }
    }

    static async Task<List<Candidate>> ManifestIcons(string html, Uri baseUri)
    {
        var list = new List<Candidate>();
        try
        {
            var link = Regex.Matches(html, @"<link\b[^>]*>", RegexOptions.IgnoreCase).Select(m => m.Value)
                .FirstOrDefault(t => Attr(t, "rel")?.Equals("manifest", StringComparison.OrdinalIgnoreCase) == true);
            if (link == null || Attr(link, "href") is not { } href || !Uri.TryCreate(baseUri, href, out var mu)) return list;
            var json = await Http.GetStringAsync(mu);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("icons", out var icons) || icons.ValueKind != JsonValueKind.Array) return list;
            foreach (var i in icons.EnumerateArray())
            {
                if (!i.TryGetProperty("src", out var src) || src.GetString() is not { } s) continue;
                var type = i.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (IsSvg(s, type)) continue;
                // Maskable icons are cropped to a circle by phones and have wide padding; plain ones look better on a tile.
                var purpose = i.TryGetProperty("purpose", out var p) ? p.GetString() ?? "" : "";
                if (purpose.Contains("maskable") && !purpose.Contains("any")) continue;
                if (!Uri.TryCreate(mu, s, out var u)) continue;
                int size = ParseSizes(i.TryGetProperty("sizes", out var sz) ? sz.GetString() : null);
                list.Add(new Candidate(u.AbsoluteUri, Math.Min(size == 0 ? 96 : size, 512)));
            }
        }
        catch { }
        return list;
    }

    static bool IsSvg(string href, string? type) =>
        (type?.Contains("svg", StringComparison.OrdinalIgnoreCase) ?? false) ||
        href.Split('?')[0].EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ||
        href.StartsWith("data:", StringComparison.OrdinalIgnoreCase);

    static int ParseSizes(string? sizes)
    {
        if (string.IsNullOrWhiteSpace(sizes)) return 0;
        int best = 0;
        foreach (Match m in Regex.Matches(sizes, @"(\d+)\s*[xX]\s*(\d+)"))
            best = Math.Max(best, int.Parse(m.Groups[1].Value));
        return best;
    }

    static async Task<BitmapSource?> Download(string url)
    {
        try
        {
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;
            var type = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (type.Contains("html") || type.Contains("svg")) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length < 16 || bytes.Length > 4 * 1024 * 1024) return null;
            var dec = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = dec.Frames.OrderByDescending(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel).First();
            BitmapSource bmp = frame;
            if (bmp.PixelWidth < 8 || bmp.PixelHeight < 8) return null;
            if (bmp.Format != System.Windows.Media.PixelFormats.Bgra32 && bmp.Format != System.Windows.Media.PixelFormats.Pbgra32)
                bmp = new FormatConvertedBitmap(bmp, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
