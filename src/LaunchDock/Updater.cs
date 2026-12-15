using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Threading;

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
        // Markdown pictures in the notes are for the GitHub page; leave them out of the prompt.
        var notes = System.Text.RegularExpressions.Regex.Replace(r.Notes, @"!\[[^\]]*\]\([^)]*\)", "").Trim();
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

    /// <summary>
    /// Downloads the new exe with a progress window, starts it, and quits. The new exe waits for this one
    /// to close, installs itself over it and reopens Launch Dock (see <see cref="FinishInstall"/>).
    /// </summary>
    public static async Task InstallAsync(Release r)
    {
        if (Busy) return;
        Busy = true;
        App.SettingsWin?.Close();
        App.Dock.HideLauncher();
        var win = new UpdateWindow($"Updating to Launch Dock {r.Version.ToString(3)}");
        using var cts = new CancellationTokenSource();
        win.CancelRequested += () => cts.Cancel();
        win.Set("Starting download…", 0, canCancel: true);
        App.Dock.Modal++;
        win.Show();
        try
        {
            var dir = Path.Combine(Store.LocalDir, "update");
            if (Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch { }
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "LaunchDock.exe");
            var download = r.IsZip ? Path.Combine(dir, "update.zip") : exe;
            using (var resp = await Http.GetAsync(r.AssetUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token))
            {
                resp.EnsureSuccessStatusCode();
                long? total = resp.Content.Headers.ContentLength;
                await using var src = await resp.Content.ReadAsStreamAsync(cts.Token);
                await using var fs = File.Create(download);
                var buf = new byte[81920];
                long got = 0;
                var lastUi = DateTime.MinValue;
                int n;
                while ((n = await src.ReadAsync(buf, cts.Token)) > 0)
                {
                    await fs.WriteAsync(buf.AsMemory(0, n), cts.Token);
                    got += n;
                    if ((DateTime.UtcNow - lastUi).TotalMilliseconds > 100)
                    {
                        lastUi = DateTime.UtcNow;
                        win.Set(total is > 0
                            ? $"Downloading…  {got / 1048576.0:0.0} of {total.Value / 1048576.0:0.0} MB"
                            : $"Downloading…  {got / 1048576.0:0.0} MB", total is > 0 ? got * 100.0 / total.Value : null, canCancel: true);
                    }
                }
            }
            win.Set("Installing…", 100);
            if (r.IsZip)
            {
                await Task.Run(() =>
                {
                    using var zip = ZipFile.OpenRead(download);
                    var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals("LaunchDock.exe", StringComparison.OrdinalIgnoreCase))
                                ?? throw new InvalidDataException("The download doesn't contain LaunchDock.exe.");
                    entry.ExtractToFile(exe, true);
                });
            }
            if (new FileInfo(exe).Length < 1_000_000) throw new InvalidDataException("The download looks incomplete.");

            win.Set("Restarting Launch Dock…", null);
            await Task.Delay(400);
            Process.Start(new ProcessStartInfo(exe, $"--wait-for {Environment.ProcessId}") { UseShellExecute = true, WorkingDirectory = dir });
            Log.Write($"Updating to {r.Tag}");
            App.ExitApp();
        }
        catch (OperationCanceledException)
        {
            win.Close();
            App.Dock.Modal--;
            Busy = false;
        }
        catch (Exception ex)
        {
            Log.Write("Update failed: " + ex.Message);
            win.Close();
            App.Dock.Modal--;
            Busy = false;
            var open = MessageBox.Show($"The update couldn't be installed.\n\n{ex.Message}\n\nOpen the download page instead?",
                "Launch Dock", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (open == MessageBoxResult.Yes)
                try { Process.Start(new ProcessStartInfo(r.Page) { UseShellExecute = true }); } catch { }
        }
    }

    /// <summary>
    /// Run by a freshly downloaded exe (started with --wait-for &lt;pid&gt;): shows "Installing update", waits for the
    /// old copy to close, copies itself over it, then opens the installed copy. Returns the exit code.
    /// </summary>
    public static int FinishInstall(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var win = new UpdateWindow("Updating Launch Dock");
        win.Set("Waiting for Launch Dock to close…", null);
        int result = 1;
        string? error = null;
        app.Startup += async (_, _) =>
        {
            win.Show();
            try
            {
                bool ok = await Task.Run(() =>
                {
                    WaitForOldCopy(args, 10000);
                    // Older versions can get stuck on an error box while quitting; close any copy that's still open.
                    CloseOtherCopies();
                    return Install.CopyToInstallDir();
                });
                if (!ok) error = "Launch Dock's old copy is still in use, so the update couldn't replace it.";
                else
                {
                    win.Set("Opening Launch Dock…", 100);
                    Process.Start(new ProcessStartInfo(Install.InstalledExe, "--show") { UseShellExecute = true });
                    await Task.Delay(1200);
                    result = 0;
                }
            }
            catch (Exception ex) { error = ex.Message; Log.Write("Update install failed: " + ex.Message); }
            win.Close();
            if (error != null)
            {
                MessageBox.Show($"The update couldn't be installed.\n\n{error}\n\nRestart your PC, then run Launch Dock again. " +
                                $"If it still won't update, download LaunchDock.exe from {ReleasesPage} and run it.",
                    "Launch Dock", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            app.Shutdown(result);
        };
        app.Run();
        return result;
    }

    /// <summary>Closes every other running Launch Dock (not this process) and waits for them to go.</summary>
    public static void CloseOtherCopies()
    {
        int me = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("LaunchDock"))
        {
            using (p)
            {
                if (p.Id == me) continue;
                try
                {
                    if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); }
                }
                catch (Exception ex) { Log.Write($"Couldn't close old copy {p.Id}: {ex.Message}"); }
            }
        }
        Thread.Sleep(300);
    }

    /// <summary>Called first thing by a freshly downloaded exe: wait for the old copy to close.</summary>
    public static void WaitForOldCopy(string[] args, int timeoutMs = 20000)
    {
        int i = Array.IndexOf(args, "--wait-for");
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out var pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(timeoutMs);
        }
        catch { } // already gone
        Thread.Sleep(300);
    }
}
