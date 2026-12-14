using System.Windows;
using Microsoft.Win32;

namespace LaunchDock;

/// <summary>Actions shared by the launcher's right-click menu and Settings.</summary>
public static class AppActions
{
    public static void ChangeIcon(Window? owner, AppEntry a, Action done)
    {
        var choice = MessageBox.Show("Pick a new icon file for " + a.Name + "?\n\nChoose No to go back to the app's own icon.",
            "Change icon", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Cancel) return;
        if (choice == MessageBoxResult.No) a.CustomIcon = null;
        else
        {
            var dlg = new OpenFileDialog { Title = $"Choose an icon for {a.Name}", Filter = "Images and icons|*.png;*.ico;*.jpg;*.jpeg;*.exe;*.dll|All files|*.*" };
            bool ok = owner != null ? dlg.ShowDialog(owner) == true : dlg.ShowDialog() == true;
            if (!ok) return;
            a.CustomIcon = dlg.FileName;
        }
        Store.Save();
        _ = Sta.Run(() => Icons.Extract(a, true)).ContinueWith(_ => Application.Current.Dispatcher.Invoke(() =>
        {
            Icons.Invalidate(a.Id);
            App.Dock.Rebuild();
            App.SettingsWin?.Refresh();
            done();
        }));
    }

    public static bool Rename(string itemId)
    {
        var current = Store.DisplayName(itemId);
        var n = InputDialog.Ask("Rename", "Tile name", current);
        if (string.IsNullOrWhiteSpace(n)) return false;
        if (itemId.StartsWith("combo:")) { if (Store.ComboByItem(itemId) is { } c) c.Name = n; }
        else if (Store.App(itemId) is { } a) a.Name = n;
        Store.Save();
        return true;
    }

    public static Group? NewGroup()
    {
        var n = InputDialog.Ask("New group", "Group name", "New group");
        if (string.IsNullOrWhiteSpace(n)) return null;
        string[] colors = { "#4AA3FF", "#2FD38B", "#FFB020", "#FF5BD6", "#A78BFA", "#FF5A5A", "#38BDF8", "#F97316" };
        var g = new Group { Name = n, Color = colors[Store.S.Groups.Count % colors.Length] };
        Store.S.Groups.Add(g);
        Store.Save();
        return g;
    }
}
