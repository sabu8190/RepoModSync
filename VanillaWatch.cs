using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class VanillaWatch : Form
{
    string game, bepinRoot;
    readonly string log = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "..", "LocalLow", "semiwork", "REPO", "Player.log"));
    readonly DateTime since = DateTime.UtcNow;
    readonly Timer timer = new Timer { Interval = 2500 };
    readonly NotifyIcon tray = new NotifyIcon { Icon = SystemIcons.Application, Text = Texts.TrayText };
    readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(470, 0) };
    readonly Button retry = new Button { Text = Texts.RetryLobby, AutoSize = true, Enabled = false };
    LobbyInviteLog tail;
    Process observed;
    bool vanilla, inFlight, switching;
    ulong lobby;
    long generation, handled;

    internal VanillaWatch()
    {
        Text = Texts.WatchTitle;
        ClientSize = new Size(510, 170);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 10);
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12) };
        var hide = new Button { Text = Texts.HideToTray, AutoSize = true };
        hide.Click += delegate { Hide(); };
        var exit = new Button { Text = Texts.StopWatching, AutoSize = true };
        exit.Click += delegate { Close(); };
        retry.Click += delegate { generation++; retry.Enabled = false; };
        panel.Controls.Add(status); panel.Controls.Add(retry); panel.Controls.Add(hide); panel.Controls.Add(exit);
        Controls.Add(panel);
        tray.DoubleClick += delegate { Reveal(); };
        var menu = new ContextMenuStrip();
        menu.Items.Add(Texts.ShowStatus, null, delegate { Reveal(); });
        menu.Items.Add(Texts.StopWatching, null, delegate { Close(); });
        tray.ContextMenuStrip = menu;
        timer.Tick += delegate { Tick(); };
        FormClosing += delegate(object s, FormClosingEventArgs e) {
            if (switching) { e.Cancel = true; return; }
            timer.Stop(); generation++;
        };
        FormClosed += delegate {
            ReleaseGame(); timer.Dispose(); tray.Visible = false; tray.Dispose(); menu.Dispose();
        };
    }

    internal void BeginWatch(bool notify)
    {
        // A hidden form needs a native handle for Close() and its FormClosed event.
        var handle = Handle;
        status.Text = Texts.WaitingForGame;
        tray.Visible = true; Tick(); timer.Start();
        if (notify) tray.ShowBalloonTip(3000, Text, Texts.WatchStarted, ToolTipIcon.Info);
    }

    void Reveal() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    void ReleaseGame()
    {
        if (tail != null) tail.Dispose();
        if (observed != null) observed.Dispose();
        tail = null; observed = null; bepinRoot = null; lobby = 0; generation++; retry.Enabled = false;
        timer.Interval = 2500;
    }

    internal static bool VanillaLaunch(string command, bool loaderPresent, string config)
    {
        if (String.IsNullOrWhiteSpace(command) || Regex.IsMatch(command, @"(?i)(?:^|\s)""?-(?:logfile|nolog)\b")) return false;
        if (Regex.IsMatch(command, @"(?i)doorstop[-_]")) {
            return Regex.IsMatch(command, @"(?i)\s--doorstop-enabled\s+false(?:\s|$)") &&
                !Regex.IsMatch(command, @"(?i)doorstop[-_](?:target|enable(?:d)?\s+(?!false\b))");
        }
        if (!loaderPresent) return true;
        var general = Regex.Match(config, @"(?ims)^\s*\[General\]\s*$([^\[]*)");
        return general.Success && Regex.IsMatch(general.Groups[1].Value, @"(?im)^\s*enabled\s*=\s*false\s*$");
    }

    void Attach(Process p)
    {
        observed = p;
        vanilla = false;
        game = Path.GetDirectoryName(p.MainModule.FileName);
        if (!GuestRuntime.IsGame(game)) return;
        string command;
        using (var info = new ManagementObject("Win32_Process.Handle='" + p.Id + "'")) command = info["CommandLine"] as string;
        string ini = Path.Combine(game, "doorstop_config.ini");
        string config = File.Exists(ini) ? File.ReadAllText(ini) : "";
        if (String.IsNullOrWhiteSpace(command)) throw new IOException(Texts.NoCommandLine);
        if (Regex.IsMatch(command, @"(?i)(?:^|\s)""?-(?:logfile|nolog)\b")) {
            status.Text = Texts.NonstandardLog; return;
        }
        vanilla = VanillaLaunch(command, File.Exists(Path.Combine(game, "winhttp.dll")), config);
        if (!vanilla) bepinRoot = BepInRoot(game, command, config);
        DateTime started = p.StartTime.ToUniversalTime();
        tail = new LobbyInviteLog(log, started, started < since);
        timer.Interval = 600;
        status.Text = vanilla ? Texts.VanillaWatch : Texts.ModWatch;
    }

    internal static string BepInRoot(string game, string command, string config)
    {
        var arg = Regex.Match(command, @"(?i)(?:^|\s)""?--doorstop[-_]target(?:[-_]assembly)?""?[=\s]+(?:""([^""]+)""|(\S+))");
        string path = arg.Success ? arg.Groups[arg.Groups[1].Success ? 1 : 2].Value :
            Regex.Match(config, @"(?im)^\s*target_assembly\s*=\s*([^\r\n]+)").Groups[1].Value.Trim().Trim('"');
        if (String.IsNullOrEmpty(path)) return Path.Combine(game, "BepInEx");
        if (!String.Equals(Path.GetFileName(path), "BepInEx.Preloader.dll", StringComparison.OrdinalIgnoreCase)) return null;
        return Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(Path.Combine(game, path))));
    }

    internal static bool InGameReceiver(int pid, string root)
    {
        System.Threading.Mutex active;
        if (System.Threading.Mutex.TryOpenExisting(ModSet.ReceiverName(pid), out active)) { active.Dispose(); return true; }
        // Earlier releases installed their receiver here, before the handshake existed.
        return root != null && File.Exists(Path.Combine(root, "plugins", ModSet.Files, "LobbySync.dll"));
    }

    void ReadLog()
    {
        tail.Read(next => { lobby = next; generation++; retry.Enabled = false; });
    }

    async void Tick()
    {
        if (switching) return;
        try {
            if (observed != null && observed.HasExited) { ReleaseGame(); status.Text = Texts.NextSteamLaunch; }
            if (observed == null) {
                var games = Process.GetProcessesByName("REPO");
                if (games.Length == 1) {
                    try { Attach(games[0]); } catch { ReleaseGame(); throw; }
                }
                else foreach (var p in games) p.Dispose();
            }
            if (observed == null || tail == null) return;
            ReadLog();
            if (inFlight || lobby == 0 || handled == generation) return;
            if (InGameReceiver(observed.Id, bepinRoot)) {
                handled = generation; status.Text = Texts.GameWillHandle; return;
            }
            handled = generation; inFlight = true;
            try { await Inspect(handled, lobby); } finally { inFlight = false; }
        } catch (Exception e) {
            if (IsDisposed) return;
            status.Text = e.GetBaseException().Message;
            retry.Enabled = lobby != 0;
            if (retry.Enabled) Reveal();
        }
    }

    bool Current(long ticket)
    {
        if (IsDisposed || observed == null || observed.HasExited || ticket != generation) return false;
        ReadLog();
        return ticket == generation && !InGameReceiver(observed.Id, bepinRoot);
    }

    async Task Inspect(long ticket, ulong target)
    {
        status.Text = Texts.CheckingHost;
        string pins = await SteamLobbyReader.Query(observed.Id, target);
        if (!Current(ticket)) return;
        bool toVanilla = pins == ModSet.Vanilla;
        if (toVanilla && vanilla) { status.Text = Texts.StayVanilla; return; }
        string data = ModSet.DataRoot;
        string marker = toVanilla ? null : Path.Combine(data, "profiles", ModSet.Digest(pins), ModSet.Marker);
        if (!toVanilla && (!File.Exists(marker) || File.ReadAllText(marker) != pins)) {
            Reveal();
            if (!ConfirmMods(pins)) {
                status.Text = Texts.SyncCancelled; return;
            }
        }
        if (!Current(ticket)) return;
        string profile = toVanilla ? null : await Launcher.Prepare(pins, data, s => { if (!IsDisposed) status.Text = s; }, Packages.Fetch);
        if (!Current(ticket)) return;
        string archive = null;
        if (!toVanilla && !GuestRuntime.HasLoader(game)) {
            archive = await GuestRuntime.BootstrapArchive(data, s => { if (!IsDisposed) status.Text = s; });
        }
        using (var zip = archive == null ? null : ZipFile.OpenRead(archive)) {
            if (zip != null) GuestRuntime.ConfigureLoader(zip, game, false);
            var command = Launcher.SteamLaunch(profile, target);
            if (!Current(ticket)) return;
            switching = true;
            try {
                status.Text = Texts.ClosingGame;
                await Restart(observed, observed.CloseMainWindow, delegate {
                    Launcher.RequireGameClosed();
                    if (zip != null) GuestRuntime.ConfigureLoader(zip, game, true);
                }, command);
                Directory.CreateDirectory(data);
                GuestRuntime.SaveText(Path.Combine(data, "last-profile.txt"), toVanilla ? ModSet.Vanilla : ModSet.Digest(pins));
                Hide(); status.Text = Texts.RequestedRejoin;
            } finally { switching = false; }
        }
    }

    bool ConfirmMods(string pins)
    {
        using (var dialog = new Form { Text = Texts.InviteProfile, ClientSize = new Size(500, 340),
            StartPosition = FormStartPosition.CenterParent, Font = Font }) {
            var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
            list.Items.AddRange(pins.Split('|'));
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42 };
            buttons.Controls.Add(new Button { Text = Texts.SyncRestartJoin, AutoSize = true, DialogResult = DialogResult.Yes });
            var cancel = new Button { Text = Texts.Cancel, AutoSize = true, DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(cancel); dialog.CancelButton = cancel;
            dialog.Controls.Add(list); dialog.Controls.Add(buttons);
            return dialog.ShowDialog(this) == DialogResult.Yes;
        }
    }

    internal static async Task Restart(Process previous, Func<bool> requestClose, Action beforeStart, ProcessStartInfo command)
    {
        if (previous.HasExited || !requestClose() || !await Task.Run(() => previous.WaitForExit(60000)))
            throw new IOException(Texts.GameCloseFailed);
        await Task.Delay(1500);
        beforeStart();
        using (Process started = Process.Start(command)) { }
    }
}

