using System;
using System.Globalization;
using System.IO;

internal static class Texts
{
    internal static string Language { get; private set; }

    static Texts() { Language = DetectLanguage(); }

    static string DetectLanguage()
    {
        string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return language == "ja" || language == "ko" ? language : "en";
    }

    internal static void Load(string data)
    {
        string path = Path.Combine(data, "language.txt");
        try {
            if (File.Exists(path)) {
                string saved = File.ReadAllText(path).Trim();
                if (saved == "ja" || saved == "en" || saved == "ko") { Language = saved; return; }
            }
        } catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Language = DetectLanguage();
    }

    internal static void Select(string language)
    {
        if (language != "ja" && language != "en" && language != "ko") throw new ArgumentException("language");
        Language = language;
    }

    static string Pick(string japanese, string english, string korean)
    {
        switch (Language) {
            case "ja": return japanese;
            case "ko": return korean;
            default: return english;
        }
    }

    internal static string GitHubFallback { get { return Pick("通常の配布URLに接続できなかったため、GitHub API から取得中…", "The usual download failed. Trying the GitHub API…", "기본 다운로드에 실패했습니다. GitHub API로 다시 시도하는 중…"); } }
    internal static string ChooseGame { get { return Pick("Steam版 R.E.P.O. の REPO.exe を選択してください。", "Select REPO.exe from the Steam installation of R.E.P.O.", "Steam에 설치된 R.E.P.O.의 REPO.exe를 선택하세요."); } }
    internal static string PreparingGuest { get { return Pick("ゲスト用の起動環境を準備中…", "Preparing the guest setup…", "게스트 환경을 준비하는 중…"); } }
    internal static string DownloadingBepInEx { get { return Pick("初回の起動に使う BepInEx を取得中…", "Downloading BepInEx for first-time setup…", "첫 실행에 필요한 BepInEx를 다운로드하는 중…"); } }
    internal static string BepInExMismatch { get { return Pick("BepInExのダウンロード内容が一致しません。再試行してください。", "The BepInEx download did not pass verification. Try again.", "BepInEx 다운로드 파일을 검증하지 못했습니다. 다시 시도하세요."); } }
    internal static string LoaderConflict { get { return Pick("既存の起動ファイルと競合しています。現在のMod環境を確認してください。 ", "An existing startup file conflicts with this setup. Check your mod setup: ", "기존 시작 파일과 충돌합니다. 모드 환경을 확인하세요: "); } }
    internal static string ShareFailed { get { return Pick("この構成は共有できません: ", "Unable to share this profile: ", "이 프로필을 공유할 수 없습니다: "); } }
    internal static string UnsupportedGame { get { return Pick("このゲーム版のSteam参加処理に未対応です。", "Steam joining is unsupported in this game version.", "이 게임 버전에서는 Steam 참가를 지원하지 않습니다."); } }
    internal static string PublishFailed { get { return Pick("Steam ロビーにMod一覧を登録できませんでした。", "Could not publish the mod list to the Steam lobby.", "Steam 로비에 모드 목록을 게시할 수 없습니다."); } }
    internal static string NoLobbyResponse { get { return Pick("ロビーの応答がありません。もう一度参加してください。", "The lobby did not respond. Try joining again.", "로비에서 응답이 없습니다. 다시 참가해 보세요."); } }
    internal static string CloseHint { get { return Pick("　[閉じる]", " [Close]", " [닫기]"); } }
    internal static string InviteFrom { get { return Pick("{0} からの R.E.P.O. 招待", "R.E.P.O. invite from {0}", "{0}님의 R.E.P.O. 초대"); } }
    internal static string JoinStandbyNow { get { return Pick("同期Modだけでそのまま参加できます。", "You can join with the sync mod only.", "동기화 모드만 사용하여 바로 참가할 수 있습니다."); } }
    internal static string RestartStandby { get { return Pick("同期Modだけの構成で再起動して参加します。", "The game will restart with only the sync mod and join the lobby.", "동기화 모드만 활성화하여 게임을 다시 시작하고 로비에 참가합니다."); } }
    internal static string SameProfile { get { return Pick("この構成で参加できます。", "You can join with your current setup.", "현재 모드 환경으로 참가할 수 있습니다."); } }
    internal static string ApplyProfile { get { return Pick("参加すると下記の公開Modを適用し、再起動します。", "Joining applies the public mods below and restarts the game.", "참가하면 아래의 공개 모드를 적용한 후 게임을 다시 시작합니다."); } }
    internal static string JoinStandby { get { return Pick("同期Modだけで参加", "Join with sync mod only", "동기화 모드만으로 참가"); } }
    internal static string JoinProfile { get { return Pick("この構成で参加", "Join with this setup", "이 구성으로 참가"); } }
    internal static string Close { get { return Pick("閉じる", "Close", "닫기"); } }
    internal static string JoinFromSteam { get { return Pick("Steamの招待画面から参加してください。", "Join from the Steam invitation.", "Steam 초대를 통해 참가하세요."); } }
    internal static string InvalidListSize { get { return Pick("Mod一覧が空か、ロビーの共有上限を超えています。", "The mod list is empty or exceeds the lobby sharing limit.", "모드 목록이 비어 있거나 로비 공유 한도를 초과했습니다."); } }
    internal static string InvalidPins { get { return Pick("Mod名・バージョンが不正か重複しています。", "A mod name or version is invalid or duplicated.", "모드 이름이나 버전이 올바르지 않거나 중복되었습니다."); } }
    internal static string PackRequired { get { return Pick("BepInEx-BepInExPack が含まれる構成が必要です。", "The profile must include BepInEx-BepInExPack.", "프로필에 BepInEx-BepInExPack이 필요합니다."); } }
    internal static string HostProfileUnavailable { get { return Pick("ホストの有効Mod一覧を読み込めません。ホスト側のプロファイルとログを確認してください。", "The host's mod list is unavailable. Check the host profile and logs.", "호스트의 모드 목록을 읽을 수 없습니다. 호스트 프로필과 로그를 확인하세요."); } }
    internal static string InvalidDownload { get { return Pick("配布元の接続が無効です。", "The download source did not use a valid connection.", "다운로드 서버 연결이 올바르지 않습니다."); } }
    internal static string PackageTooLarge { get { return Pick("パッケージ容量が上限を超えました。", "The package exceeds the download size limit.", "패키지가 다운로드 크기 한도를 초과했습니다."); } }
    internal static string InvalidManifest { get { return Pick("manifest.json が無効です。", "manifest.json is invalid.", "manifest.json이 올바르지 않습니다."); } }
    internal static string PackageMismatch { get { return Pick("パッケージの名前・バージョンが一致しません。", "The package name or version does not match.", "패키지 이름 또는 버전이 일치하지 않습니다."); } }
    internal static string MissingDependency { get { return Pick("ホスト構成に必要な依存Modがありません: ", "A dependency is missing from the host's setup: ", "호스트 구성에 필요한 의존 모드가 없습니다: "); } }
    internal static string TooManyFiles { get { return Pick("ファイル数が上限を超えています。", "The package contains too many files.", "패키지에 파일이 너무 많습니다."); } }
    internal static string InvalidArchivePath { get { return Pick("パッケージ内に無効なパスがあります。", "The package contains an invalid path.", "패키지에 올바르지 않은 경로가 있습니다."); } }
    internal static string UnsafeArchivePath { get { return Pick("パッケージ内のパスが無効です。", "A path in the package is invalid.", "패키지 내부의 경로가 올바르지 않습니다."); } }
    internal static string ExtractLimit { get { return Pick("展開サイズが上限を超えました。", "The extracted size exceeds the limit.", "압축 해제 크기가 한도를 초과했습니다."); } }
    internal static string InvalidZipSize { get { return Pick("ZIPサイズが不正です。", "A ZIP entry size is invalid.", "ZIP 항목의 크기가 올바르지 않습니다."); } }
    internal static string UnsupportedConfig { get { return Pick("未対応の設定形式: ", "Unsupported configuration format: ", "지원하지 않는 설정 형식: "); } }
    internal static string UnsupportedLayout { get { return Pick("標準プラグイン以外の配置が必要です: ", "The mod requires a nonstandard installation path: ", "이 모드는 표준과 다른 설치 경로가 필요합니다: "); } }
    internal static string Title { get { return Pick("R.E.P.O. ロビー同期", "R.E.P.O. Lobby Mod Sync", "R.E.P.O. 로비 모드 동기화"); } }
    internal static string InvalidArgs { get { return Pick("起動引数が無効です。", "Invalid launch arguments.", "실행 인수가 올바르지 않습니다."); } }
    internal static string NoRunningGame { get { return Pick("起動中のR.E.P.O.を確認できません。", "Could not verify the running R.E.P.O. game.", "실행 중인 R.E.P.O.를 확인할 수 없습니다."); } }
    internal static string MissingPayload { get { return Pick("ランチャーに必要なファイルが含まれていません。 ", "The launcher is missing a required file: ", "런처에 필요한 파일이 없습니다: "); } }
    internal static string LaunchGuest { get { return Pick("ゲストとして R.E.P.O. を起動", "Launch R.E.P.O. as guest", "게스트로 R.E.P.O. 실행"); } }
    internal static string SetupHost { get { return Pick("ホスト用のModプロファイルを設定", "Set up the host mod profile", "호스트 모드 프로필 설정"); } }
    internal static string BackgroundEnabled { get { return Pick("バックグラウンドで待ち受ける", "Watch for invites in the background", "백그라운드에서 초대 감지"); } }
    internal static string Remember { get { return Pick("この選択を記憶する", "Remember this choice", "이 선택 기억하기"); } }
    internal static string RemoveStartup { get { return Pick("Windowsスタートアップから解除", "Remove from Windows startup", "Windows 시작 프로그램에서 제거"); } }
    internal static string AddStartup { get { return Pick("Windowsスタートアップに登録", "Add to Windows startup", "Windows 시작 프로그램에 등록"); } }
    internal static string FirstSetup { get { return Pick("初回はSteamのゲームフォルダを検出し、BepInExと同期Modを準備します。", "On first use, the launcher finds R.E.P.O. and prepares BepInEx and the sync mod.", "처음 실행할 때 R.E.P.O.를 찾아 BepInEx와 동기화 모드를 준비합니다."); } }
    internal static string BackgroundRunning { get { return Pick("通知領域でR.E.P.O.の起動を待ち受けています。", "Watching for R.E.P.O. from the notification area.", "알림 영역에서 R.E.P.O. 실행을 감지하는 중입니다."); } }
    internal static string BackgroundStopped { get { return Pick("バックグラウンド待ち受けは停止中です。", "Background monitoring is stopped.", "백그라운드 감지가 중지되었습니다."); } }
    internal static string KeepStartup { get { return Pick("スタートアップは登録済みです。Windowsへのサインイン時に、今後もR.E.P.O.の招待を待ち受けますか？\n「いいえ」を選ぶと登録を解除します。", "Keep watching for R.E.P.O. invites when you sign in to Windows?\nChoose No to remove the existing startup shortcut.", "Windows에 로그인할 때 계속 R.E.P.O. 초대를 감지할까요?\n아니요를 선택하면 기존 시작 프로그램 바로 가기가 제거됩니다."); } }
    internal static string AskStartup { get { return Pick("Windowsへのサインイン時に、このツールを自動で起動してR.E.P.O.の招待を待ち受けますか？", "Start this tool when you sign in to Windows to watch for R.E.P.O. invites?", "Windows에 로그인할 때 이 도구를 자동으로 실행하여 R.E.P.O. 초대를 감지할까요?"); } }
    internal static string ChangeLater { get { return Pick("\n\nこの設定は後から変更できます。", "\n\nYou can change this later.", "\n\n나중에 이 설정을 변경할 수 있습니다."); } }
    internal static string StartupSettings { get { return Pick("スタートアップの設定", "Windows startup", "Windows 시작 프로그램"); } }
    internal static string StartupAdded { get { return Pick("次回のサインインから自動で待ち受けます。", "Background monitoring will start the next time you sign in.", "다음 로그인부터 백그라운드 감지가 자동으로 시작됩니다."); } }
    internal static string StartupRemoved { get { return Pick("スタートアップ登録を解除しました。", "Removed from Windows startup.", "Windows 시작 프로그램에서 제거했습니다."); } }
    internal static string BackgroundTitle { get { return Pick("バックグラウンド待ち受け", "Background monitoring", "백그라운드 감지"); } }
    internal static string Yes { get { return Pick("はい", "Yes", "예"); } }
    internal static string No { get { return Pick("いいえ", "No", "아니요"); } }
    internal static string AskBackground { get { return Pick("ツールを開いたときに、バックグラウンドでR.E.P.O.の起動を待ち受けますか？", "Watch for R.E.P.O. in the background when you open this tool?", "이 도구를 열 때 백그라운드에서 R.E.P.O. 실행을 감지할까요?"); } }
    internal static string GamePicker { get { return Pick("Steam版 R.E.P.O. の REPO.exe を選択", "Select the Steam installation's REPO.exe", "Steam 설치 폴더의 REPO.exe 선택"); } }
    internal static string CloseGameFirst { get { return Pick("R.E.P.O. は起動中です。プレイを終えてから起動してください。", "R.E.P.O. is running. Close the game before continuing.", "R.E.P.O.가 실행 중입니다. 게임을 종료한 후 계속하세요."); } }
    internal static string HostPicker { get { return Pick("R.E.P.O. 用の r2modman / Thunderstore プロファイルを選択（BepInEx フォルダのひとつ上）", "Select the r2modman or Thunderstore profile folder containing BepInEx.", "BepInEx 폴더가 있는 r2modman 또는 Thunderstore 프로필 폴더를 선택하세요."); } }
    internal static string ChooseBepInProfile { get { return Pick("BepInExPack を導入済みのプロファイルを選択してください。", "Select a profile with BepInExPack installed.", "BepInExPack이 설치된 프로필을 선택하세요."); } }
    internal static string HostReady { get { return Pick("同期Modを導入しました。Steam からこの構成で R.E.P.O. を起動しますか？", "The sync mod is installed. Launch R.E.P.O. through Steam with this profile?", "동기화 모드를 설치했습니다. 이 프로필로 Steam에서 R.E.P.O.를 실행할까요?"); } }
    internal static string ReviewMods { get { return Pick("このロビーで使うModを確認してください。同期後はゲームが再起動します。", "Review the mods for this lobby. The game will restart after syncing.", "이 로비에 사용할 모드를 확인하세요. 동기화 후 게임이 다시 시작됩니다."); } }
    internal static string SwitchingStandby { get { return Pick("同期Modだけの待機モードに切り替えています。", "Switching to the sync-only profile…", "동기화 모드만 사용하는 프로필로 전환하는 중…"); } }
    internal static string SyncAndJoin { get { return Pick("同期してこのロビーに参加", "Sync and join this lobby", "동기화하고 이 로비에 참가"); } }
    internal static string MissingLoader { get { return Pick("起動環境を確認できません。次回はこのツールの「ゲストとして R.E.P.O. を起動」から開始してください。", "The game loader is missing. Next time, choose “Launch R.E.P.O. as guest” in the launcher first.", "게임 로더를 찾을 수 없습니다. 다음에는 런처에서 먼저 ‘게스트로 R.E.P.O. 실행’을 선택하세요."); } }
    internal static string WaitingForExit { get { return Pick("ゲームの終了を待っています…", "Waiting for the game to close…", "게임이 종료되기를 기다리는 중…"); } }
    internal static string GameExited { get { return Pick("接続元のゲームが終了しました。", "The previous game has already exited.", "이전 게임이 이미 종료되었습니다."); } }
    internal static string ExitUnconfirmed { get { return Pick("ゲームの終了を確認できませんでした。", "Could not confirm that the game closed.", "게임이 종료되었는지 확인할 수 없습니다."); } }
    internal static string MissingBepInEx { get { return Pick("起動用BepInExがありません。", "BepInEx is missing from the launch profile.", "실행 프로필에 BepInEx가 없습니다."); } }
    internal static string Installing { get { return Pick("導入中　", "Installing ", "설치 중: "); } }
    internal static string UnsupportedBepInEx { get { return Pick("対応するBepInExPackではありません。", "This BepInExPack is unsupported.", "지원하지 않는 BepInExPack입니다."); } }
    internal static readonly string[] WatchTitles = { "Steam版 R.E.P.O. の招待待ち受け", "R.E.P.O. Steam invite monitor", "R.E.P.O. Steam 초대 감지" };
    internal static string WatchTitle { get { return Pick(WatchTitles[0], WatchTitles[1], WatchTitles[2]); } }
    internal static string WatchStartFailed { get { return Pick("待ち受けの開始を確認できませんでした。", "Could not confirm that monitoring started.", "감지가 시작되었는지 확인할 수 없습니다."); } }
    internal static string WatchBusy { get { return Pick("待ち受けはまだ動作中です。同期処理が終わったらもう一度お試しください。", "Monitoring is still running. Try again after syncing finishes.", "감지가 아직 실행 중입니다. 동기화가 끝난 후 다시 시도하세요."); } }
    internal static string StartupConflict { get { return Pick("同名の別のスタートアップ項目があります。", "A different startup entry already uses this name.", "다른 시작 프로그램 항목에서 이미 이 이름을 사용하고 있습니다."); } }
    internal static string SteamQueryTimeout { get { return Pick("Steamのロビー照会がタイムアウトしました。", "The Steam lobby request timed out.", "Steam 로비 조회 시간이 초과되었습니다."); } }
    internal static string SteamQueryFailed { get { return Pick("Steamのロビー照会に失敗しました。", "The Steam lobby request failed.", "Steam 로비 조회에 실패했습니다."); } }
    internal static string SteamQueryEmpty { get { return Pick("Steamのロビー照会から結果が返りませんでした。", "The Steam lobby request returned no result.", "Steam 로비 조회 결과가 없습니다."); } }
    internal static string GameNotFound { get { return Pick("ゲームを確認できません。", "Could not verify the game.", "게임을 확인할 수 없습니다."); } }
    internal static string SteamDllFailed { get { return Pick("ゲーム付属のSteam APIを開けません。", "Could not open the game's Steam API library.", "게임의 Steam API 라이브러리를 열 수 없습니다."); } }
    internal static string SteamInitFailed { get { return Pick("Steamに接続できません。Steamのログイン状態を確認してください。", "Could not connect to Steam. Make sure you are signed in.", "Steam에 연결할 수 없습니다. 로그인 상태를 확인하세요."); } }
    internal static string WrongSteamApp { get { return Pick("R.E.P.O. のSteamセッションを確認できません。", "Could not verify the R.E.P.O. Steam session.", "R.E.P.O.의 Steam 세션을 확인할 수 없습니다."); } }
    internal static string LobbyRequestFailed { get { return Pick("ロビーに問い合わせできません。", "Could not request the lobby details.", "로비 정보를 요청할 수 없습니다."); } }
    internal static string LobbyReadFailed { get { return Pick("ロビー情報を取得できませんでした。", "Could not retrieve the lobby details.", "로비 정보를 가져올 수 없습니다."); } }
    internal static string LobbyModsFailed { get { return Pick("ロビーのMod情報を読み取れません。", "Could not read the lobby's mod information.", "로비의 모드 정보를 읽을 수 없습니다."); } }
    internal static string HostLobbyTimeout { get { return Pick("ホストのロビー情報がタイムアウトしました。", "The request for the host's lobby details timed out.", "호스트 로비 정보 요청 시간이 초과되었습니다."); } }
    internal static string TrayText { get { return Pick("R.E.P.O. 招待を待機中", "Watching R.E.P.O. invites", "R.E.P.O. 초대 감지 중"); } }
    internal static string RetryLobby { get { return Pick("このロビーを再確認", "Check this lobby again", "이 로비 다시 확인"); } }
    internal static string HideToTray { get { return Pick("通知領域で待機", "Hide to notification area", "알림 영역으로 숨기기"); } }
    internal static string StopWatching { get { return Pick("待ち受けを終了", "Stop monitoring", "감지 중지"); } }
    internal static string ShowStatus { get { return Pick("状態を表示", "Show status", "상태 보기"); } }
    internal static string WaitingForGame { get { return Pick("R.E.P.O. の起動を待っています。", "Waiting for R.E.P.O. to start…", "R.E.P.O.가 실행되기를 기다리는 중…"); } }
    internal static string WatchStarted { get { return Pick("待ち受けを開始しました。状態はこのアイコンから確認できます。", "Monitoring is on. Use this icon to view its status.", "감지가 시작되었습니다. 이 아이콘에서 상태를 확인할 수 있습니다."); } }
    internal static string NoCommandLine { get { return Pick("ゲームの起動情報を読み取れません。", "Could not read how the game was launched.", "게임 실행 정보를 읽을 수 없습니다."); } }
    internal static string NonstandardLog { get { return Pick("ログ出力先が標準と異なるため、外部の招待検出は利用できません。", "Invite monitoring requires the default game log location.", "초대를 감지하려면 게임 로그의 기본 저장 위치를 사용해야 합니다."); } }
    internal static string VanillaWatch { get { return Pick("バニラ環境で招待を待っています。", "Waiting for invites in vanilla mode.", "바닐라 환경에서 초대를 기다리는 중입니다."); } }
    internal static string ModWatch { get { return Pick("Mod環境で招待を待っています。", "Waiting for invites in modded mode.", "모드 환경에서 초대를 기다리는 중입니다."); } }
    internal static string NextSteamLaunch { get { return Pick("次のSteam起動を待っています。", "Waiting for the next Steam launch.", "다음 Steam 실행을 기다리는 중입니다."); } }
    internal static string GameWillHandle { get { return Pick("ゲーム内の同期Modがこの招待を処理します。", "The in-game sync mod will handle this invite.", "게임 내 동기화 모드가 이 초대를 처리합니다."); } }
    internal static string CheckingHost { get { return Pick("ホストのMod構成を確認中…", "Checking the host's mod profile…", "호스트 모드 프로필을 확인하는 중…"); } }
    internal static string StayVanilla { get { return Pick("同期設定のない部屋です。バニラでプレイを続けられます。", "This lobby has no sync profile. You can keep playing in vanilla mode.", "이 로비에 동기화 프로필이 없습니다. 바닐라 환경에서 계속 플레이할 수 있습니다."); } }
    internal static string SyncCancelled { get { return Pick("同期をキャンセルしました。次の招待を待っています。", "Sync canceled. Waiting for the next invite.", "동기화를 취소했습니다. 다음 초대를 기다리는 중입니다."); } }
    internal static string ClosingGame { get { return Pick("ゲームの通常終了を待っています…", "Waiting for the game to exit normally…", "게임이 정상 종료되기를 기다리는 중…"); } }
    internal static string RequestedRejoin { get { return Pick("同期した構成でSteamに再参加を要求しました。", "Asked Steam to rejoin with the selected profile.", "선택한 프로필로 로비에 다시 참가하도록 Steam에 요청했습니다."); } }
    internal static string InviteProfile { get { return Pick("招待先のMod構成", "Mod profile for this invite", "이 초대의 모드 프로필"); } }
    internal static string SyncRestartJoin { get { return Pick("同期して再起動・参加", "Sync, restart and join", "동기화 후 재시작 및 참가"); } }
    internal static string Cancel { get { return Pick("キャンセル", "Cancel", "취소"); } }
    internal static string GameCloseFailed { get { return Pick("ゲームを正常終了できませんでした。", "The game could not be closed normally.", "게임을 정상적으로 종료할 수 없습니다."); } }
    internal static string LanguageLabel { get { return Pick("表示言語", "Language", "표시 언어"); } }
}
