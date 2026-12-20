using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LaunchDock;

public class AppEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"shell:AppsFolder\..." for scanned apps, or a file path for desktop/browsed items.</summary>
    public string Target { get; set; } = "";
    public string? ExePath { get; set; }
    public string Source { get; set; } = "Start menu";
    public bool RunAsAdmin { get; set; }
    public string? CustomIcon { get; set; }
    /// <summary>A picked cover image for the Covers tile style. Steam games get one automatically.</summary>
    public string? CustomCover { get; set; }
    public bool OnDesktop { get; set; }
    public bool IsNew { get; set; }
    public bool Missing { get; set; }
    /// <summary>A website bookmark: Target is the web address and the icon is the site's own.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsWebsite => Source == "Website";
    /// <summary>Added by hand (Browse or a website), so a rescan never marks it missing.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool UserAdded => Source is "Browsed" or "Website";
}

public class Group
{
    public string Id { get; set; } = NewId();
    public string Name { get; set; } = "Apps";
    public string Color { get; set; } = "#4AA3FF";
    public List<string> Items { get; set; } = new();
    /// <summary>"Square" (icon tiles), "Tall" (big icon on a colour gradient) or "Covers" (tall cover art).</summary>
    public string? TileStyle { get; set; }
    /// <summary>Tile width in pixels for this group. Null means use the global size.</summary>
    public int? TilePx { get; set; }
    /// <summary>Tile colour for this group: "Theme", "Solid" or "App". Null means use the global one.</summary>
    public string? TileColour { get; set; }
    /// <summary>This group's own solid colour (with TileColour "Solid"). Null means the global solid colour.</summary>
    public string? SolidColour { get; set; }