internal sealed class LobbyInviteLog : IDisposable
{
    readonly string path;
    readonly DateTime started;
    readonly bool skipExisting;
    readonly byte[] buffer = new byte[65536];
    FileStream file;
    string fragment = "";

    internal LobbyInviteLog(string path, DateTime started, bool skipExisting)
    {
        this.path = path; this.started = started; this.skipExisting = skipExisting;
    }

    internal static ulong JoinRequest(string line)
    {
        const string prefix = "Steam: Game lobby join requested: ";
        ulong id;
        if (!line.StartsWith(prefix, StringComparison.Ordinal) ||
            !UInt64.TryParse(line.Substring(prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out id)) return 0;
        return (id >> 56) == 1 && ((id >> 52) & 15) == 8 && ((id >> 32) & 0x40000) != 0 ? id : 0;
    }

    internal void Read(Action<ulong> changed)
    {
        if (file == null) {
            if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < started) return;
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (skipExisting) file.Position = file.Length;
        }
        if (file.Length < file.Position) { file.Position = 0; fragment = ""; changed(0); }
        int n;
        while ((n = file.Read(buffer, 0, buffer.Length)) > 0) {
            string[] lines = (fragment + Encoding.ASCII.GetString(buffer, 0, n)).Split('\n');
            for (int i = 0; i < lines.Length - 1; i++) {
                string line = lines[i].TrimEnd('\r');
                ulong next = JoinRequest(line);
                if (next != 0 || line.StartsWith("Steam: Leaving lobby...", StringComparison.Ordinal) ||
                    line.StartsWith("Steam: Lobby created with ID: ", StringComparison.Ordinal)) changed(next);
            }
            fragment = lines[lines.Length - 1];
            if (fragment.Length > 1024) fragment = "!";
        }
    }
    public void Dispose() { if (file != null) file.Dispose(); }
}
