using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace LaunchDock;

/// <summary>First-run setup: copies the exe somewhere permanent and makes the single desktop shortcut.</summary>
public static class Install
{
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Launch Dock");
    public static string InstalledExe => Path.Combine(InstallDir, "LaunchDock.exe");
    public static string CurrentExe => Environment.ProcessPath ?? InstalledExe;
    static string DesktopLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Launch Dock.lnk");
    static string StartLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Launch Dock.lnk");

    public static bool IsInstalledCopy =>
        string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    /// <summary>Copies this exe to the install folder and refreshes the shortcuts. Used by updates.</summary>
    public static bool CopyToInstallDir()
    {
        try
        {
            Directory.CreateDirectory(InstallDir);
            for (int i = 0; ; i++)
            {
                try { File.Copy(CurrentExe, InstalledExe, true); break; }
                catch (IOException) when (i < 30) { Thread.Sleep(500); }
            }
            CreateShortcuts(InstalledExe);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("Update install failed: " + ex.Message);
            return false;
        }
    }

    public static bool TryInstallAndRelaunch()
    {
        try
        {
            Directory.CreateDirectory(InstallDir);
            // The old copy may take a moment to let go of its file after an update.
            for (int i = 0; ; i++)
            {
                try { File.Copy(CurrentExe, InstalledExe, true); break; }
                catch (IOException) when (i < 20) { Thread.Sleep(500); }
            }
            CreateShortcuts(InstalledExe);
            Process.Start(new ProcessStartInfo(InstalledExe, "--show") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("Install failed, running in place: " + ex.Message);
            return false;
        }
    }

    public static void CreateShortcuts(string? exe = null)
    {
        exe ??= CurrentExe;
        MakeShortcut(DesktopLnk, exe);
        MakeShortcut(StartLnk, exe);
    }

    static void MakeShortcut(string path, string exe)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            dynamic ws = Activator.CreateInstance(t)!;
            dynamic sc = ws.CreateShortcut(path);
            sc.TargetPath = exe;
            sc.WorkingDirectory = Path.GetDirectoryName(exe);
            sc.IconLocation = exe + ",0";
            sc.Description = "Launch Dock";
            sc.Save();
        }
        catch (Exception ex) { Log.Write("Shortcut failed: " + ex.Message); }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void SetStartup(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k.SetValue("LaunchDock", $"\"{CurrentExe}\" --background");
            else k.DeleteValue("LaunchDock", false);
        }
        catch (Exception ex) { Log.Write("Startup setting failed: " + ex.Message); }
    }

    public static void RemoveIntegration()
    {
        try { File.Delete(DesktopLnk); } catch { }
        try { File.Delete(StartLnk); } catch { }
        SetStartup(false);
    }
}
