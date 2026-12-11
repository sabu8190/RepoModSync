using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

// The guest bootstrap uses one fixed upstream release. Lobby data only selects
// packages inside a separate profile and cannot choose the bootstrap or game path.
internal static class GuestRuntime
{
    internal const string Release = "5.4.23.2";
    const string ArchiveHash = "F752CE4E838F4C305B9DA1404B6745F2CFF23B8BFD494F79F0C84D0A01F59B46";
    const string Download = "https://github.com/BepInEx/BepInEx/releases/download/v" + Release + "/BepInEx_win_x64_" + Release + ".zip";
    // GitHub asset ID for BepInEx_win_x64_5.4.23.2.zip, pinned with ArchiveHash.
    const string AssetDownload = "https://api.github.com/repos/BepInEx/BepInEx/releases/assets/173198085";
    static readonly HttpClient Downloads = new HttpClient { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
    static readonly string[] Core = { "BepInEx.dll", "BepInEx.Preloader.dll", "0Harmony.dll" };

    internal static bool IsGame(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) return false;
        return File.Exists(Path.Combine(path, "REPO.exe")) && File.Exists(Path.Combine(path, "UnityPlayer.dll"))
            && File.Exists(Path.Combine(path, "REPO_Data", "Managed", "Assembly-CSharp.dll"))
            && File.Exists(Path.Combine(path, "REPO_Data", "Managed", "Facepunch.Steamworks.Win64.dll"));
    }

