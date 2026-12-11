using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

public static class Packages
{
    const long Limit = 512L * 1024 * 1024;
    static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
    static readonly Regex Device = new Regex(@"\A(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(\.|$)", RegexOptions.IgnoreCase);
    public sealed class PackageInfo { public string name; public string version_number; public string[] dependencies; }

    public static async Task Fetch(string pin, string target)
    {
        var parts = pin.Split('-', '@');
        string address = "https://thunderstore.io/package/download/" + String.Join("/", parts) + "/";
        using (var response = await Http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead)) {
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage.RequestUri.Scheme != "https") throw new IOException(Texts.InvalidDownload);
            using (var input = await response.Content.ReadAsStreamAsync())
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write)) {
                var buffer = new byte[81920];
                int n;
                while ((n = await input.ReadAsync(buffer, 0, buffer.Length)) != 0) {
                    if (output.Length + n > Limit) throw new IOException(Texts.PackageTooLarge);
                    await output.WriteAsync(buffer, 0, n);
                }
            }
        }
    }

    public static void Unpack(string archive, string pin, string stage, string[] all)
    {
        string package = pin.Split('@')[0], version = pin.Split('@')[1];
        using (var zip = ZipFile.OpenRead(archive)) {
            var manifest = zip.GetEntry("manifest.json");
            if (manifest == null || manifest.Length > 131072) throw new InvalidDataException(Texts.InvalidManifest);
            PackageInfo info;
            using (var reader = new StreamReader(manifest.Open()))
                info = new JavaScriptSerializer().Deserialize<PackageInfo>(reader.ReadToEnd());
            if (info == null || info.name != package.Split('-')[1] || info.version_number != version || info.dependencies == null)
                throw new InvalidDataException(Texts.PackageMismatch);
            var versions = all.Select(p => p.Split('@')).ToDictionary(p => p[0], p => Version.Parse(p[1]), StringComparer.OrdinalIgnoreCase);
            foreach (string dependency in info.dependencies) {
                int split = dependency.LastIndexOf('-');
                Version installed;
                if (split <= 0 || !versions.TryGetValue(dependency.Substring(0, split), out installed) ||
                    installed < Version.Parse(dependency.Substring(split + 1)))
                    throw new InvalidDataException(Texts.MissingDependency + dependency);
            }
            long total = 0;
            if (zip.Entries.Count > 12000) throw new InvalidDataException(Texts.TooManyFiles);
            foreach (var entry in zip.Entries) {
                string path = entry.FullName.Replace('\\', '/');
                var components = path.TrimEnd('/').Split('/');
                if (components.Any(s => s.Length == 0 || s.EndsWith(".") || s.EndsWith(" ") ||
                    s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Device.IsMatch(s)))
                    throw new InvalidDataException(Texts.InvalidArchivePath);
                if (path.EndsWith("/")) continue;
                string relative = Map(package, path);
                if (relative == null) continue;
                string dest = Path.GetFullPath(Path.Combine(stage, relative));
                if (!dest.StartsWith(Path.GetFullPath(stage) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Texts.UnsafeArchivePath);
                total += entry.Length;
                if (total > Limit) throw new IOException(Texts.ExtractLimit);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using (var source = entry.Open())
                using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write)) {
                    byte[] buffer = new byte[81920]; int count;
                    while ((count = source.Read(buffer, 0, buffer.Length)) > 0) {
                        if (output.Length + count > entry.Length) throw new InvalidDataException(Texts.InvalidZipSize);
                        output.Write(buffer, 0, count);
                    }
                }
            }
        }
    }

    static string Map(string package, string path)
    {
        if (package == "BepInEx-BepInExPack") {
            const string prefix = "BepInExPack/";
            return path.StartsWith(prefix + "BepInEx/", StringComparison.OrdinalIgnoreCase) ? path.Substring(prefix.Length) : null;
        }
        string lower = path.ToLowerInvariant();
        if (lower == "manifest.json" || lower == "icon.png" || lower == "readme.md" || lower == "changelog.md") return null;
        if (lower.StartsWith("bepinex/")) { path = path.Substring(8); lower = path.ToLowerInvariant(); }
        foreach (string group in new[] {"plugins/", "patchers/", "config/"}) {
            if (!lower.StartsWith(group)) continue;
            string tail = path.Substring(group.Length);
            if (group == "config/") {
                if (!tail.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Texts.UnsupportedConfig + path);
                return "BepInEx/config/" + tail;
            }
            return "BepInEx/" + group + package + "/" + tail;
        }
        if (lower.StartsWith("core/") || lower.StartsWith("monomod/") || lower.StartsWith("repopatcher/") ||
            lower.StartsWith("doorstop") || lower == "winhttp.dll" || lower.EndsWith(".exe") || lower.EndsWith(".bat") || lower.EndsWith(".ps1"))
            throw new InvalidDataException(Texts.UnsupportedLayout + path);
        return "BepInEx/plugins/" + package + "/" + path;
    }
}
