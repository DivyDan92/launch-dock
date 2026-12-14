using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;

namespace LaunchDock;

/// <summary>
/// Checks GitHub Releases for a newer Launch Dock and installs it. No server of our own:
/// each version is a release in a public GitHub repo with LaunchDock.exe (or a zip holding it) attached.
/// </summary>
public static class Updater
{
    public const string Repo = "DivyDan92/launch-dock";
    public static string ReleasesPage => $"https://github.com/{Repo}/releases";
    static readonly HttpClient Http = MakeClient();

    public sealed record Release(Version Version, string Tag, string Notes, string AssetUrl, bool IsZip, string Page);

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0);
    public static string CurrentText => $"{Current.Major}.{Current.Minor}" + (Current.Build > 0 ? $".{Current.Build}" : "");
    public static bool Busy { get; private set; }

    static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("LaunchDock-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    static Version? ParseVersion(string tag)
    {
        var t = tag.Trim().TrimStart('v', 'V');
        var cut = t.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut > 0) t = t[..cut];
        if (!Version.TryParse(t.Contains('.') ? t : t + ".0", out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>The newest release on GitHub, or null if there's none (or no internet).</summary>
    public static async Task<Release?> GetLatestAsync()
    {
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        if (!resp.IsSuccessStatusCode) { Log.Write($"Update check: GitHub answered {(int)resp.StatusCode}"); return null; }
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var ver = ParseVersion(tag);
        if (ver == null) return null;
        string? exeUrl = null, zipUrl = null;
        if (root.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                var url = a.GetProperty("browser_download_url").GetString() ?? "";
                if (name.Equals("LaunchDock.exe", StringComparison.OrdinalIgnoreCase)) exeUrl = url;
                else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.Contains("LaunchDock", StringComparison.OrdinalIgnoreCase)) zipUrl ??= url;
            }
        var asset = exeUrl ?? zipUrl;
        if (asset == null) return null;
        var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? ReleasesPage : ReleasesPage;
        return new Release(ver, tag, notes, asset, exeUrl == null, page);
    }

    /// <summary>Quiet check at startup, at most once a day. Prompts only when there's something new.</summary>
    public static async Task CheckOnStartupAsync()
    {
        var s = Store.S;
        if (!s.AutoUpdateCheck) return;
        if (s.LastUpdateCheck is { } last && DateTime.UtcNow - last < TimeSpan.FromHours(20)) return;
        await Task.Delay(TimeSpan.FromSeconds(8)); // let the launcher settle first
        try
        {
            var r = await GetLatestAsync();
            s.LastUpdateCheck = DateTime.UtcNow;
            Store.Save();
            if (r == null || r.Version <= Current || r.Tag == s.SkippedVersion) return;
            Prompt(r, fromButton: false);
        }
        catch (Exception ex) { Log.Write("Update check failed: " + ex.Message); }
    }

    /// <summary>Settings › About › Check for updates. Returns a short status line.</summary>
    public static async Task<string> CheckNowAsync()
    {
        try
        {
            var r = await GetLatestAsync();
            Store.S.LastUpdateCheck = DateTime.UtcNow;
            Store.Save();
            if (r == null) return "Couldn't find any releases. Check your internet connection and try again.";
            if (r.Version <= Current) return $"You're up to date (version {CurrentText}).";
            Prompt(r, fromButton: true);
            return $"Version {r.Version.ToString(3)} is available.";
        }
        catch (Exception ex)
        {
            Log.Write("Update check failed: " + ex.Message);
            return "Couldn't check for updates. Check your internet connection and try again.";
        }
    }

    static void Prompt(Release r, bool fromButton)
    {
        var notes = r.Notes.Trim();
        if (notes.Length > 700) notes = notes[..700].TrimEnd() + "…";
        var msg = $"Launch Dock {r.Version.ToString(3)} is available. You have {CurrentText}.\n\n" +
                  (notes.Length > 0 ? notes + "\n\n" : "") +
                  "Update now? Launch Dock will close, update and reopen in a few seconds. Your apps and settings are kept." +
                  (fromButton ? "" : "\n\nChoose No to skip this version, or Cancel to be reminded later.");
        App.Dock.Modal++;
        MessageBoxResult answer;
        try
        {
            answer = MessageBox.Show(msg, "Update available", fromButton ? MessageBoxButton.YesNo : MessageBoxButton.YesNoCancel,
                MessageBoxImage.Information, MessageBoxResult.Yes, MessageBoxOptions.None);
        }
        finally { App.Dock.Modal--; }
        if (answer == MessageBoxResult.Yes) _ = InstallAsync(r);
        else if (answer == MessageBoxResult.No && !fromButton) { Store.S.SkippedVersion = r.Tag; Store.Save(); }
    }

    /// <summary>Downloads the new exe, starts it, and quits. The new exe waits for this one to close, then installs itself over it.</summary>
    public static async Task InstallAsync(Release r)
    {
        if (Busy) return;
        Busy = true;
        try
        {
            var dir = Path.Combine(Store.LocalDir, "update");
            if (Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch { }
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "LaunchDock.exe");
            var download = r.IsZip ? Path.Combine(dir, "update.zip") : exe;
            using (var resp = await Http.GetAsync(r.AssetUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(download);
                await resp.Content.CopyToAsync(fs);
            }
            if (r.IsZip)
            {
                using var zip = ZipFile.OpenRead(download);
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("LaunchDock.exe", StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException("The download doesn't contain LaunchDock.exe.");
                entry.ExtractToFile(exe, true);
            }
            if (new FileInfo(exe).Length < 1_000_000) throw new InvalidDataException("The download looks incomplete.");

            Process.Start(new ProcessStartInfo(exe, $"--wait-for {Environment.ProcessId}") { UseShellExecute = true, WorkingDirectory = dir });
            Log.Write($"Updating to {r.Tag}");
            App.ExitApp();
        }
        catch (Exception ex)
        {
            Log.Write("Update failed: " + ex.Message);
            Busy = false;
            var open = MessageBox.Show($"The update couldn't be installed.\n\n{ex.Message}\n\nOpen the download page instead?",
                "Launch Dock", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (open == MessageBoxResult.Yes)
                try { Process.Start(new ProcessStartInfo(r.Page) { UseShellExecute = true }); } catch { }
        }
    }

    /// <summary>Called first thing by a freshly downloaded exe: wait for the old copy to close.</summary>
    public static void WaitForOldCopy(string[] args)
    {
        int i = Array.IndexOf(args, "--wait-for");
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out var pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(20000);
        }
        catch { } // already gone
        Thread.Sleep(300);
    }
}
