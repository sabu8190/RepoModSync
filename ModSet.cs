using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public static class ModSet
{
    public const string LobbyKey = "repo_modsync_1";
    public static string ReceiverName(int pid) { return @"Local\RepoModSync.GameReceiver." + pid; }
    public const string Vanilla = "vanilla";
    public const string Marker = "repo-modsync-pins.txt";
    public const string StandbyMarker = "guest-base.txt";
    public const string Files = "RepoModSync";
    public static readonly string[] Payload = { "LobbySync.dll", "RepoModSync.exe", "YamlDotNet.dll", "YamlDotNet-LICENSE.txt" };
    static readonly Regex Pin = new Regex(@"\A[A-Za-z0-9_]{1,64}-[A-Za-z0-9_]{1,96}@[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}\z");

    public static string Normalize(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length > 8191)
            throw new InvalidDataException(Texts.InvalidListSize);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pins = value.Split('|');
        foreach (var pin in pins)
            if (!Pin.IsMatch(pin) || !names.Add(pin.Split('@')[0]))
                throw new InvalidDataException(Texts.InvalidPins);
        if (!pins.Any(p => p.StartsWith("BepInEx-BepInExPack@", StringComparison.Ordinal)))
            throw new InvalidDataException(Texts.PackRequired);
        return String.Join("|", pins.OrderBy(p => p, StringComparer.Ordinal).ToArray());
    }

    // Only call after Steam has successfully refreshed the target lobby.
    public static string FromLobby(string value)
    {
        if (String.IsNullOrEmpty(value)) return Vanilla;
        if (value == "unavailable") throw new InvalidDataException(Texts.HostProfileUnavailable);
        return Normalize(value);
    }

    public static string Digest(string pins)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Normalize(pins)))).Replace("-", "");
    }

    public static string ReadManagedProfile(string directory)
    {
        string saved = Path.Combine(directory, Marker);
        if (File.Exists(saved)) return Normalize(File.ReadAllText(saved));
        return File.Exists(Path.Combine(directory, StandbyMarker)) ? Vanilla : null;
    }

    public static string DataRoot { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RepoModSync"); } }
    public static string Job(string id) { return Path.Combine(DataRoot, "requests", Guid.ParseExact(id, "N").ToString("N")); }
}
