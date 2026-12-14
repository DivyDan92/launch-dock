using System.IO;
using System.Text.RegularExpressions;

namespace LaunchDock;

/// <summary>Finds installed apps the same way the Start menu's "All apps" list does, plus desktop shortcuts.</summary>
public static class Scanner
{
    static readonly Regex Junk = new(@"\b(uninstall|uninstaller|readme|read me|help|manual|documentation|release notes|license|website|web site|changelog|what's new)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly string[] JunkExt = { ".chm", ".txt", ".pdf", ".htm", ".html", ".rtf", ".md", ".log", ".ini", ".xml", ".hlp" };

    public static List<AppEntry> Scan()
    {
        var found = new Dictionary<string, AppEntry>();
        try { ScanAppsFolder(found); } catch (Exception ex) { Log.Write("AppsFolder scan failed: " + ex.Message); }
        try { ScanDesktop(found); } catch (Exception ex) { Log.Write("Desktop scan failed: " + ex.Message); }
        return found.Values.ToList();
    }

    static bool IsJunk(string name, string path)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        if (Junk.IsMatch(name)) return true;
        if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return true;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return JunkExt.Contains(ext);
    }

    static void ScanAppsFolder(Dictionary<string, AppEntry> found)
    {
        var t = Type.GetTypeFromProgID("Shell.Application");
        if (t == null) return;
        dynamic shell = Activator.CreateInstance(t)!;
        dynamic folder = shell.NameSpace("shell:AppsFolder");
        dynamic items = folder.Items();
        int n = items.Count;
        for (int i = 0; i < n; i++)
        {
            try
            {
                dynamic item = items.Item(i);
                string name = item.Name;
                string path = item.Path;
                if (string.IsNullOrEmpty(path) || IsJunk(name, path)) continue;
                if (name.Equals("Launch Dock", StringComparison.OrdinalIgnoreCase)) continue;
                bool store = path.Contains('!') && !path.Contains('\\');
                var a = new AppEntry
                {
                    Id = Store.Hash("af|" + path),
                    Name = Store.CleanName(name),
                    Target = @"shell:AppsFolder\" + path,
                    ExePath = ResolveExe(path),
                    Source = store ? "Store app" : "Start menu",
                };
                found[a.Id] = a;
            }
            catch (Exception ex) { Log.Write("AppsFolder item skipped: " + ex.Message); }
        }
    }

    static void ScanDesktop(Dictionary<string, AppEntry> found)
    {
        var dirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        };
        var exts = new[] { ".lnk", ".url", ".exe", ".appref-ms" };
        foreach (var dir in dirs.Where(Directory.Exists).Distinct())
        {
            foreach (var f in Directory.EnumerateFiles(dir))
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (!exts.Contains(ext)) continue;
                var name = Store.CleanName(Path.GetFileNameWithoutExtension(f));
                if (IsJunk(name, f) || name.Equals("Launch Dock", StringComparison.OrdinalIgnoreCase)) continue;

                string? exe = ext == ".exe" ? f : ext == ".lnk" ? ResolveLnk(f) : null;
                if (exe != null && !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe = null;

                // Same app already found through the Start menu? Just mark it as being on the desktop.
                var match = found.Values.FirstOrDefault(a =>
                    (exe != null && a.ExePath != null && a.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase)) ||
                    a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (match != null) { match.OnDesktop = true; continue; }

                var e = new AppEntry
                {
                    Id = Store.Hash("f|" + f),
                    Name = name,
                    Target = f,
                    ExePath = exe,
                    Source = "Desktop",
                    OnDesktop = true,
                };
                found[e.Id] = e;
            }
        }
    }

    public static string? ResolveExe(string appsFolderPath)
    {
        try
        {
            string? full = null;
            if (appsFolderPath.StartsWith("{"))
            {
                int end = appsFolderPath.IndexOf('}');
                if (end > 0 && Guid.TryParse(appsFolderPath[..(end + 1)], out var g))
                {
                    var root = Native.KnownFolder(g);
                    if (root != null) full = Path.Combine(root, appsFolderPath[(end + 1)..].TrimStart('\\'));
                }
            }
            else if (Path.IsPathRooted(appsFolderPath)) full = appsFolderPath;
            if (full != null && full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(full)) return full;
        }
        catch { }
        return null;
    }

    public static string? ResolveLnk(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return null;
            dynamic ws = Activator.CreateInstance(t)!;
            dynamic sc = ws.CreateShortcut(lnk);
            string target = sc.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch { return null; }
    }

    public static AppEntry FromFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        string? exe = ext == ".exe" ? path : ext == ".lnk" ? ResolveLnk(path) : null;
        return new AppEntry
        {
            Id = Store.Hash("b|" + path),
            Name = Store.CleanName(Path.GetFileNameWithoutExtension(path)),
            Target = path,
            ExePath = exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : null,
            Source = "Browsed",
        };
    }
}
