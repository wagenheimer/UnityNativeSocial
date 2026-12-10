# Driving NativeSocial from an AI agent (no clicks)

Everything the NativeSocial windows do with a button is also a plain static call in
`Wagenheimer.NativeSocial.Editor.NativeSocialAutomation`, with no dialogs. An agent runs it inside the
**open** Unity editor with the Unity CLI (the project needs the `com.unity.pipeline` package:
`unity pipeline install`):

```bash
P="E:/Path/To/Project"            # always pin the editor
A="Wagenheimer.NativeSocial.Editor.NativeSocialAutomation"
unity status --project-path "$P"                      # the editor must be "ready"
unity command script eval "$A.Status()" --project-path "$P"
```

Don't run batchmode (`-executeMethod`) while the editor is open: the project is locked. Drive the
open editor instead.

## CRITICAL for agents working on a game (Unity 6000.7+)

Unity 6000.7 removed Game Center from the engine. If an iOS/Mac build fails with
`'GameCenter' does not exist in the namespace 'UnityEngine.SocialPlatforms'`, **do not** downgrade Unity or look for a
setting: set the game's `Packages/manifest.json` to Native Social **v1.61.0 or newer** and remove any `Social.*` /
`GameCenterPlatform` use from the game's Apple code, calling `NativeSocial` instead. Mac players must be built on a Mac
and signed after the Unity build (the GameKit library is added to `Contents/PlugIns` by a post-build step).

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
- *Steam Scripting Define*: the build pipeline adds it when it builds for Steam (Info).
- *Game Stats*, *In-Game Achievements button*: optional best practice. Ask the user.
