using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace LaunchDock;

public static class Launcher
{
    public static bool Launch(AppEntry a)
    {
        try
        {
            if (a.IsWebsite)
            {
                // Opens in the default browser. Websites never run as administrator.
                Process.Start(new ProcessStartInfo(a.Target) { UseShellExecute = true });
                if (a.IsNew) { a.IsNew = false; Store.Save(); }
                return true;
            }
            ProcessStartInfo psi;
            bool isFile = !a.Target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
            if (a.RunAsAdmin && !isFile && a.ExePath != null)
            {
                psi = new ProcessStartInfo(a.ExePath) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(a.ExePath) ?? "" };
            }
            else
            {
                psi = new ProcessStartInfo(a.Target) { UseShellExecute = true };
                if (isFile && File.Exists(a.Target))
                    psi.WorkingDirectory = Path.GetDirectoryName(a.Target) ?? "";
            }
            if (a.RunAsAdmin) psi.Verb = "runas";
            Process.Start(psi);
            if (a.IsNew) { a.IsNew = false; Store.Save(); }
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return false; // user cancelled the admin prompt
        }
        catch (Exception ex)
        {
            Log.Write($"Launch failed for {a.Name}: {ex.Message}");
            MessageBox.Show($"Couldn't open {a.Name}.\n\n{ex.Message}", "Launch Dock", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public static async void LaunchCombo(Combo c)
    {
        bool first = true;
        foreach (var id in c.AppIds.ToList())
        {
            var a = Store.App(id);
            if (a == null) continue;
            if (c.SkipIfRunning && IsRunning(a)) continue;
            if (!first && c.DelayMs > 0) await Task.Delay(c.DelayMs);
            Launch(a);
            first = false;
        }
    }

    static readonly string[] GenericExe = { "update", "launcher", "start", "run", "app" };

    public static bool IsRunning(AppEntry a)
    {
        if (a.IsWebsite) return false;
        try
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (a.ExePath != null)
            {
                var exe = Path.GetFileNameWithoutExtension(a.ExePath);
                if (!GenericExe.Contains(exe.ToLowerInvariant())) names.Add(exe);
            }
            names.Add(a.Name.Replace(" ", ""));
            return names.Any(n => Process.GetProcessesByName(n).Length > 0);
        }
        catch { return false; }
    }
}
