using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

// Run beside a copy of the release payload. The only processes started here
// are copies of this test executable. The dummy REPO.exe is an empty file.
internal static class GuestSmoke
{
    static readonly Type Runtime = typeof(Launcher).Assembly.GetType("GuestRuntime", true);
    static readonly Action<string> Status = Console.WriteLine;
    static readonly Action Idle = delegate { };
    const ulong Lobby = 109775240000000000;
    static object Call(Type t, string name, params object[] args)
    {
        return t.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    }
    static void Check(bool value, string what) { if (!value) throw new Exception(what); }
    static Task<string> Boot(string game, string data, Action guard)
    {
        return (Task<string>)Call(Runtime, "Prepare", game, data, Status, guard);
    }
    static void Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, "");
    }
    static string Game(string library)
    {
        string game = Path.Combine(library, "steamapps", "common", "REPO");
        foreach (string s in new[] { "REPO.exe", "UnityPlayer.dll", @"REPO_Data\Managed\Assembly-CSharp.dll", @"REPO_Data\Managed\Facepunch.Steamworks.Win64.dll" })
            Touch(Path.Combine(game, s));
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_3241660.acf"), "\"installdir\" \"REPO\"");
        return game;
    }
    static bool WaitFile(string path)
    {
        for (int i = 0; i < 200; i++) { if (File.Exists(path)) return true; Thread.Sleep(50); }
        return false;
    }
    static ProcessStartInfo Double(string args)
    {
        return new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args) { UseShellExecute = false, CreateNoWindow = true };
    }
    sealed class TimeoutOnReleaseUrl : HttpClientHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Requests++;
            if (Requests == 1 && request.RequestUri.Host == "github.com")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.GatewayTimeout));
            Check(Requests == 2 && request.RequestUri.Host == "api.github.com" &&
                request.Headers.Accept.Any(h => h.MediaType == "application/octet-stream"), "binary asset API fallback");
            return base.SendAsync(request, cancellation);
        }
    }

    static async Task TestAssetApi()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var handler = new TimeoutOnReleaseUrl();
        using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 2097152 }) {
            var bytes = await (Task<byte[]>)Call(Runtime, "FetchArchive", client, Status);
            string archive = Path.GetTempFileName();
            try {
                File.WriteAllBytes(archive, bytes);
                Check(handler.Requests == 2 && (bool)Call(Runtime, "Verified", archive), "API archive hash");
                Console.WriteLine("PASS simulated HTTP 504 -> live GitHub API -> pinned SHA-256 (" + bytes.Length + " bytes)");
            } finally { File.Delete(archive); }
        }
    }
    public static int Main(string[] args)
    {
        if (args[0] == "--game-double") return WaitFile(Path.Combine(args[1], "ready")) ? 0 : 1;
        if (args[0] == "--steam-double") { File.WriteAllLines(args[1], args.Skip(2)); return 0; }
        try {
            if (args[0] == "--api-504") TestAssetApi().GetAwaiter().GetResult();
            else Test(args).GetAwaiter().GetResult();
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static async Task Test(string[] args)
    {
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        string temp = Path.Combine(Path.GetTempPath(), "repo-guest-test-" + Guid.NewGuid().ToString("N"));
        string lib = Path.Combine(temp, "Steam Library"), game = Game(lib), data = Path.Combine(temp, "local");
        await TestVanillaWatch(temp);
        Check((string)Call(Runtime, "FindInLibrary", lib) == game, "Steam discovery");
        bool stopped = false;
        try { await Boot(game, data, delegate { throw new IOException("playing"); }); }
        catch (IOException e) { stopped = e.Message == "playing"; }
        Check(stopped && !Directory.Exists(data) && !File.Exists(Path.Combine(game, "winhttp.dll")), "active game guard");
        Directory.CreateDirectory(data);
        if (args.Length < 4 || args[3] != "--online") File.Copy(args[0], Path.Combine(data, "BepInEx-5.4.23.2.zip"));
        using (var zip = System.IO.Compression.ZipFile.OpenRead(args[0])) {
            Call(Runtime, "ConfigureLoader", zip, game, false);
            Check(!File.Exists(Path.Combine(game, "winhttp.dll")) && !File.Exists(Path.Combine(game, "doorstop_config.ini")),
                "observer preflight does not write to the live game");
        }
        string root = await Boot(game, data, Idle);
        string config = Path.Combine(game, "doorstop_config.ini");
        Check(File.ReadAllText(config).Contains("enabled = false") && (bool)Call(Runtime, "HasLoader", game), "clean game bootstrap");
        Check(ModSet.Payload.All(f => File.Exists(Path.Combine(root, "BepInEx", "plugins", ModSet.Files, f))), "guest payload");
        Check(!File.Exists(Path.Combine(root, "mods.yml")) && File.Exists(Path.Combine(root, "guest-base.txt")), "guest without mod manager");
        File.AppendAllText(config, "\r\n# existing config");
        Check(await Boot(game, data, Idle) == root && File.ReadAllText(config).EndsWith("# existing config"), "idempotent setup");
        string conflict = Game(Path.Combine(temp, "other-library"));
        File.WriteAllText(Path.Combine(conflict, "winhttp.dll"), "unrelated");
        bool refused = false;
        try { await Boot(conflict, data, Idle); } catch (IOException) { refused = true; }
        Check(refused && File.ReadAllText(Path.Combine(conflict, "winhttp.dll")) == "unrelated" &&
            !File.Exists(Path.Combine(conflict, "doorstop_config.ini")), "existing loader preserved");
        string pins = ModSet.Normalize("Zehs-REPOLib@2.0.1|BepInEx-BepInExPack@5.4.2100");
        int downloads = 0;
        Func<string, string, Task> fetch = (pin, target) => {
            File.Copy(pin.StartsWith("Zehs-") ? args[2] : args[1], target);
            downloads++; return Task.FromResult(0);
        };
        string synced = await (Task<string>)Call(typeof(Launcher), "Prepare", pins, data, Status, fetch);
        Check(Directory.GetFiles(synced, "REPOLib.dll", SearchOption.AllDirectories).Length == 1, "actual package installation");
        Check(await (Task<string>)Call(typeof(Launcher), "Prepare", pins, data, Status, fetch) == synced && downloads == 2, "cached package reuse");
        File.WriteAllText(Path.Combine(data, "last-profile.txt"), ModSet.Digest(pins));
        Check((string)Call(typeof(Launcher), "LastProfile", data) == synced, "next launch uses previous profile");
        string job = Path.Combine(temp, "job"), record = Path.Combine(temp, "launch-args.txt");
        Directory.CreateDirectory(job);
        string options = (string)Call(typeof(Launcher), "SteamOptions", synced, Lobby);
        using (var old = Process.Start(Double("--game-double \"" + job + "\""))) {
            await (Task)Call(typeof(Launcher), "SwitchWhenReady", job, old, Double("--steam-double \"" + record + "\" " + options));
            Check(old.HasExited && old.ExitCode == 0, "only the test process exited");
        }
        Check(WaitFile(record), "launch recorder");
        Check(File.ReadAllLines(record).SequenceEqual(new[] {"--doorstop-enabled","true","--doorstop-target-assembly",
            Path.Combine(synced, "BepInEx", "core", "BepInEx.Preloader.dll"), "+connect_lobby", Lobby.ToString()}), "same lobby handoff");
        Check(ModSet.FromLobby(null) == ModSet.Vanilla && ModSet.FromLobby("") == ModSet.Vanilla &&
            ModSet.FromLobby(pins) == pins, "classify refreshed lobby");
        foreach (string invalid in new[] { "unavailable", "vanilla", "broken-manifest" }) {
            bool rejected = false;
            try { ModSet.FromLobby(invalid); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "invalid metadata must not trigger vanilla");
        }
        string vanillaJob = Path.Combine(temp, "vanilla-job"), vanillaRecord = Path.Combine(temp, "vanilla-args.txt");
        Directory.CreateDirectory(vanillaJob);
        string standby = await (Task<string>)Call(typeof(Launcher), "PrepareJoinProfile", ModSet.Vanilla, game, data, Status, fetch);
        Check(standby == root && ModSet.ReadManagedProfile(standby) == ModSet.FromLobby(null), "standby joins unsynced lobby without another restart");
        string plugins = Path.Combine(standby, "BepInEx", "plugins");
        Check(Directory.GetFiles(plugins, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(n => n)
            .SequenceEqual(ModSet.Payload.OrderBy(n => n)), "standby contains only the sync tool and its dependencies");
        string vanillaOptions = (string)Call(typeof(Launcher), "SteamOptions", standby, Lobby);
        using (var old = Process.Start(Double("--game-double \"" + vanillaJob + "\""))) {
            await (Task)Call(typeof(Launcher), "SwitchProfile", vanillaJob, old,
                Double("--steam-double \"" + vanillaRecord + "\" " + vanillaOptions), data, ModSet.Vanilla);
            Check(old.HasExited && old.ExitCode == 0, "vanilla handoff waited for previous game");
        }
        Check(WaitFile(vanillaRecord) && File.ReadAllLines(vanillaRecord).SequenceEqual(
            new[] { "--doorstop-enabled", "true", "--doorstop-target-assembly", Path.Combine(standby, "BepInEx", "core", "BepInEx.Preloader.dll"),
                "+connect_lobby", Lobby.ToString() }), "standby launch and same lobby");
        Check(Call(typeof(Launcher), "LastProfile", data) == null && File.ReadAllText(Path.Combine(synced, ModSet.Marker)) == pins,
            "previous modded profile is inactive and cached");
        string resume = await (Task<string>)Call(typeof(Launcher), "PrepareJoinProfile", pins, game, data, Status, fetch);
        Check(resume == synced && downloads == 2 && ModSet.ReadManagedProfile(resume) == pins, "standby to cached host");
        string returnJob = Path.Combine(temp, "return-job"), returnRecord = Path.Combine(temp, "return-args.txt");
        Directory.CreateDirectory(returnJob);
        string nextOptions = (string)Call(typeof(Launcher), "SteamOptions", resume, Lobby + 1);
        using (var old = Process.Start(Double("--game-double \"" + returnJob + "\""))) {
            await (Task)Call(typeof(Launcher), "SwitchProfile", returnJob, old,
                Double("--steam-double \"" + returnRecord + "\" " + nextOptions), data, pins);
        }
        Check(WaitFile(returnRecord) && File.ReadAllLines(returnRecord).SequenceEqual(new[] {"--doorstop-enabled", "true",
            "--doorstop-target-assembly", Path.Combine(synced, "BepInEx", "core", "BepInEx.Preloader.dll"), "+connect_lobby",
            (Lobby + 1).ToString()}) && (string)Call(typeof(Launcher), "LastProfile", data) == synced, "new invitation handoff from standby");
        Console.WriteLine("PASS modded -> sync-only -> modded, both target lobbies, no extra downloads or content mods in standby");
        Console.WriteLine("PASS clean bootstrap, active-game guard, repeat launch, conflict handling, mod sync, cache, simulated restart and rejoin");
    }

    static async Task TestVanillaWatch(string temp)
    {
        var assembly = typeof(Launcher).Assembly;
        var watch = assembly.GetType("VanillaWatch", true);
        var logType = assembly.GetType("LobbyInviteLog", true);
        var startup = assembly.GetType("StartupWatch", true);
        string shortcut = Path.Combine(temp, "Startup folder", "R.E.P.O. ロビー同期.lnk");
        Call(startup, "Set", shortcut, assembly.Location, true);
        Call(startup, "Set", shortcut, assembly.Location, true);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        dynamic saved = shell.CreateShortcut(shortcut);
        Check(String.Equals((string)saved.TargetPath, assembly.Location, StringComparison.OrdinalIgnoreCase) &&
            saved.Arguments == "--watch", "sign-in shortcut opens the background entry point");
        System.Runtime.InteropServices.Marshal.FinalReleaseComObject(saved);
        System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        Call(startup, "Set", shortcut, assembly.Location, false);
        Check(!File.Exists(shortcut), "startup opt-out");
        foreach (bool registered in new[] { false, true }) {
            foreach (bool answer in new[] { false, true }) {
                string data = Path.Combine(temp, "first run " + registered + " " + answer);
                Call(startup, "Set", shortcut, assembly.Location, registered);
                int asks = 0;
                Func<bool, bool> ask = prior => {
                    Check(prior == registered, "initial registration shown");
                    asks++; return answer;
                };
                Call(startup, "OfferOnce", data, shortcut, assembly.Location, ask);
                Call(startup, "OfferOnce", data, shortcut, assembly.Location, ask);
                Check(asks == 1 && File.Exists(shortcut) == answer, "startup choice applied once");
            }
        }
        Console.WriteLine("PASS first-run startup choice: yes/no, existing/new registration, no repeat");
        foreach (bool answer in new[] { false, true }) {
            foreach (bool remember in new[] { false, true }) {
                string settings = Path.Combine(temp, "background " + answer + " " + remember);
                bool? selected = remember ? answer : (bool?)null;
                Call(startup, "SaveBackground", settings, selected);
                Check((bool?)Call(startup, "SavedBackground", settings) == selected, "remembered choice after restart");
                Call(startup, "SaveBackground", settings, !answer);
                Check((bool?)Call(startup, "SavedBackground", settings) == !answer, "remember changed checkbox state");
                Call(startup, "SaveBackground", settings, null);
                Check(Call(startup, "SavedBackground", settings) == null, "clearing remember restores the launch prompt");
            }
        }
        Console.WriteLine("PASS remembered and one-time background decisions, both yes and no, edit and reset");
        string bep = Path.Combine(temp, "Mod Profile", "BepInEx");
        string preloader = Path.Combine(bep, "core", "BepInEx.Preloader.dll");
        Check((string)Call(watch, "BepInRoot", temp, "REPO.exe --doorstop-target-assembly \"" + preloader + "\"", "") == bep &&
            (string)Call(watch, "BepInRoot", temp, "REPO.exe", "target_assembly=Mod Profile\\BepInEx\\core\\BepInEx.Preloader.dll") == bep,
            "mod manager launch and local Doorstop configuration");
        int pid = Process.GetCurrentProcess().Id;
        Check(!(bool)Call(watch, "InGameReceiver", pid, bep), "external watcher handles mods without receiver");
        using (var active = new Mutex(false, ModSet.ReceiverName(pid)))
            Check((bool)Call(watch, "InGameReceiver", pid, null), "active in-game receiver handles the invite once");
        Touch(Path.Combine(bep, "plugins", ModSet.Files, "LobbySync.dll"));
        Check((bool)Call(watch, "InGameReceiver", pid, bep), "existing installed receiver remains compatible");
        Console.WriteLine("PASS sign-in shortcut register/read/remove, mod launch profiles and receiver arbitration");
        string ini = "[General]\r\nenabled = false\r\n[Other]\r\nenabled = true\r\n";
        Check((bool)Call(watch, "VanillaLaunch", "REPO.exe", false, "") &&
            (bool)Call(watch, "VanillaLaunch", "REPO.exe", true, ini) &&
            !(bool)Call(watch, "VanillaLaunch", "REPO.exe --doorstop-enabled true", true, ini) &&
            !(bool)Call(watch, "VanillaLaunch", "REPO.exe", true, ini.Replace("false", "true")), "only observe vanilla launches");
        string log = Path.Combine(temp, "Player.log");
        const string prefix = "Steam: Game lobby join requested: ";
        File.WriteAllText(log, prefix + Lobby + "\n");
        var changes = new System.Collections.Generic.List<ulong>();
        Action<ulong> change = changes.Add;
        using (var tail = (IDisposable)Activator.CreateInstance(logType, BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object[] { log, DateTime.UtcNow.AddMinutes(-1), true }, null)) {
            var read = logType.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Instance);
            Action poll = () => read.Invoke(tail, new object[] {change});
            poll();
            File.AppendAllText(log, "Steam: Lobby entered with ID: " + Lobby + "\n" + prefix + "0\n" + prefix);
            poll(); Check(changes.Count == 0, "old, unrelated and partial log records ignored");
            File.AppendAllText(log, Lobby + "\r\nSteam: Leaving lobby...\n" + prefix + (Lobby + 1) + "\n"); poll(); poll();
            Check(changes.SequenceEqual(new ulong[] {Lobby, 0, Lobby + 1}), "accepted invites, cancellation and new target in order");
        }
        string job = Path.Combine(temp, "external-restart"), record = Path.Combine(temp, "external-launch.txt");
        Directory.CreateDirectory(job);
        var launch = Double("--steam-double \"" + record + "\" +connect_lobby " + (Lobby + 1));
        using (var old = Process.Start(Double("--game-double \"" + job + "\""))) {
            bool refused = false;
            try { await (Task)Call(watch, "Restart", old, (Func<bool>)(() => false), Idle, launch); }
            catch (IOException) { refused = true; }
            Check(refused && !old.HasExited && !File.Exists(record), "failed close leaves original game active");
            Func<bool> close = delegate { File.WriteAllText(Path.Combine(job, "ready"), "1"); return true; };
            await (Task)Call(watch, "Restart", old, close, (Action)(() => Check(old.HasExited, "loader setup after exit")), launch);
        }
        Check(WaitFile(record) && File.ReadAllLines(record).SequenceEqual(new[] { "+connect_lobby", (Lobby + 1).ToString() }),
            "external watcher hands latest lobby to Steam");
        Console.WriteLine("PASS external watcher: vanilla detection, log tail, replaced invite, orderly restart and target lobby");
    }
}
