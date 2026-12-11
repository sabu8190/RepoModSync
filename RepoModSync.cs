using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

public static class Launcher
{
    static string Title { get { return Texts.Title; } }
    [STAThread]
    public static void Main(string[] args)
    {
        Texts.Load(ModSet.DataRoot);
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        if (args.Length == 3 && args[0] == "--read-lobby") {
            using (var reply = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false))) {
                try { reply.WriteLine("\n" + SteamLobbyReader.ResultPrefix + SteamLobbyReader.Read(Int32.Parse(args[1]), UInt64.Parse(args[2]))); }
                catch (Exception e) { reply.Write(e.GetBaseException().Message); Environment.ExitCode = 1; }
            }
            return;
        }
        Application.EnableVisualStyles();
        try {
            if (args.SequenceEqual(new[] { StartupWatch.Argument })) {
                using (var guard = StartupWatch.Acquire()) {
                    if (guard == null) return;
                    using (var monitor = new VanillaWatch())
                    using (var context = new ApplicationContext()) {
                        monitor.FormClosed += delegate { context.ExitThread(); };
                        monitor.BeginWatch(false);
                        Application.Run(context);
                    }
                }
                return;
            }
            if (args.Length == 0) { Setup(ModSet.DataRoot); return; }
            if (args.Length != 2 || args[0] != "--join") throw new ArgumentException(Texts.InvalidArgs);
            string job = ModSet.Job(args[1]);
            string[] lines = File.ReadAllLines(Path.Combine(job, "request.txt"));
            string pins = lines[0] == ModSet.Vanilla ? ModSet.Vanilla : ModSet.Normalize(lines[0]);
            ulong lobby = UInt64.Parse(lines[1]);
            string game = Path.GetFullPath(lines[2]);
            using (var previous = Process.GetProcessById(Int32.Parse(lines[3]))) {
                if (lobby == 0 || !String.Equals(previous.MainModule.FileName, Path.Combine(game, "REPO.exe"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Texts.NoRunningGame);
                RunJoin(job, previous, game, lobby, pins);
            }
        }
        catch (Exception e) { MessageBox.Show(e.GetBaseException().Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    internal static void CopyPlugin(string root)
    {
        string target = Path.Combine(root, "BepInEx", "plugins", ModSet.Files);
        Directory.CreateDirectory(target);
        var assembly = typeof(Launcher).Assembly;
        foreach (var file in ModSet.Payload) {
            var dst = Path.Combine(target, file);
            bool launcher = file == "RepoModSync.exe";
            if (launcher && String.Equals(assembly.Location, Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) continue;
            using (var src = launcher ? File.OpenRead(assembly.Location) : assembly.GetManifestResourceStream(file)) {
                if (src == null) throw new InvalidDataException(Texts.MissingPayload + file);
                using (var bytes = new MemoryStream()) {
                    src.CopyTo(bytes);
                    var content = bytes.ToArray();
                    if (File.Exists(dst) && File.ReadAllBytes(dst).SequenceEqual(content)) continue;
                    string temp = Path.Combine(target, Path.GetRandomFileName());
                    try {
                        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                            output.Write(content, 0, content.Length);
                        if (File.Exists(dst)) File.Replace(temp, dst, null);
                        else File.Move(temp, dst);
                    } finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            }
        }
    }

    static void Setup(string settingsDirectory)
    {
        using (var stateTimer = new Timer { Interval = 700 })
        using (var form = new Form { Text = Title, ClientSize = new Size(540, 325), Padding = new Padding(16),
            StartPosition = FormStartPosition.CenterScreen, Font = new Font("Segoe UI", 10) }) {
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, AutoScroll = true, TabIndex = 0 };
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = false, TabIndex = 1 };
            var start = new Button { Text = Texts.LaunchGuest, AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
            var host = new Button { Text = Texts.SetupHost, AutoSize = true };
            var watch = new CheckBox { Text = Texts.BackgroundEnabled, AutoSize = true, AutoCheck = false };
            var rememberWatch = new CheckBox { Text = Texts.Remember, AutoSize = true, AutoCheck = false,
                Margin = new Padding(22, 0, 3, 3) };
            var startup = new Button { AutoSize = true };
            var languages = new[] { "ja", "en", "ko" };
            var language = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            language.Items.AddRange(new[] { "日本語", "English", "한국어" });
            language.SelectedIndex = Array.IndexOf(languages, Texts.Language);
            var languageLabel = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = Texts.LanguageLabel };
            var languageRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            languageRow.Controls.Add(languageLabel);
            languageRow.Controls.Add(language);
            Action refreshStartup = () => startup.Text = File.Exists(StartupWatch.LinkPath)
                ? Texts.RemoveStartup : Texts.AddStartup;
            refreshStartup();
            var status = new Label { Text = Texts.FirstSetup,
                AutoSize = true, MaximumSize = new Size(490, 0), Margin = new Padding(3, 10, 3, 8) };
            language.SelectionChangeCommitted += delegate {
                try {
                    string selected = languages[language.SelectedIndex];
                    Directory.CreateDirectory(settingsDirectory);
                    GuestRuntime.SaveText(Path.Combine(settingsDirectory, "language.txt"), selected);
                    Texts.Select(selected);
                    form.Text = Title;
                    start.Text = Texts.LaunchGuest;
                    host.Text = Texts.SetupHost;
                    watch.Text = Texts.BackgroundEnabled;
                    rememberWatch.Text = Texts.Remember;
                    languageLabel.Text = Texts.LanguageLabel;
                    refreshStartup();
                    status.Text = watch.Checked ? Texts.BackgroundRunning : Texts.FirstSetup;
                } catch (Exception e) {
                    language.SelectedIndex = Array.IndexOf(languages, Texts.Language);
                    status.Text = e.GetBaseException().Message;
                }
            };
            bool busy = false;
            Action refreshWatch = () => watch.Checked = StartupWatch.Running();
            stateTimer.Tick += delegate { refreshWatch(); };
            Func<bool, bool, Task> applyWatch = async (enable, remember) => {
                busy = true;
                start.Enabled = host.Enabled = watch.Enabled = rememberWatch.Enabled = false;
                try {
                    await StartupWatch.SetRunning(enable);
                    StartupWatch.SaveBackground(settingsDirectory, remember ? enable : (bool?)null);
                    rememberWatch.Checked = remember;
                    status.Text = enable ? Texts.BackgroundRunning : Texts.BackgroundStopped;
                } catch (Exception e) { status.Text = e.GetBaseException().Message; }
                finally {
                    refreshWatch(); busy = false;
                    start.Enabled = host.Enabled = watch.Enabled = rememberWatch.Enabled = true;
                }
            };
            form.Shown += async delegate {
                refreshWatch(); stateTimer.Start();
                try {
                    StartupWatch.OfferOnce(settingsDirectory, StartupWatch.LinkPath, typeof(Launcher).Assembly.Location, registered => {
                        string question = registered
                            ? Texts.KeepStartup
                            : Texts.AskStartup;
                        return MessageBox.Show(form, question + Texts.ChangeLater, Texts.StartupSettings,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                            registered ? MessageBoxDefaultButton.Button1 : MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                    });
                    refreshStartup();
                } catch (Exception e) { status.Text = e.GetBaseException().Message; }
                try {
                    bool? saved = StartupWatch.SavedBackground(settingsDirectory);
                    rememberWatch.Checked = saved.HasValue;
                    var choice = saved.HasValue ? Tuple.Create(saved.Value, true) : AskBackground(form, watch.Checked);
                    if (choice != null) await applyWatch(choice.Item1, choice.Item2);
                } catch (Exception e) { status.Text = e.GetBaseException().Message; }
            };
            startup.Click += delegate {
                try {
                    bool enable = !File.Exists(StartupWatch.LinkPath);
                    StartupWatch.Set(StartupWatch.LinkPath, typeof(Launcher).Assembly.Location, enable);
                    refreshStartup();
                    status.Text = enable ? Texts.StartupAdded : Texts.StartupRemoved;
                } catch (Exception e) { status.Text = e.GetBaseException().Message; }
            };
            start.Click += async delegate {
                start.Enabled = host.Enabled = watch.Enabled = rememberWatch.Enabled = false; busy = true;
                try {
                    RequireGameClosed();
                    string game = SelectGame(form);
                    if (game == null) return;
                    string root = await GuestRuntime.Prepare(game, ModSet.DataRoot, value => status.Text = value, RequireGameClosed);
                    string last = LastProfile(ModSet.DataRoot);
                    if (last != null) { CopyPlugin(last); root = last; }
                    RequireGameClosed();
                    Process.Start(SteamLaunch(root, 0));
                    busy = false; form.Close();
                } catch (Exception e) { status.Text = e.GetBaseException().Message; }
                finally { busy = false; start.Enabled = host.Enabled = watch.Enabled = rememberWatch.Enabled = true; }
            };
            watch.Click += async delegate { await applyWatch(!watch.Checked, rememberWatch.Checked); };
            rememberWatch.Click += delegate {
                try {
                    bool remember = !rememberWatch.Checked;
                    refreshWatch();
                    StartupWatch.SaveBackground(settingsDirectory, remember ? watch.Checked : (bool?)null);
                    rememberWatch.Checked = remember;
                } catch (Exception e) { status.Text = e.GetBaseException().Message; }
            };
            host.Click += delegate {
                try { HostSetup(); } catch (Exception e) { status.Text = e.GetBaseException().Message; }
            };
            form.FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            panel.Controls.Add(start); panel.Controls.Add(host); panel.Controls.Add(watch); panel.Controls.Add(rememberWatch);
            panel.Controls.Add(languageRow); panel.Controls.Add(status);
            footer.Controls.Add(startup);
            form.Controls.Add(panel); form.Controls.Add(footer); form.AcceptButton = start;
            Application.Run(form);
        }
    }

    static Tuple<bool, bool> AskBackground(Form owner, bool running)
    {
        using (var dialog = new Form { Text = Texts.BackgroundTitle, Font = owner.Font,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, StartPosition = FormStartPosition.CenterParent }) {
            var content = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14) };
            var remember = new CheckBox { Text = Texts.Remember, AutoSize = true };
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var yes = new Button { Text = Texts.Yes, DialogResult = DialogResult.Yes };
            var no = new Button { Text = Texts.No, DialogResult = DialogResult.No };
            buttons.Controls.Add(yes); buttons.Controls.Add(no);
            content.Controls.Add(new Label { Text = Texts.AskBackground,
                AutoSize = true, MaximumSize = new Size(380, 0), Margin = new Padding(3, 3, 3, 10) });
            content.Controls.Add(remember); content.Controls.Add(buttons); dialog.Controls.Add(content);
            dialog.AcceptButton = running ? yes : no;
            var result = dialog.ShowDialog(owner);
            if (result != DialogResult.Yes && result != DialogResult.No) return null;
            return Tuple.Create(result == DialogResult.Yes, remember.Checked);
        }
    }

    static string SelectGame(Form form)
    {
        string game = GuestRuntime.FindGame();
        if (game != null) return game;
        using (var pick = new OpenFileDialog { Title = Texts.GamePicker, Filter = "R.E.P.O.|REPO.exe" }) {
            if (pick.ShowDialog(form) != DialogResult.OK) return null;
            game = Path.GetDirectoryName(pick.FileName);
            if (!GuestRuntime.IsGame(game)) throw new IOException(Texts.ChooseGame);
            return game;
        }
    }

    internal static void RequireGameClosed()
    {
        var running = Process.GetProcessesByName("REPO");
        foreach (var p in running) p.Dispose();
        if (running.Length != 0) throw new IOException(Texts.CloseGameFirst);
    }

    internal static string LastProfile(string data)
    {
        string path = Path.Combine(data, "last-profile.txt");
        if (!File.Exists(path)) return null;
        var key = File.ReadAllText(path);
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"\A[A-F0-9]{64}\z")) return null;
        var root = Path.Combine(data, "profiles", key);
        var marker = Path.Combine(root, ModSet.Marker);
        if (!File.Exists(marker) || !File.Exists(Path.Combine(root, "BepInEx", "core", "BepInEx.Preloader.dll"))) return null;
        try { return ModSet.Digest(File.ReadAllText(marker)) == key ? root : null; }
        catch (InvalidDataException) { return null; }
    }

    static void HostSetup()
    {
        RequireGameClosed();
        using (var folder = new FolderBrowserDialog {
            Description = Texts.HostPicker,
            ShowNewFolderButton = false
        }) {
            if (folder.ShowDialog() != DialogResult.OK) return;
            var root = folder.SelectedPath;
            if (!File.Exists(Path.Combine(root, "BepInEx", "core", "BepInEx.Preloader.dll")) ||
                !File.Exists(Path.Combine(root, "mods.yml")))
                throw new IOException(Texts.ChooseBepInProfile);
            CopyPlugin(root);
            if (MessageBox.Show(Texts.HostReady,
                Title, MessageBoxButtons.YesNo) == DialogResult.Yes)
                Process.Start(SteamLaunch(root, 0));
        }
    }

    static void RunJoin(string job, Process previous, string game, ulong lobby, string pins)
    {
        using (var window = new Form { Text = Title, ClientSize = new Size(540, 410),
            StartPosition = FormStartPosition.CenterScreen, Font = new Font("Yu Gothic UI", 10) }) {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var status = new Label { AutoSize = true, Dock = DockStyle.Fill, Text = Texts.ReviewMods };
            var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
            bool standby = pins == ModSet.Vanilla;
            if (standby) {
                status.Text = Texts.SwitchingStandby;
                list.Items.Add(Texts.Title);
            } else {
                list.Items.AddRange(pins.Split('|').Select(p => p.Replace("@", "   ")).ToArray());
            }
            var go = new Button { Text = Texts.SyncAndJoin, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
            layout.Controls.Add(status, 0, 0); layout.Controls.Add(list, 0, 1); layout.Controls.Add(go, 0, 2);
            window.Controls.Add(layout);
            bool busy = false;
            window.FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
            go.Click += async delegate {
                busy = true; go.Enabled = false;
                try {
                    if (!GuestRuntime.HasLoader(game))
                        throw new IOException(Texts.MissingLoader);
                    string root = await PrepareJoinProfile(pins, game, ModSet.DataRoot, value => status.Text = value, Packages.Fetch);
                    var command = SteamLaunch(root, lobby);
                    status.Text = Texts.WaitingForExit;
                    await SwitchProfile(job, previous, command, ModSet.DataRoot, pins);
                    busy = false; window.Close();
                }
                catch (Exception e) {
                    status.Text = e.GetBaseException().Message;
                    busy = false; go.Enabled = !previous.HasExited;
                }
            };
            window.Shown += delegate {
                if (standby) { go.PerformClick(); return; }
                string cached = Path.Combine(ModSet.DataRoot, "profiles", ModSet.Digest(pins), ModSet.Marker);
                var accepted = Path.Combine(job, "accepted.txt");
                if ((File.Exists(accepted) && File.ReadAllText(accepted) == ModSet.Digest(pins)) ||
                    (File.Exists(cached) && File.ReadAllText(cached) == pins)) go.PerformClick();
            };
            Application.Run(window);
        }
    }

    internal static async Task SwitchWhenReady(string job, Process previous, ProcessStartInfo command)
    {
        if (previous.HasExited) throw new IOException(Texts.GameExited);
        File.WriteAllText(Path.Combine(job, "ready"), "1");
        if (!await Task.Run(() => previous.WaitForExit(60000)).ConfigureAwait(false)) throw new IOException(Texts.ExitUnconfirmed);
        await Task.Delay(1500).ConfigureAwait(false);
        using (Process started = Process.Start(command)) { }
    }

    internal static Task<string> PrepareJoinProfile(string pins, string game, string data, Action<string> update, Func<string, string, Task> fetch)
    {
        return pins == ModSet.Vanilla ? GuestRuntime.PrepareStandbyProfile(game, data, update, RequireGameClosed)
            : Prepare(pins, data, update, fetch);
    }

    internal static async Task SwitchProfile(string job, Process previous, ProcessStartInfo command, string data, string pins)
    {
        await SwitchWhenReady(job, previous, command).ConfigureAwait(false);
        GuestRuntime.SaveText(Path.Combine(data, "last-profile.txt"), pins == ModSet.Vanilla ? pins : ModSet.Digest(pins));
    }

    internal static string SteamOptions(string profile, ulong lobby)
    {
        string opts = "--doorstop-enabled false";
        if (profile != null) {
            var preloader = Path.Combine(profile, "BepInEx", "core", "BepInEx.Preloader.dll");
            if (!File.Exists(preloader)) throw new IOException(Texts.MissingBepInEx);
            opts = "--doorstop-enabled true --doorstop-target-assembly \"" + preloader + "\"";
        }
        if (lobby != 0) opts += " +connect_lobby " + lobby;
        return opts;
    }

    public static ProcessStartInfo SteamLaunch(string profile, ulong lobby)
    {
        string opts = SteamOptions(profile, lobby);
        foreach (var process in Process.GetProcessesByName("steam")) {
            using (process) {
                try {
                    string exe = process.MainModule.FileName;
                    if (String.Equals(Path.GetFileName(exe), "steam.exe", StringComparison.OrdinalIgnoreCase))
                        return new ProcessStartInfo(exe, "-applaunch 3241660 " + opts) { UseShellExecute = false };
                } catch (System.ComponentModel.Win32Exception) { }
            }
        }
        return new ProcessStartInfo("steam://run/3241660//" + Uri.EscapeDataString(opts) + "/") { UseShellExecute = true };
    }

    internal static async Task<string> Prepare(string pins, string data, Action<string> update, Func<string, string, Task> fetch)
    {
        string parent = Path.Combine(data, "profiles");
        Directory.CreateDirectory(parent);
        string root = Path.Combine(parent, ModSet.Digest(pins));
        using (var guard = new FileStream(root + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) {
            if (File.Exists(Path.Combine(root, ModSet.Marker)) && File.ReadAllText(Path.Combine(root, ModSet.Marker)) == pins) {
                CopyPlugin(root);
                return root;
            }
            string stage = root + "." + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(stage);
            try {
                var all = pins.Split('|');
                foreach (var pin in all) {
                    update(Texts.Installing + pin);
                    string archive = Path.Combine(stage, "package.zip");
                    await fetch(pin, archive);
                    await Task.Run(() => Packages.Unpack(archive, pin, stage, all));
                    File.Delete(archive);
                }
                if (!File.Exists(Path.Combine(stage, "BepInEx", "core", "BepInEx.Preloader.dll")))
                    throw new IOException(Texts.UnsupportedBepInEx);
                CopyPlugin(stage);
                File.WriteAllText(Path.Combine(stage, ModSet.Marker), pins);
                Directory.Move(stage, root);
                return root;
            }
            finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
        }
    }
}