    // Effective values: the group's own setting, or the global one.
    [System.Text.Json.Serialization.JsonIgnore] public string Style => TileStyle ?? Store.S.TileStyle;
    [System.Text.Json.Serialization.JsonIgnore] public int Px => Math.Clamp(TilePx ?? Store.TilePx(), Store.MinTile, Store.MaxTile);
    [System.Text.Json.Serialization.JsonIgnore] public string Colour => TileColour ?? Store.S.TileColour;
    [System.Text.Json.Serialization.JsonIgnore] public string Solid => SolidColour ?? Store.S.SolidColour;
    [System.Text.Json.Serialization.JsonIgnore] public bool HasOverrides => TileStyle != null || TilePx != null || ShowNames != null || TileColour != null || SolidColour != null;
    public void ResetToGlobal() { TileStyle = null; TilePx = null; ShowNames = null; TileColour = null; SolidColour = null; }
    public static readonly string[] Colours = { "Theme", "Solid", "App" };
    public static string ColourLabel(string? c) => c switch { "Solid" => "Solid colour", "App" => "App's own colour", _ => "Theme colour" };
    public static readonly string[] SolidSwatches = { "#2A2F3A", "#1E3A5F", "#1F4D3A", "#4A2A55", "#5A2630", "#5C4317", "#3A3A3A", "#0F1012" };
    /// <summary>Show app names in this group. Null means follow Settings › Appearance › Show app names.</summary>
    public bool? ShowNames { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool NamesShown => ShowNames ?? Store.S.ShowNames;
    public static readonly string[] Styles = { "Square", "Tall", "Covers" };
    public static string StyleLabel(string? s) => s switch { "Tall" => "Tall tiles", "Covers" => "Covers", _ => "Square icons" };
    public static string NewId() => Guid.NewGuid().ToString("N")[..10];
}

public class Combo
{
    public string Id { get; set; } = Group.NewId();
    public string Name { get; set; } = "New combo";
    public List<string> AppIds { get; set; } = new();
    public bool SkipIfRunning { get; set; } = true;
    public int DelayMs { get; set; }
    public string ItemId => "combo:" + Id;
}

public class LauncherSettings
{
    public int Version { get; set; } = 2;
    public string Theme { get; set; } = "Midnight Deck";
    public string Accent { get; set; } = "#4AA3FF";
    public string TileShape { get; set; } = "Rounded";
    /// <summary>Global tile style for groups that don't pick their own: "Square", "Tall" or "Covers".</summary>
    public string TileStyle { get; set; } = "Square";
    /// <summary>Square tiles' background when Tile background is on: "Theme", "Solid" or "App" (from each icon's colours).</summary>
    public string TileColour { get; set; } = "Theme";
    public string SolidColour { get; set; } = "#2A2F3A";
    public string TileSize { get; set; } = "Medium";
    /// <summary>Tile width in pixels, set by the Appearance slider. 0 means "not set yet": use the old Small/Medium/Large.</summary>
    public int TilePx { get; set; }
    public bool ShowTileBackground { get; set; } = true;
    public bool ShowNames { get; set; } = true;
    public int Columns { get; set; } = 8;
    public string Layout { get; set; } = "Grouped page";
    public bool CloseAfterLaunch { get; set; } = true;
    public bool CloseOnClickOutside { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool Hotkey { get; set; }
    public bool LockLayout { get; set; }
    public int LastTab { get; set; }
    public bool SetupDone { get; set; }
    public bool AutoUpdateCheck { get; set; } = true;
    /// <summary>Optional free SteamGridDB API key, for covers of games that aren't on Steam.</summary>
    public string? SteamGridDbKey { get; set; }
    public DateTime? LastUpdateCheck { get; set; }
    public string? SkippedVersion { get; set; }
    public Dictionary<string, AppEntry> Apps { get; set; } = new();
    public List<Group> Groups { get; set; } = new();
    public List<Combo> Combos { get; set; } = new();
}

public static class Store
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LaunchDock");
    public static string FilePath => Path.Combine(Dir, "settings.json");
    public static string LocalDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaunchDock");
    public static string IconDir => Path.Combine(LocalDir, "icons");
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static LauncherSettings S { get; private set; } = new();
    public static bool IsFirstRun { get; private set; }

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                S = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(FilePath), Opt) ?? new();
                if (S.Version < 2)
                {
                    // Before 1.6 every group stored "Square" by default; that now means "use the global style".
                    foreach (var g in S.Groups) if (g.TileStyle == "Square") g.TileStyle = null;
                    S.Version = 2;
                }
            }
            else
                IsFirstRun = true;
        }
        catch (Exception ex)
        {
            Log.Write("Settings load failed: " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".broken", true); } catch { }
            S = new();
            IsFirstRun = true;
        }
    }

    public static void Replace(LauncherSettings s) { S = s; Save(); }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(S, Opt));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Write("Settings save failed: " + ex.Message); }
    }

    public static string Serialize(LauncherSettings s) => JsonSerializer.Serialize(s, Opt);
    public static LauncherSettings? Deserialize(string json) => JsonSerializer.Deserialize<LauncherSettings>(json, Opt);

    public const int MinTile = 64, MaxTile = 260;

    public static int TilePx()
    {
        int px = S.TilePx > 0 ? S.TilePx : S.TileSize switch { "Small" => 78, "Large" => 116, _ => 94 };
        return Math.Clamp(px, MinTile, MaxTile);
    }

    public static AppEntry? App(string id) => S.Apps.TryGetValue(id, out var a) ? a : null;
    public static Combo? ComboByItem(string itemId) => S.Combos.FirstOrDefault(c => c.ItemId == itemId);
    public static Group? GroupOf(string itemId) => S.Groups.FirstOrDefault(g => g.Items.Contains(itemId));

    public static string DisplayName(string itemId) =>
        itemId.StartsWith("combo:") ? ComboByItem(itemId)?.Name ?? "Combo" : App(itemId)?.Name ?? "App";

    public static void RemoveEverywhere(string itemId)
    {
        foreach (var g in S.Groups) g.Items.RemoveAll(i => i == itemId);
    }

    public static Group EnsureGroup(string name, string color, bool top = false)
    {
        var g = S.Groups.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (g != null) return g;
        g = new Group { Name = name, Color = color };
        if (top) S.Groups.Insert(0, g); else S.Groups.Add(g);
        return g;
    }

    /// <summary>Merge freshly scanned apps into settings, keeping the user's renames and choices.</summary>
    public static void Merge(List<AppEntry> scanned, bool firstRun)
    {
        var seen = new HashSet<string>();
        foreach (var a in scanned)
        {
            seen.Add(a.Id);
            if (S.Apps.TryGetValue(a.Id, out var ex))
            {
                ex.Target = a.Target;
                ex.ExePath = a.ExePath ?? ex.ExePath;
                ex.Missing = false;
                ex.OnDesktop |= a.OnDesktop;
                if (!ex.UserAdded) ex.Source = a.Source;
            }
            else
            {
                a.IsNew = !firstRun;
                S.Apps[a.Id] = a;
            }
        }
        foreach (var a in S.Apps.Values)
            if (!seen.Contains(a.Id) && !a.UserAdded)
                a.Missing = true;

        // Drop missing apps that are not on the launcher, so the list stays tidy.
        var onLauncher = S.Groups.SelectMany(g => g.Items).ToHashSet();
        foreach (var id in S.Apps.Values.Where(a => a.Missing && !onLauncher.Contains(a.Id)).Select(a => a.Id).ToList())
            S.Apps.Remove(id);
    }

    public static void SeedFirstRun()
    {
        if (S.Groups.Count == 0)
        {
            S.Groups.Add(new Group { Name = "Apps", Color = "#4AA3FF" });
        }
    }

    public static string Hash(string s)
    {
        var b = SHA1.HashData(Encoding.UTF8.GetBytes(s.ToLowerInvariant()));
        return Convert.ToHexString(b)[..14].ToLowerInvariant();
    }

    public static string CleanName(string name)
    {
        var n = name.Trim();
        if (n.StartsWith("Shortcut to ", StringComparison.OrdinalIgnoreCase)) n = n[12..];
        foreach (var suf in new[] { " - Shortcut", " - shortcut", ".lnk", ".exe", ".url" })
            if (n.EndsWith(suf, StringComparison.OrdinalIgnoreCase)) n = n[..^suf.Length];
        return n.Trim();
    }
}

public static class Log
{
    public static void Write(string msg)
    {
        try
        {
            Directory.CreateDirectory(Store.LocalDir);
            File.AppendAllText(Path.Combine(Store.LocalDir, "log.txt"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {msg}{Environment.NewLine}");
        }
        catch { }
    }
}

public static class Sta
{
    public static Task<T> Run<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try { tcs.SetResult(f()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return tcs.Task;
    }

    public static Task Run(Action a) => Run<bool>(() => { a(); return true; });
}
