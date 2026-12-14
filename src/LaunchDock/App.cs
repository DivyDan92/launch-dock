using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LaunchDock;

public static class Program
{
    const string MutexName = "LaunchDock.SingleInstance.v1";
    public const string ShowEventName = "LaunchDock.Show.v1";

    [STAThread]
    public static int Main(string[] args)
    {
        // A downloaded update: install it over the old copy and reopen, with a progress window.
        if (args.Contains("--wait-for") && !Install.IsInstalledCopy)
            return Updater.FinishInstall(args);

        var mutex = new Mutex(true, MutexName, out bool created);
        bool installing = !args.Contains("--portable") && !Install.IsInstalledCopy;
        if (!created && installing)
        {
            // Someone ran a new LaunchDock.exe while the old one is still open: offer to swap them.
            var ask = MessageBox.Show(
                $"Launch Dock is already open.\n\nClose it and install this version ({Updater.CurrentText}) instead?",
                "Launch Dock", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes)
            {
                try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
                return 0;
            }
            mutex.Dispose();
            Updater.CloseOtherCopies();
            mutex = new Mutex(true, MutexName, out created);
        }
        if (!created)
        {
            // Already running in the background: ask it to show itself.
            Native.AllowSetForegroundWindow(-1);
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            return 0;
        }

        if (installing)
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
            if (Install.TryInstallAndRelaunch()) return 0;
            mutex = new Mutex(true, MutexName, out _);
        }

        GC.KeepAlive(mutex);
        var app = new App(args);
        return app.Run();
    }
}

public class App : Application
{
    public static MainWindow Dock { get; private set; } = null!;
    public static SettingsWindow? SettingsWin;
    public static PickerWindow? Picker;
    public static bool Scanning { get; private set; }
    readonly string[] _args;

    public App(string[] args)
    {
        _args = args;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += OnError;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Store.Load();
        if (Store.S.StartWithWindows) Install.SetStartup(true); // keep the path current

        Dock = new MainWindow();
        new WindowInteropHelper(Dock).EnsureHandle();
        Dock.InitHotkey();
        StartShowListener();

        bool firstRun = Store.IsFirstRun || Store.S.Apps.Count == 0;
        _ = RescanAsync(firstRun);

        _ = Updater.CheckOnStartupAsync();

        if (!Store.S.SetupDone) OpenPicker();
        else if (!_args.Contains("--background")) Dock.ShowLauncher();
    }

    void StartShowListener()
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        var t = new Thread(() =>
        {
            while (true)
            {
                ev.WaitOne();
                Dispatcher.BeginInvoke(() => Dock.ShowLauncher());
            }
        }) { IsBackground = true };
        t.Start();
    }

    public static async Task RescanAsync(bool firstRun = false)
    {
        if (Scanning) return;
        Scanning = true;
        Dock.Rebuild();
        SettingsWin?.Refresh();
        try
        {
            var list = await Sta.Run(Scanner.Scan);
            Store.Merge(list, firstRun);
            if (firstRun) Store.SeedFirstRun();
            Store.Save();
            Dock.Rebuild();
            Picker?.Refresh();
            var snapshot = Store.S.Apps.Values.ToList();
            await Sta.Run(() => { foreach (var a in snapshot) Icons.Extract(a); });
        }
        catch (Exception ex) { Log.Write("Scan failed: " + ex); }
        finally
        {
            Scanning = false;
            Icons.Invalidate();
            Dock.Rebuild();
            SettingsWin?.Refresh();
            Picker?.Refresh();
        }
    }

    public static void OpenPicker(Group? target = null)
    {
        Dock.HideLauncher();
        if (Picker != null) { Picker.Activate(); return; }
        Picker = new PickerWindow(target);
        Picker.Show();
        Picker.Activate();
    }

    public static void OpenSettings(string page = "Appearance")
    {
        if (SettingsWin != null)
        {
            SettingsWin.ShowPage(page);
            SettingsWin.Activate();
            return;
        }
        SettingsWin = new SettingsWindow(page);
        SettingsWin.Show();
        SettingsWin.Activate();
    }

    /// <summary>True once Launch Dock is quitting, so closing windows don't try to reopen the launcher.</summary>
    public static bool Exiting { get; private set; }

    public static void ExitApp()
    {
        Exiting = true;
        Dock.DisposeHotkey();
        Current.Shutdown();
    }

    void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Unhandled: " + e.Exception);
        e.Handled = true;
        // While quitting (for example to install an update) never block on an error box.
        if (Exiting) return;
        MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message + "\n\nDetails were saved to the log in %LocalAppData%\\LaunchDock.",
            "Launch Dock", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
