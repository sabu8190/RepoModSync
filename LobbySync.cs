using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using YamlDotNet.RepresentationModel;

[BepInPlugin("local.repo.lobbymodsync", "R.E.P.O. Lobby Mod Sync", "0.7.0")]
public sealed class LobbySync : BaseUnityPlugin
{
    static LobbySync instance;
    MethodInfo join;
    Harmony harmony;
    System.Threading.Mutex receiver;
    Font inviteFont;
    bool bypass, checking;
    string localPins, job;
    Process helper;
    Func<bool> inMenu;
    Lobby invitation;
    string inviteName, invitePins;
    string[] inviteMods;
    Vector2 scroll;
    int inviteSequence;
    static string Profile { get { return Directory.GetParent(Paths.BepInExRootPath).FullName; } }

    void Awake()
    {
        Texts.Load(ModSet.DataRoot);
        if (Texts.Language == "ko") inviteFont = CreateInviteFont("Malgun Gothic");
        if (Texts.Language == "ja") inviteFont = CreateInviteFont("Yu Gothic UI");
        instance = this;
        try { localPins = ReadProfile(); }
        catch (Exception e) { Logger.LogWarning(Texts.ShareFailed + e.Message); }
        var type = AccessTools.TypeByName("SteamLobbyManager") ?? AccessTools.TypeByName("SteamManager");
        join = type == null ? null : AccessTools.Method(type, "JoinSteamLobby", new[] { typeof(Lobby) });
        if (join == null) { Logger.LogError(Texts.UnsupportedGame); return; }
        harmony = new Harmony("local.repo.lobbymodsync");
        harmony.Patch(join, prefix: new HarmonyMethod(typeof(LobbySync), "BeforeJoin"));
        using (var game = Process.GetCurrentProcess())
            receiver = new System.Threading.Mutex(false, ModSet.ReceiverName(game.Id));
        SteamMatchmaking.OnLobbyCreated += Publish;
        var menu = AccessTools.TypeByName("SemiFunc");
        var test = menu == null ? null : AccessTools.Method(menu, "IsMainMenu", Type.EmptyTypes);
        if (test != null) {
            inMenu = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), test);
            SteamMatchmaking.OnLobbyInvite += OnInvite;
        }
    }

    Font CreateInviteFont(string family)
    {
        try { return Font.CreateDynamicFontFromOSFont(family, 14); }
        catch (Exception e) { Logger.LogWarning(e.Message); return null; }
    }

    string ReadProfile()
    {
        string managed = ModSet.ReadManagedProfile(Profile);
        if (managed != null) return managed;
        var yaml = new YamlStream();
        using (var reader = File.OpenText(Path.Combine(Profile, "mods.yml"))) yaml.Load(reader);
        var pins = new List<string>();
        foreach (YamlMappingNode mod in (YamlSequenceNode)yaml.Documents[0].RootNode) {
            YamlNode enabled;
            if (mod.Children.TryGetValue(new YamlScalarNode("enabled"), out enabled) && !Boolean.Parse(enabled.ToString())) continue;
            var version = (YamlMappingNode)mod.Children[new YamlScalarNode("versionNumber")];
            string number = String.Join(".", new[] {"major","minor","patch"}.Select(k => version.Children[new YamlScalarNode(k)].ToString()).ToArray());
            pins.Add(mod.Children[new YamlScalarNode("name")] + "@" + number);
        }
        return ModSet.Normalize(String.Join("|", pins.ToArray()));
    }

    void Publish(Result result, Lobby lobby)
    {
        if (result == Result.OK && localPins != ModSet.Vanilla && !lobby.SetData(ModSet.LobbyKey, localPins ?? "unavailable"))
            Logger.LogError(Texts.PublishFailed);
    }

    static bool BeforeJoin(object __instance, Lobby __0)
    {
        if (instance.bypass) return true;
        if (!instance.checking) {
            instance.checking = true;
            instance.DismissInvite();
            instance.StartCoroutine(instance.CheckLobby(__instance, __0, null));
        }
        return false;
    }

    void DismissInvite()
    {
        inviteSequence++;
        invitePins = null;
        inviteMods = null;
    }

    bool CanPreviewInvite()
    {
        return localPins == ModSet.Vanilla || inMenu();
    }

    void OnInvite(Friend sender, Lobby lobby)
    {
        if (checking || !sender.IsFriend || !CanPreviewInvite()) return;
        DismissInvite();
        StartCoroutine(PreviewInvite(sender.Name, lobby, inviteSequence));
    }

    IEnumerator PreviewInvite(string sender, Lobby lobby, int sequence)
    {
        bool received = false;
        yield return ReadLobby(lobby, ok => received = ok);
        if (!received || sequence != inviteSequence || checking || !CanPreviewInvite()) yield break;
        string value = lobby.GetData(ModSet.LobbyKey);
        try {
            invitePins = ModSet.FromLobby(value);
            inviteMods = invitePins == ModSet.Vanilla ? null : invitePins.Split('|');
            inviteName = sender; invitation = lobby; scroll = Vector2.zero;
        }
        catch (Exception e) { DismissInvite(); Logger.LogWarning(e.Message); }
    }

    static IEnumerator ReadLobby(Lobby lobby, Action<bool> result)
    {
        bool received = false;
        Action<Lobby> changed = delegate(Lobby updated) { if (updated.Id.Value == lobby.Id.Value) received = true; };
        SteamMatchmaking.OnLobbyDataChanged += changed;
        try {
            if (!lobby.Refresh()) { result(false); yield break; }
            float until = Time.realtimeSinceStartup + 10;
            while (!received && Time.realtimeSinceStartup < until) yield return null;
            result(received);
        }
        finally {
            SteamMatchmaking.OnLobbyDataChanged -= changed;
        }
    }

    IEnumerator CheckLobby(object manager, Lobby lobby, string accepted)
    {
        try {
            bool received = false;
            yield return ReadLobby(lobby, ok => received = ok);
            if (!received) { message = Texts.NoLobbyResponse; yield break; }
            ResolveJoin(manager, lobby, accepted);
        } finally { if (helper == null) checking = false; }
    }

    string message;
    void ResolveJoin(object manager, Lobby lobby, string accepted)
    {
        try {
            string pins = ModSet.FromLobby(lobby.GetData(ModSet.LobbyKey));
            if (pins == localPins) {
                bypass = true;
                try { join.Invoke(manager, new object[] { lobby }); } finally { bypass = false; }
                return;
            }
            string id = Guid.NewGuid().ToString("N");
            job = ModSet.Job(id);
            Directory.CreateDirectory(job);
            File.WriteAllLines(Path.Combine(job, "request.txt"), new[] { pins,
                lobby.Id.Value.ToString(), Paths.GameRootPath, Process.GetCurrentProcess().Id.ToString() });
            if (pins != ModSet.Vanilla && pins == accepted) File.WriteAllText(Path.Combine(job, "accepted.txt"), ModSet.Digest(pins));
            var exe = Path.Combine(Path.GetDirectoryName(Info.Location), "RepoModSync.exe");
            helper = Process.Start(new ProcessStartInfo(exe, "--join " + id) { UseShellExecute = false });
        }
        catch (Exception e) { message = e.GetBaseException().Message; Logger.LogError(message); }
    }

    void Update()
    {
        if (helper == null) return;
        if (helper.HasExited) { helper.Dispose(); helper = null; checking = false; return; }
        if (File.Exists(Path.Combine(job, "ready"))) {
            helper.Dispose(); helper = null;
            Application.Quit();
        }
    }

    void OnGUI()
    {
        if (message == null && (invitePins == null || checking || !CanPreviewInvite())) return;
        var old = GUI.skin.font;
        if (inviteFont != null) GUI.skin.font = inviteFont;
        try { DrawInvite(); }
        finally { if (inviteFont != null) GUI.skin.font = old; }
    }

    void DrawInvite()
    {
        if (message != null && GUI.Button(new Rect(20, 20, 560, 55), message + Texts.CloseHint)) message = null;
        if (invitePins == null || checking || !CanPreviewInvite()) return;
        float width = Mathf.Min(Screen.width - 32, 400);
        GUILayout.BeginArea(new Rect(Screen.width - width - 16, 16, width, Mathf.Min(350, Screen.height - 32)), GUI.skin.box);
        GUILayout.Label(String.Format(Texts.InviteFrom, inviteName));
        bool vanilla = invitePins == ModSet.Vanilla;
        if (vanilla) {
            GUILayout.Label(localPins == ModSet.Vanilla ? Texts.JoinStandbyNow : Texts.RestartStandby);
        } else {
            GUILayout.Label(invitePins == localPins ? Texts.SameProfile : Texts.ApplyProfile);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(Mathf.Min(200, Screen.height / 3)));
            foreach (string mod in inviteMods) GUILayout.Label(mod.Replace("@", "  "));
            GUILayout.EndScrollView();
        }
        bool accept = GUILayout.Button(vanilla ? Texts.JoinStandby : Texts.JoinProfile);
        bool dismiss = GUILayout.Button(Texts.Close);
        GUILayout.EndArea();
        if (accept) {
            string pins = invitePins;
            DismissInvite();
            var field = AccessTools.Field(join.DeclaringType, "instance");
            object manager = field == null ? null : field.GetValue(null);
            if (manager == null) { message = Texts.JoinFromSteam; return; }
            checking = true;
            StartCoroutine(CheckLobby(manager, invitation, pins));
        } else if (dismiss) DismissInvite();
    }
    void OnDestroy()
    {
        SteamMatchmaking.OnLobbyCreated -= Publish;
        SteamMatchmaking.OnLobbyInvite -= OnInvite;
        if (harmony != null) harmony.UnpatchSelf();
        if (receiver != null) receiver.Dispose();
        if (inviteFont != null) Destroy(inviteFont);
    }
}
