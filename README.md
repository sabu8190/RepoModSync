# R.E.P.O. Lobby Mod Sync

**English** · [日本語](docs/README.ja.md) · [한국어](docs/README.ko.md)

Join a friend's Steam lobby using the same supported Thunderstore mod versions as the host. Guests need the standalone `RepoModSync.exe`. Hosting a synced lobby also requires the LobbySync plugin in the host's BepInEx profile.

## Install and play

**Requirements:** Windows x64, the Steam edition of R.E.P.O., and an internet connection. The guest launcher can download the needed loader and packages.

1. Open **Releases** on the GitHub repository and download `RepoModSync.exe` from **Assets**. Save it in a permanent folder if you plan to enable Windows startup.
2. **Guest:** Open the launcher, choose **Launch R.E.P.O. as guest**, then accept your friend's Steam invite. You can also enable **Watch for invites in the background** and start vanilla R.E.P.O. through Steam.
3. **Host:** Close the game. In the launcher select **Set up the host mod profile** and choose the r2modman or Thunderstore profile folder containing both `mods.yml` and `BepInEx`. Enable BepInExPack and the desired mods in that profile. Launch with the profile, create a lobby, and invite your friends through Steam.

On a guest's first encounter with a profile, review its package list and confirm the sync. When switching profiles, the launcher prepares the mods, restarts the game, and asks Steam to reopen the same lobby. Cached profiles can be reused.

## Language and background options

Choose **Language** in the launcher. Japanese and Korean Windows installations default to their own language. Other Windows languages default to English. The launcher changes immediately. Reopen the tray monitor or restart the game to apply the change to a monitor or plugin that is already running.

**Remember this choice** keeps your manual startup choice for background monitoring. **Add to Windows startup** is a separate option for starting the monitor when you sign in. Stop background monitoring from the checkbox or the notification-area icon.

## Public beta scope

- Sync uses Steam lobby invitations and public Thunderstore package names and pinned versions. It covers standard BepInEx packages. Host-edited settings, manually installed DLLs, and random matchmaking are outside its scope.
- Background invite detection needs the default R.E.P.O. log location. A host without LobbySync does not share a mod profile.
- Cached profiles and settings live under `%LOCALAPPDATA%\RepoModSync`. The first guest setup can add Doorstop loader files to the game's folder. A new loader is disabled for plain Steam launches.
- The bootstrap, cache, invite detection, and restart handoff passed isolated tests. The project maintainer also confirmed that a guest could accept a Steam invite and enter the host's lobby in a live two-account test.

## Help and development

Use **Issues** in the repository for bug reports. Include both launcher versions, the R.E.P.O. build, the join method, and the exact error. Review log excerpts before posting them.

[Build and test](docs/BUILD.md) · [Changelog](CHANGELOG.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

RepoModSync is available under the [MIT License](LICENSE).
