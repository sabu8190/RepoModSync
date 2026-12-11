using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

internal static class StartupWatch
{
    internal const string Argument = "--watch";
    const string WatchMutex = @"Local\RepoModSyncVanillaWatch";
    const string Description = "R.E.P.O. の起動を待ち、参加先のMod構成を確認します。";
    internal static string LinkPath {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "R.E.P.O. ロビー同期.lnk"); }
    }

    internal static Mutex Acquire()
    {
        bool first;
        var guard = new Mutex(false, WatchMutex, out first);
        if (first) return guard;
        guard.Dispose(); return null;
    }

    internal static bool Running()
    {
        Mutex guard;
        if (!Mutex.TryOpenExisting(WatchMutex, out guard)) return false;
        guard.Dispose(); return true;
    }

    // Existing releases also own this hidden WinForms window. Request the same
    // graceful close as the tray menu, including its guard during a game restart.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    static bool RequestStop()
    {
        foreach (string title in Texts.WatchTitles)
            if (RequestStop(title)) return true;
        return false;
    }

    static bool RequestStop(string title)
    {
        var window = IntPtr.Zero;
        while ((window = FindWindowEx(IntPtr.Zero, window, null, title)) != IntPtr.Zero) {
            int pid;
            GetWindowThreadProcessId(window, out pid);
            try {
                using (var process = Process.GetProcessById(pid)) {
                    if (String.Equals(process.ProcessName, Path.GetFileNameWithoutExtension(typeof(Launcher).Assembly.Location),
                        StringComparison.OrdinalIgnoreCase)) return PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
                }
            } catch (ArgumentException) { } // The watcher closed before the lookup.
        }
        return false;
    }

    internal static async Task SetRunning(bool enable)
    {
        if (Running() == enable) return;
        if (enable)
            using (Process child = Process.Start(new ProcessStartInfo(typeof(Launcher).Assembly.Location, Argument)
                { UseShellExecute = false })) { }
        bool closeSent = false;
        for (int i = 0; i < 50; i++) {
            if (Running() == enable) return;
            if (!enable && !closeSent) closeSent = RequestStop();
            await Task.Delay(100);
        }
        if (Running() != enable) throw new IOException(enable ? Texts.WatchStartFailed :
            Texts.WatchBusy);
    }

    internal static void OfferOnce(string data, string path, string exe, Func<bool, bool> ask)
    {
        string choice = Path.Combine(data, "startup-choice.txt");
        if (File.Exists(choice)) return;
        bool first;
        using (var prompt = new Mutex(false, @"Local\RepoModSyncStartupPrompt", out first)) {
            if (!first || File.Exists(choice)) return;
            Directory.CreateDirectory(data);
            bool registered = File.Exists(path);
            bool enable = ask(registered);
            if (registered != enable) Set(path, exe, enable);
            GuestRuntime.SaveText(choice, enable ? "enabled" : "disabled");
        }
    }

    internal static bool? SavedBackground(string data)
    {
        string path = Path.Combine(data, "background-choice.txt");
        bool saved;
        return File.Exists(path) && Boolean.TryParse(File.ReadAllText(path), out saved) ? saved : (bool?)null;
    }

    internal static void SaveBackground(string data, bool? value)
    {
        string path = Path.Combine(data, "background-choice.txt");
        if (value.HasValue) {
            Directory.CreateDirectory(data);
            GuestRuntime.SaveText(path, value.Value.ToString());
        } else if (File.Exists(path)) File.Delete(path);
    }

    internal static void Set(string path, string exe, bool enabled)
    {
        if (!enabled && !File.Exists(path)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        try {
            dynamic link = shell.CreateShortcut(path);
            try {
                if (File.Exists(path) && (link.Arguments != Argument || link.Description != Description))
                    throw new IOException(Texts.StartupConflict);
                if (enabled) {
                    link.TargetPath = exe;
                    link.Arguments = Argument;
                    link.WorkingDirectory = Path.GetDirectoryName(exe);
                    link.Description = Description;
                    link.Save();
                }
            } finally { Marshal.FinalReleaseComObject(link); }
        } finally { Marshal.FinalReleaseComObject(shell); }
        if (!enabled) File.Delete(path);
    }
}
