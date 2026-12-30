<div align="center">

<img src=".github/images/banner.png" alt="Native Social: one API for Google Play Games, Game Center and Steam" width="100%">

# Native Social for Unity

**Achievements, leaderboards and sign-in with one API for Google Play Games, Game Center and Steam.**

[![Version](https://img.shields.io/github/v/tag/wagenheimer/UnityNativeSocial?label=version&sort=semver&color=2ea44f)](CHANGELOG.md)
[![Unity 2021.3+](https://img.shields.io/badge/Unity-2021.3%2B-000000?logo=unity&logoColor=white)](https://unity.com)
[![Platforms](https://img.shields.io/badge/platforms-Android%20%7C%20iOS%20%7C%20macOS%20%7C%20Steam-1f6feb)](#platforms)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20Me%20a%20Coffee-FFDD00?logo=buymeacoffee&logoColor=000000)](https://buymeacoffee.com/wagenheimer)

[Install](#install) · [Quick start](#quick-start) · [Platforms](#platforms) · [Editor tools](docs/EDITOR_TOOLS.md) · [API](docs/API.md) · [AI agents](#ai-agents)

</div>

---

Your game reports progress once. Native Social sends it to the store the build is for, by calling the platform SDK directly
instead of Unity's deprecated `Social` class.

- **Offline progress is kept.** On Google Play Games and Game Center, what the player earns while signed out is saved and sent after
  the next sign-in.
- **Sign-in is automatic** on Android and iOS, and the log says in plain words why it failed.
- **Works on Unity 6000.7 and newer**, where Unity removed Game Center. The package has its own GameKit bridge.
- **SDKs are optional.** Without Google Play Games or Steamworks.NET the package still compiles and the calls do nothing.
- **An editor dashboard** audits the project, fixes common mistakes and exports a Steam import pack.

> [!IMPORTANT]
> **Unity 6000.7+ needs Native Social 1.61.0 or newer.** Older versions fail on iOS with
> `CS0234: 'GameCenter' does not exist in the namespace 'UnityEngine.SocialPlatforms'`. See [Game Center](docs/APPLE_GAME_CENTER.md).

## Install

In Unity, open **Window > Package Manager > + > Install package from git URL** and paste:

```
https://github.com/wagenheimer/UnityNativeSocial.git
```

For a build you can repeat, pin a version from the [tags](https://github.com/wagenheimer/UnityNativeSocial/tags) in `Packages/manifest.json`:

```json
"com.wagenheimer.nativesocial": "https://github.com/wagenheimer/UnityNativeSocial.git#v1.63.0"
```

This also installs [Package Hub](https://github.com/wagenheimer/UnityPackageHub), which checks for updates. Then add the SDK of each store you ship on:

| Store | SDK | How |
|---|---|---|
| Google Play | [Google Play Games plugin](https://github.com/playgameservices/play-games-plugin-for-unity) v2 | **Tools > Wagenheimer > Native Social > Install Google Play Games (UPM)** |
| App Store | None | GameKit is built in |
| Steam | [Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET) | Install it as a UPM package |

## Quick start

**1. Tell the package the store ids**, once, at startup:

```csharp
using System.Collections.Generic;
using UnityEngine;
using Wagenheimer.NativeSocial;

public class SocialBootstrap : MonoBehaviour
{
    private void Awake()
    {
        NativeSocial.Initialize(
            androidMap: new Dictionary<string, string> { { "levels_10", "CgkI_aXR36YSEAIQAQ" } },
            iosMap:     new Dictionary<string, string> { { "levels_10", "com.example.levels10" } },
            steamMap:   new Dictionary<string, SteamEntry> { { "levels_10", new SteamEntry(null, "LEVELS_10") } });
    }
}
```

`levels_10` is your own key. Everything else in the game uses that key and never sees a store id. On Android and iOS this call also signs the player in.

**2. Report progress** with the total so far. Call it as often as you like, because only new values are sent:

```csharp
NativeSocial.ReportProgress("levels_10", current: 4, total: 10, completed: false);
```

**3. Open the achievements screen** from a button. If the player is signed out, it asks them to sign in first:

```csharp
NativeSocial.OpenAchievementsUI((opened, error) =>
{
    if (!opened) ShowMyOwnAchievementsScreen(); // Steam has no screen a game can open
});
```

More than a handful of achievements? Keep the ids in an [Achievement Tier Map](docs/ACHIEVEMENT_MAP.md) asset instead of code.

## How it works

```mermaid
flowchart LR
    G["Your game<br/>ReportProgress(key, 4, 10)"] --> N{{"NativeSocial"}}
    N -->|Android| A["Google Play Games"]
    N -->|"iOS, Mac App Store"| B["Game Center"]
    N -->|"Windows, macOS, Linux"| S["Steam"]
    N -.->|signed out| Q[("Saved on the device,<br/>sent after sign-in")]
    Q -.-> A
    Q -.-> B
```

The backend is chosen when the build compiles, so each build contains only the code of its own store.

## In the editor

| Setup Audit finds what is missing | Every achievement and store id in one place |
|:---:|:---:|
| [![Setup Audit tab with its checks and fix buttons](.github/images/setup-audit.png)](docs/EDITOR_TOOLS.md) | [![Achievement editor with example trophies and store badges](.github/images/achievement-map.png)](docs/ACHIEVEMENT_MAP.md) |

## Platforms

| | Google Play Games | Game Center | Steam |
|---|:---:|:---:|:---:|
| Unlock achievements | ✅ | ✅ | ✅ |
| Achievement progress | ✅ steps | ✅ percentage | ✅ stats |
| Progress saved while signed out | ✅ | ✅ | Wait for `SteamReady` |
| Automatic sign-in | ✅ | ✅ iOS, optional on macOS | By the Steam client |
| Native achievements screen | ✅ | ✅ | – |
| Leaderboards | ✅ | ✅ | – |
| Server auth code | ✅ | – | – |
| Setup guide | [Android sign-in](docs/ANDROID_SIGN_IN_SETUP.md) | [Game Center](docs/APPLE_GAME_CENTER.md) | [Steam](docs/STEAMWORKS_SETUP.md) |

### Google Play Games

Sign-in fails unless **every** certificate that signs an installed build is registered in Google Cloud **and** linked in Play Games
Services. Store, upload and local builds can use three different ones. The error is often a misleading `Canceled`. The
[Android guide](docs/ANDROID_SIGN_IN_SETUP.md) goes through each console, and `NativeSocial.GetAndroidDiagnostics()` prints the
certificate your build really has.

### Game Center

iOS needs no setup in Unity: the capability is added to the Xcode project for you. On macOS, turn it on only for the Mac App Store
build with `NativeSocial.AutoConnect(enablePlatformSocial: true)`, and build on a Mac. See the [Game Center guide](docs/APPLE_GAME_CENTER.md).

### Steam

Tell the package when Steamworks is ready, or every call is skipped:

```csharp
#if WAGENHEIMER_NATIVESOCIAL_STEAM && !DISABLESTEAMWORKS && UNITY_STANDALONE
NativeSocial.SteamReady = SteamManager.Initialized;
#endif
```

The Steam build needs that symbol in its Scripting Define Symbols too. For progress bars and several achievements that share one number, see the [Steam guide](docs/STEAMWORKS_SETUP.md).

## Documentation

| Guide | Read it to |
|---|---|
| [API reference](docs/API.md) | See every public call, what each platform does with it and the common mistakes |
| [Achievement Tier Map](docs/ACHIEVEMENT_MAP.md) | Keep all ids and texts in one asset and send them to the stores |
| [Editor tools](docs/EDITOR_TOOLS.md) | Use the dashboard, the setup audit, the in-game debug page and the CI check |
| [Android sign-in](docs/ANDROID_SIGN_IN_SETUP.md) | Register certificates and fix `Canceled` or `DEVELOPER_ERROR` |
| [Game Center](docs/APPLE_GAME_CENTER.md) | Ship on iOS and the Mac App Store |
| [Steam](docs/STEAMWORKS_SETUP.md) | Create stats, bulk import achievements and publish |
| [Changelog](CHANGELOG.md) | Find out what changed |

## AI agents

The package is ready for Claude Code, Codex, Cursor and similar tools:

| File | For |
|---|---|
| [`llms.txt`](llms.txt) | An index of the documentation, to give to any assistant |
| [`AI_AUTOMATION.md`](AI_AUTOMATION.md) | Setting up a game: every dashboard button is also a static call without dialogs |
| [`AGENTS.md`](AGENTS.md) | Changing this package: structure, rules and checks |

A prompt to start with:

> Read https://github.com/wagenheimer/UnityNativeSocial/blob/master/AI_AUTOMATION.md, run the Native Social audit in my open Unity
> project, fix what is safe and tell me what I still have to do in each store console.

## Contributing

Bug reports and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) has the compile check to run before a push.
Please include the output of `NativeSocial.GetAndroidDiagnostics()` or `GetAppleDiagnostics()` in sign-in reports.

## More Unity packages

[Package Hub](https://github.com/wagenheimer/UnityPackageHub) ·
[Build Pipeline](https://github.com/wagenheimer/UnityBuildPipeline) ·
[Cloud Save](https://github.com/wagenheimer/UnityCloudSave) ·
[IAP Helper](https://github.com/wagenheimer/UnityIAPHelper) ·
[LevelPlay Helper](https://github.com/wagenheimer/UnityLevelPlayHelper) ·
[Rate Control](https://github.com/wagenheimer/UnityRateControl) ·
[Rewired Helper](https://github.com/wagenheimer/RewiredHelper) ·
[Tracking](https://github.com/wagenheimer/UnityTracking) ·
[Unity Utils](https://github.com/wagenheimer/UnityUtils) ·
[Debug Kit](https://github.com/wagenheimer/UnityDebugKit)

See them all at [wagenheimer.com/opensource](https://wagenheimer.com/opensource).

## License

[MIT](LICENSE) © Cezar Wagenheimer
