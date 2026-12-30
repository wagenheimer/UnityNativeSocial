# API reference

Everything is in the static class `NativeSocial`, namespace `Wagenheimer.NativeSocial`. "Key" means your own achievement or leaderboard
name (`locId` in the signatures), the one used in the maps you pass to `Initialize`.

[Startup](#startup) · [Achievements](#achievements) · [Leaderboards](#leaderboards) · [Sign-in](#sign-in) · [Steam](#steam) · [Events and diagnostics](#events-and-diagnostics) · [Common mistakes](#common-mistakes)

## Startup

### `Initialize(androidMap, iosMap, steamMap, androidLeaderboardMap, iosLeaderboardMap, autoConnect = true)`

Call it once, before anything else. Every parameter is optional. A key without an id for the current store is skipped, so a half-filled
map is safe to ship.

On iOS and Android it also starts the sign-in. Pass `autoConnect: false` to do that yourself. Android skips it when the game came from the
Amazon Appstore or the device has no Google Play Services.

### `AutoConnect(enablePlatformSocial = true, onComplete = null)`

Signs in to the service of the platform. Calling it after `Initialize` is safe: it waits for the attempt already running.

| Build | What happens |
|---|---|
| Android | Automatic sign-in, then the sign-in screen if that fails. A player who dismisses the screen is not asked again at startup |
| iOS | Game Center sign-in |
| macOS without Steam | Game Center, only when `enablePlatformSocial` is true. Pass true only in Mac App Store builds |
| Steam and other desktop builds | Nothing |

## Achievements

### `ReportProgress(key, current, total, completed)` — recommended

Sends the total so far. It can be called for every achievement each time the game checks them: values already sent in this session, and
lower ones, are ignored. A value of 0 is not sent.

```csharp
NativeSocial.ReportProgress("levels_10", current: 4, total: 10, completed: false);
```

On Steam, an entry with a stat needs `setStatAbsolute: true` (or `SteamSetStatAbsolute` in the tier map). Otherwise the stat does not
move, because this method always reports a delta of 0.

### `Report(key, delta, current, total, completed)`

The lower-level call, without the filter. Each platform reads only what it needs:

| Parameter | Google Play Games | Game Center | Steam |
|---|---|---|---|
| `delta`: how much was added now | Added as steps, only when `current` is 0 | – | Added to the stat, when it is not absolute |
| `current`: total so far | Steps, never lowered | Used for the percentage | Written to the stat, when it is absolute |
| `total`: value that completes it | – | Used for the percentage | – |
| `completed` | Unlocks | 100% | Unlocks, in explicit mode |

On Android `current` must use the same unit as the steps in Play Console, and only **incremental** achievements accept steps.
An absolute Steam stat is written as it is, so a lower value replaces a higher one. `RaiseSteamStat` never does that.

### `SyncCompleted(keys)`

Unlocks again everything the save says is done. Call it after a sign-in, or when Steam becomes ready: the store can be behind the save
after a reinstall or on a new device. Works on all three platforms.

### `OpenAchievementsUI(onResult = null)` and `ShowAchievementsUI()`

`OpenAchievementsUI` is the one for buttons. It asks a signed-out player to sign in, then opens the screen. The callback gets
`(opened, error)`. `ShowAchievementsUI` only opens the screen and returns false when it cannot. On Steam both report false, because
there is no such screen: show your own.

## Leaderboards

Google Play Games and Game Center only.

```csharp
NativeSocial.SubmitScore("best_score", 1234);
NativeSocial.ShowLeaderboardUI("best_score");
```

`SubmitScore` does nothing while the player is signed out: scores are **not** queued. On Android, `ShowLeaderboardUI(null)` opens the list
of all leaderboards.

## Sign-in

| Member | Use |
|---|---|
| `IsAuthenticated` | Whether the player is signed in. Always false on Steam |
| `Authenticate(callback)` | Game Center sign-in, or the automatic attempt of Google Play Games |
| `AuthenticateManually(callback)` | Android: shows the sign-in screen. `RequestConsent` is the same call |
| `ResetManualSignInDeclined()` | Android: forgets that the player dismissed the screen at startup |
| `GetServerAuthCode(callback, forceRefreshToken = false)` | Android: code for Unity Authentication or your own server. Null when signed out |

On macOS the Game Center callback may never arrive. Keep a timeout, and when it ends read `IsAuthenticated` instead of assuming a failure.

## Steam

These exist **only** when the Steam backend is compiled, so wrap them:

```csharp
#if WAGENHEIMER_NATIVESOCIAL_STEAM && !DISABLESTEAMWORKS && UNITY_STANDALONE
NativeSocial.SteamReady = SteamManager.Initialized;
#endif
```

> The define is automatic inside the package. Your game code sees it only if it is also in the Scripting Define Symbols of the Steam
> build. [Build Pipeline](https://github.com/wagenheimer/UnityBuildPipeline) adds it to Steam profiles.

| Member | Use |
|---|---|
| `SteamReady` | Set to true when `SteamAPI.Init()` succeeded. Until then nothing is sent |
| `RaiseSteamStat(stat, value)` | Raises an INT or FLOAT stat to `value`, never lowers it. For a stat shared by several achievements |
| `Flush()` | Sends the changes of `RaiseSteamStat` to Steam. Call it once after a group |

`SteamEntry(stat, achievement)` describes an achievement. Pass `null` as the stat when there is no progress to show. The four-parameter
constructor also chooses the [unlock model](STEAMWORKS_SETUP.md#unlock-models) and absolute stats.

## Google Play Game Stats

### `RecordGameEvent(name, properties)`

Sends a player event declared in Play Console > Play Games Services > Game Stats. Android only. Send the value of this event (coins in
this run), not lifetime totals: the console adds them up.

```csharp
NativeSocial.RecordGameEvent("level_finished", ("coins", 120), ("stars", 3));
```

## Events and diagnostics

| Member | Use |
|---|---|
| `OnReport`, `OnSubmitScore`, `OnAuthenticated`, `OnLog` | Follow what the package does, for a debug screen or analytics |
| `IsInitialized` | Whether `Initialize` ran |
| `IsReadyToReport` | False only when a report would be lost (Steam not ready). Wait for it if you keep your own "already sent" list |
| `PendingProgressCount` | How many achievements wait for a sign-in |
| `LastAuthenticationReport` | The last sign-in result in plain words |
| `LastSignInStatus` | Android: the status name returned by Google |
| `GetAndroidDiagnostics()` | Package, Play Games app id, **SHA-1 that signed the build**, installer, Play Services versions |
| `GetAppleDiagnostics()` | What a macOS build lacks: profile, entitlement or App Store receipt |

## Common mistakes

| Symptom | Cause |
|---|---|
| `Report called before Initialize` in the log | `Initialize` must run first, in the startup scene |
| Nothing reaches Steam | `SteamReady` was never set, or the Steam define is missing from the build |
| Steam unlocks, but the progress bar does not move | The stat is not published in Steamworks, or `ReportProgress` is used without absolute stats |
| Google returns `Canceled` at once | A console problem, not the player. See [Android sign-in](ANDROID_SIGN_IN_SETUP.md#8-if-sign-in-still-fails) |
| Progress on a Mac App Store build stays in the queue | macOS needs `AutoConnect(true)` |
| An achievement unlocks twice | Another script, such as an old `SteamManager`, also reports. Keep one owner per store |
