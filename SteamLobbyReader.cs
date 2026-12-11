using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// The observer opens its own Steam API session only for a metadata request.
// It never joins the lobby and releases the session before the game restarts.
internal static class SteamLobbyReader
{
    const string Api = "steam_api64.dll";
    internal const string ResultPrefix = "RepoModSync result ";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_Init();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_Shutdown();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_SteamMatchmaking_v009();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_SteamUtils_v010();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern uint SteamAPI_ISteamUtils_GetAppID(IntPtr utils);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_RequestLobbyData(IntPtr mm, ulong lobby);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyData(IntPtr mm, ulong lobby, string key);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_GetHSteamPipe();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ManualDispatch_Init();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ManualDispatch_RunFrame(int pipe);
    [StructLayout(LayoutKind.Sequential)]
    struct Callback { public int User, Kind; public IntPtr Data; public int Size; }
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ManualDispatch_GetNextCallback(int pipe, out Callback message);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ManualDispatch_FreeLastCallback(int pipe);
    internal static async Task<string> Query(int pid, ulong lobby)
    {
        var info = new ProcessStartInfo(typeof(Launcher).Assembly.Location, "--read-lobby " + pid + " " + lobby) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        info.EnvironmentVariables["SteamAppId"] = "3241660";
        using (var helper = Process.Start(info)) {
            var output = helper.StandardOutput.ReadToEndAsync();
            if (!await Task.Run(() => helper.WaitForExit(20000))) {
                if (!helper.HasExited) helper.Kill();
                throw new IOException(Texts.SteamQueryTimeout);
            }
            string reply = (await output).Trim();
            if (helper.ExitCode != 0) throw new IOException(reply.Length == 0 ? Texts.SteamQueryFailed : reply);
            foreach (string line in reply.Split('\n')) {
                if (!line.StartsWith(ResultPrefix, StringComparison.Ordinal)) continue;
                string value = line.Substring(ResultPrefix.Length).TrimEnd('\r');
                return value == ModSet.Vanilla ? value : ModSet.Normalize(value);
            }
            throw new IOException(Texts.SteamQueryEmpty);
        }
    }

    internal static string Read(int pid, ulong lobby)
    {
        string game;
        using (var p = Process.GetProcessById(pid)) {
            if (!String.Equals(p.ProcessName, "REPO", StringComparison.OrdinalIgnoreCase)) throw new IOException(Texts.GameNotFound);
            game = Path.GetDirectoryName(p.MainModule.FileName);
        }
        string lib = Path.Combine(game, "REPO_Data", "Plugins", "x86_64", Api);
        if (!GuestRuntime.IsGame(game) || LoadLibraryEx(lib, IntPtr.Zero, 0x1100) == IntPtr.Zero)
            throw new IOException(Texts.SteamDllFailed);
        if (!SteamAPI_Init()) throw new IOException(Texts.SteamInitFailed);
        try {
            var utils = SteamAPI_SteamUtils_v010();
            var mm = SteamAPI_SteamMatchmaking_v009();
            if (utils == IntPtr.Zero || SteamAPI_ISteamUtils_GetAppID(utils) != 3241660 || mm == IntPtr.Zero)
                throw new IOException(Texts.WrongSteamApp);
            SteamAPI_ManualDispatch_Init();
            int pipe = SteamAPI_GetHSteamPipe();
            if (!SteamAPI_ISteamMatchmaking_RequestLobbyData(mm, lobby)) throw new IOException(Texts.LobbyRequestFailed);
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 10000) {
                SteamAPI_ManualDispatch_RunFrame(pipe);
                Callback msg;
                while (SteamAPI_ManualDispatch_GetNextCallback(pipe, out msg)) {
                    try {
                        // LobbyDataUpdate_t for the lobby itself (not a member update).
                        if (msg.Kind != 505 || msg.Size < 17 || msg.Data == IntPtr.Zero ||
                            (ulong)Marshal.ReadInt64(msg.Data) != lobby || (ulong)Marshal.ReadInt64(msg.Data, 8) != lobby) continue;
                        if (Marshal.ReadByte(msg.Data, 16) == 0) throw new IOException(Texts.LobbyReadFailed);
                        IntPtr value = SteamAPI_ISteamMatchmaking_GetLobbyData(mm, lobby, ModSet.LobbyKey);
                        if (value == IntPtr.Zero) throw new IOException(Texts.LobbyModsFailed);
                        return ModSet.FromLobby(Marshal.PtrToStringAnsi(value));
                    } finally { SteamAPI_ManualDispatch_FreeLastCallback(pipe); }
                }
                Thread.Sleep(50);
            }
            throw new IOException(Texts.HostLobbyTimeout);
        } finally { SteamAPI_Shutdown(); }
    }
}
