# Setting up a game with an AI agent

For agents working on a **game** that uses Native Social. To change the package itself, read [AGENTS.md](AGENTS.md).

## Checklist

1. Add the package and the SDK of each store: [README, Install](README.md#install). On Unity 6000.7+ use version **1.61.0 or newer**.
2. Call `NativeSocial.Initialize(...)` once in the first scene: [Quick start](README.md#quick-start).
3. Report with `ReportProgress(key, current, total, completed)`, and open the store screen with `OpenAchievementsUI`: [API](docs/API.md).
4. Steam: set `NativeSocial.SteamReady`, inside the define: [Steam](docs/STEAMWORKS_SETUP.md).
5. Mac App Store: `AutoConnect(enablePlatformSocial: true)` in that build only: [Game Center](docs/APPLE_GAME_CENTER.md).
6. Run `Audit()`, below, and fix what is real.
7. Tell the user what only they can do: consoles, certificates, publishing and tests on a device.

### Do not

- Do not use `UnityEngine.Social` or `GameCenterPlatform` for Apple. Unity 6000.7 removed it, and downgrading Unity is not the fix.
- Do not rename the id of a published achievement, or change a published bundle id or package name.
- Do not create achievements on a store, publish or submit anything unless the user asked for it.
- Do not reset signing keys, clear player data or reinstall plugins to fix a sign-in. See [below](#google-play-games-sign-in-fails).
- Do not say the store setup is correct because the audit passed. The audit cannot see the consoles.
- Do not ask for, read or print passwords or keys.

### Google Play quality targets

Check these when you add or review achievements ([source](https://developer.android.com/games/guidelines)):

- at least 10 achievements, better 40;
- at least 4 that a new player reliably earns in the first hour. Read the level data to confirm it, then mark them `FirstHour`;
- progress saved in the cloud, for example with [Cloud Save](https://github.com/wagenheimer/UnityCloudSave).

## Driving the open editor

Every button of the dashboard is also a static call in `Wagenheimer.NativeSocial.Editor.NativeSocialAutomation`, without dialogs. Run them in
the **open** editor with the Unity CLI. The project needs the `com.unity.pipeline` package (`unity pipeline install`).

```bash
P="E:/Path/To/Project"            # always name the project
A="Wagenheimer.NativeSocial.Editor.NativeSocialAutomation"
unity status --project-path "$P"  # wait for "ready"
unity command script eval "$A.Status()" --project-path "$P"
```

Do not use batch mode while the editor is open: the project is locked.

## Before you start

- **AppDeployHub session:** the calls use the editor's own session. If `Status()` says *NOT signed
  in*, call `SignInWithBrowser()`: it opens AppDeployHub (https://appdeployhub.com by default) in the
  user's browser and returns at once. Tell the user to sign in there if asked and click **Allow**,
  then poll `IsBusy` until false and read `LastReport` (*Signed in … as …*). No password ever goes
  through the editor or the agent. CI can set `APPDEPLOYHUB_API_KEY` instead. Never ask for, read or
  print a password or key.
- **Store pushes are real:** a push creates the achievements on the store. Do it only when the user asked for it.
- **Google Play: never use the API push (`Send(true, ...)`, or the MCP `push_achievements` / `pushGooglePlay`).**
  It sends texts and points but **no icons**, and Play Games Services refuses to publish while any achievement has
  no 512x512 icon (and a later ZIP import then creates duplicates). The correct way, always:
  1. `Send(false, <gameCenter>)` so AppDeployHub has the rows and the icons.
  2. In AppDeployHub, the app's Google Play Achievements page > **Exportar ZIP (Play Console)** (texts + 512x512 icons).
  3. Play Console > Play Games Services > Achievements > **Import** that ZIP.
  4. AppDeployHub > **Sincronizar IDs do Google** (MCP `sync_achievements`), then `Pull()` here.
  If achievements were already created by the API push, clear them first (AppDeployHub "Limpar Google Play") and import the ZIP.
  Game Center is different: its API push is fine.

## Calls

| Call | What it does | Returns |
|---|---|---|
| `SignInWithBrowser(serverUrl = null)` | Opens AppDeployHub in the browser; the user signs in and clicks Allow; the key comes back to the editor by itself (5-minute limit). Pass a URL only for a self-hosted server | background |
| `CancelSignIn()` | Stops waiting for the browser | text, at once |
| `SignOut()` | Drops this machine's key on the server and in the editor | text, at once |
| `Status()` | Session, selected apps, store ids in the tier map, icon folders, Play Games plugin, application id | text, at once |
| `Audit()` | The Setup Audit as Markdown | text, at once |
| `ApplyAuditFixes()` | Runs every one-click fix of a Warning/Fail finding (e.g. androidx.fragment pin) | text, at once |
| `ListApps()` | The AppDeployHub apps: id, platform, name, Play Games application id | background |
| `SelectApps("<android id>", "<ios id>")` | The apps Send / Pull use (one record per store) | text, at once |
| `Send(pushGooglePlay, pushGameCenter)` | Texts + translations, then the icons of the icon folders, then (optionally) the store push | background |
| `Pull()` | Store ids from AppDeployHub into the tier map (after the push finished) | background |
| `InstallPlayGamesPlugin()` | Adds `com.google.play.games`; the editor reloads | text, at once |
| `SetupPlayGames(webClientId = null)` | Fills the Play Games tab: application id from the Android app in AppDeployHub (or decoded from the pulled ids), applied with Google's own setup | background |

**Background calls** return at once. Poll until `IsBusy` is false, then read the report (it is also
in the Console):

```bash
unity command script eval "$A.IsBusy" --project-path "$P"
unity command script eval "$A.LastReport" --project-path "$P"
```

## The whole achievements flow

0. `Status()`; if not signed in, `SignInWithBrowser()` → ask the user to click Allow → poll.
1. `Status()` and `Audit()`; fix what is real (`ApplyAuditFixes()`, `InstallPlayGamesPlugin()`).
2. `ListApps()` → `SelectApps(android, ios)`.
3. `Send(false, true)` (Game Center push only; Google Play goes by ZIP, see above) → poll → read `LastReport`.
4. Google Play: export the ZIP in AppDeployHub, import it in Play Console, `sync_achievements`. Game Center: wait for the
   push (AppDeployHub MCP: `get_app_status` / `get_store_operation`). Then `Pull()` → poll. `Status()` should now show
   every Google Play and Game Center id.
5. `SetupPlayGames()` → poll. Missing application id = set it on the Android app in AppDeployHub
   (Play Console > Play Games Services > Configuration), then run it again.
6. `Audit()` again. Commit the tier map and the Android files it changed.

## What the audit findings mean

- *Google Play / Apple IDs missing*: expected until Send + push + Pull.
- *Google Play Games Plugin not detected*: real when the game ships on Android. Fix it with `InstallPlayGamesPlugin()`.
- *androidx.fragment version*: real (Play Console flags 1.1.0). Fix it with `ApplyAuditFixes()`.
- *Steam Scripting Define*: [Build Pipeline](https://github.com/wagenheimer/UnityBuildPipeline) adds it to Steam builds. Without that package, add it yourself.
- *Game Stats*, *In-Game Achievements button*: optional best practice. Ask the user.

## Google Play Games sign-in fails

`Canceled` rarely means that the player cancelled. Work in this order:

1. Read `NativeSocial.GetAndroidDiagnostics()` from the device log or the debug page: package, application id, **SHA-1** and installer.
2. Capture a new attempt and look for `DEVELOPER_ERROR` at the same time as Unity's `Canceled`:
   `adb logcat -d -v time -s Unity 'PlayGamesServices[SignInAuthenticator]' SignInChimeraActivity`
3. Compare that package and SHA-1 with the Android OAuth client in the **linked** Cloud project, and with the credential in Play Games Services.
   The Cloud client alone is not enough.
4. Check the tester account, the audience of the Google Auth Platform, and unpublished Play Games changes.
5. Confirm that `com.google.android.gms.games.APP_ID` is the numeric Play Games id, not an OAuth client id.
6. Test a direct install **and** a Play install. They are signed with different certificates.

The full guide, with every console screen, is [docs/ANDROID_SIGN_IN_SETUP.md](docs/ANDROID_SIGN_IN_SETUP.md).