    internal static string FindGame()
    {
        string saved = Path.Combine(ModSet.DataRoot, "game.txt");
        if (File.Exists(saved)) {
            string game = File.ReadAllText(saved).Trim();
            if (IsGame(game)) return game;
        }
        var steamRoots = new[] {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
        };
        foreach (string steam in steamRoots.Where(s => !String.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase)) {
            string game = FindInLibrary(steam);
            if (game != null) return game;
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "(?im)^\\s*\"(?:path|[0-9]+)\"\\s+\"([^\"\\r\\n]+)\"")) {
                string library = m.Groups[1].Value.Replace(@"\\", @"\");
                if (!Path.IsPathRooted(library)) continue;
                game = FindInLibrary(library);
                if (game != null) return game;
            }
        }
        return null;
    }

    internal static string FindInLibrary(string library)
    {
        string apps = Path.Combine(library, "steamapps");
        string manifest = Path.Combine(apps, "appmanifest_3241660.acf");
        if (!File.Exists(manifest)) return null;
        var match = Regex.Match(File.ReadAllText(manifest), "(?im)^\\s*\"installdir\"\\s+\"([^\"\\r\\n]+)\"");
        if (!match.Success) return null;
        string name = match.Groups[1].Value;
        if (name == "." || name == ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        string game = Path.Combine(apps, "common", name);
        return IsGame(game) ? game : null;
    }

    static bool Verified(string archive)
    {
        if (!File.Exists(archive)) return false;
        using (var stream = File.OpenRead(archive))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == ArchiveHash;
    }

    internal static bool HasLoader(string game)
    {
        var marker = Path.Combine(game, ".doorstop_version");
        return File.Exists(Path.Combine(game, "winhttp.dll")) && File.Exists(marker)
            && File.ReadAllText(marker).Trim().StartsWith("4.", StringComparison.Ordinal);
    }

    internal static async Task<byte[]> FetchArchive(HttpClient client, Action<string> status)
    {
        try {
            return await client.GetByteArrayAsync(Download);
        } catch (HttpRequestException) {
            // A failed release download can still be available through the asset API.
        } catch (TaskCanceledException) {
            // The per-request timeout also applies to the fallback.
        }
        status(Texts.GitHubFallback);
        using (var request = new HttpRequestMessage(HttpMethod.Get, AssetDownload)) {
            request.Headers.UserAgent.ParseAdd("RepoModSync/0.3");
            request.Headers.Accept.ParseAdd("application/octet-stream");
            using (var response = await client.SendAsync(request)) {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsByteArrayAsync();
            }
        }
    }

    internal static async Task<string> Prepare(string game, string data, Action<string> status, Action requireClosed)
    {
        requireClosed();
        return await PrepareStandbyProfile(game, data, status, requireClosed);
    }

    internal static async Task<string> PrepareStandbyProfile(string game, string data, Action<string> status, Action requireClosed)
    {
        if (!IsGame(game)) throw new IOException(Texts.ChooseGame);
        Directory.CreateDirectory(data);
        using (var guard = new FileStream(Path.Combine(data, "guest-setup.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None)) {
            string root = Path.Combine(data, "guest-" + Release);
            bool hasCore = File.Exists(Path.Combine(root, ModSet.StandbyMarker)) &&
                Core.All(n => File.Exists(Path.Combine(root, "BepInEx", "core", n)));
            if (!hasCore || !HasLoader(game)) {
                string archive = await BootstrapArchive(data, status);
                status(Texts.PreparingGuest);
                using (var zip = ZipFile.OpenRead(archive)) {
                    if (!hasCore) {
                        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("BepInEx/core/", StringComparison.Ordinal) && e.Name.Length > 0)) {
                            var dest = Path.Combine(root, "BepInEx", "core", entry.Name);
                            using (var src = entry.Open()) Publish(src, dest);
                        }
                    }
                    if (!HasLoader(game)) {
                        requireClosed();
                        ConfigureLoader(zip, game, true);
                    }
                }
            }
            Launcher.CopyPlugin(root);
            File.WriteAllText(Path.Combine(root, ModSet.StandbyMarker), Release);
            SaveText(Path.Combine(data, "game.txt"), game);
            return root;
        }
    }

    // Only insert missing files. Check the whole set before publishing anything.
    // Enabling the stock loader is the last step, after its configuration is ready.
    internal static async Task<string> BootstrapArchive(string data, Action<string> status)
    {
        string archive = Path.Combine(data, "BepInEx-" + Release + ".zip");
        if (Verified(archive)) return archive;
        status(Texts.DownloadingBepInEx);
        Directory.CreateDirectory(data);
        string download = archive + "." + Guid.NewGuid().ToString("N");
        try {
            File.WriteAllBytes(download, await FetchArchive(Downloads, status));
            if (!Verified(download)) throw new InvalidDataException(Texts.BepInExMismatch);
            if (File.Exists(archive)) File.Replace(download, archive, null);
            else File.Move(download, archive);
            return archive;
        } finally { if (File.Exists(download)) File.Delete(download); }
    }

    internal static void ConfigureLoader(ZipArchive zip, string game, bool install)
    {
        var files = new[] { "doorstop_config.ini", ".doorstop_version", "winhttp.dll" };
        var contents = new List<byte[]>();
        foreach (string name in files) {
            using (var stream = zip.GetEntry(name).Open())
            using (var bytes = new MemoryStream()) { stream.CopyTo(bytes); contents.Add(bytes.ToArray()); }
        }
        // Steam's normal launch stays vanilla. The tool enables BepInEx per launch.
        string config = Encoding.UTF8.GetString(contents[0]);
        contents[0] = Encoding.UTF8.GetBytes(Regex.Replace(config, @"(?m)^enabled = true", "enabled = false"));
        for (int i = 0; i < files.Length; i++) {
            string dest = Path.Combine(game, files[i]);
            if (File.Exists(dest) && !File.ReadAllBytes(dest).SequenceEqual(contents[i]))
                throw new IOException(Texts.LoaderConflict + files[i]);
        }
        if (!install) return;
        for (int i = 0; i < files.Length; i++)
            using (var input = new MemoryStream(contents[i])) Publish(input, Path.Combine(game, files[i]));
    }

    static void Publish(Stream src, string dest)
    {
        if (File.Exists(dest)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        string temp = dest + "." + Guid.NewGuid().ToString("N");
        try {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) src.CopyTo(output);
            File.Move(temp, dest);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static void SaveText(string path, string value)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N");
        try {
            File.WriteAllText(temp, value);
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
