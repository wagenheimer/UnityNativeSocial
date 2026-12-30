# Working on Native Social

Instructions for AI agents and contributors who change **this package**. To set up a game that uses it, read
[AI_AUTOMATION.md](AI_AUTOMATION.md).

This is a Unity package (UPM). The repository root is the package root: there is no Unity project here.

## Rules

1. **Game Center never goes through `UnityEngine.Social`.** Unity 6000.7 removed that implementation, and no setting restores it. Do not add
   `UnityEngine.SocialPlatforms.GameCenter`, `GameCenterPlatform` or `Social.*` to Apple code, here or in a game. `Social.*` is
   acceptable only inside Google Play Games blocks.
2. **Commit the `.meta` of every new file.** Unity does not create them for packages installed from git, so a script without one is not
   compiled. The error, `CS0246`, appears in another file.
3. **Do not edit `version` in `package.json` or `CHANGELOG.md`.** A push to `master` does it: see [Release](#release).
4. **Keep optional things optional.** No hard dependency on Odin, I2 Localization, Google Play Games, Steamworks.NET or Debug Kit. I2 is
   reached by reflection in `Editor/I2Bridge.cs`: never write `using I2.Loc;`.
5. **Build keys with `AchievementTierMap.LocId(trophy, tier)`.** Never format `Trophy{N}_{tier}` by hand.
6. **Store pushes stay opt-in.** They create real achievements. Google Play must never be pushed by API: `GooglePlayCorrectFlow` in
   `AchievementHubFlows` is the one text that explains why.
7. **No secrets in project files or logs.** The AppDeployHub key lives in `EditorPrefs` or the `APPDEPLOYHUB_API_KEY` variable.
8. **Look up SDK symbols in a real copy** (`Library/PackageCache/com.google.play.games@*`, `com.rlabrecque.steamworks.net@*`). They change
   between versions.
9. **Update the guide in `docs/`** when you change behaviour, and keep `NativeSocialChecklistView.cs` in agreement with it.

## Check before a push

```bash
Tools~/compile-check.sh "<a Unity project that uses this package>"
```

It compiles `Runtime/` once per platform without opening Unity. It is needed because the CI does **not** compile: an error inside a Steam
or Game Center block would reach a release.

It does not cover `Editor/` or the native `.mm` file. For the first, open a project that uses the package and run the EditMode tests in
`Tests/Editor/`. For the second, only a real iOS or macOS build proves it.

## Where things are

### Runtime

| File | Content |
|---|---|
| `NativeSocial.cs` | The public API, `SteamEntry` and `SteamUnlockMode` |
| `NativeSocial.AutoConnect.cs` | Automatic sign-in, and joining an attempt already running |
| `NativeSocial.Pending.cs` | Progress saved while signed out |
| `NativeSocial.Android.cs`, `.AndroidDiagnostics.cs` | Google Play Games |
| `NativeSocial.Apple.cs`, `AppleGameCenter.cs` | Game Center, C# side |
| `Plugins/Apple/NativeSocialGameKit.mm` | Game Center, native side |
| `NativeSocial.Steam.cs` | Steam |
| `AchievementTierMap.cs` | The achievements asset and its map builders |
| `UI/NativeSocialDebugOverlay*.cs` | Page for the optional Debug Kit. Does nothing without it |

The backends are `partial` files behind `#if`, so one build holds one backend. The defines come from `versionDefines` in
`Wagenheimer.NativeSocial.asmdef`.

**A new Game Center feature** needs an `NSGK_*` C function in the `.mm` and its `DllImport` in `AppleGameCenter.cs`. Callbacks run on the
main thread and go through the single `MonoPInvokeCallback`, or IL2CPP fails.

### Editor

| File | Content |
|---|---|
| `NativeSocialDashboardWindow.cs`, `UI/` | The dashboard and its tabs, in UI Toolkit |
| `NativeSocialAudit.cs` | The setup audit, also for CI. Every finding needs a `WhatIsThis` in plain language |
| `NativeSocialAutomation.cs` | The buttons as static calls, for agents |
| `UI/AchievementMapEditorView.cs` | The achievement editor, shared by the dashboard and the Inspector. Do not fork it |
| `SteamPackExporter.cs` | The Steam CSV files and icons |
| `GpgsInstaller.cs` | Installs Google Play Games as a UPM package. Do not replace it with a link: the `.unitypackage` never sets the define |
| `AppDeployHub*.cs`, `Achievement*.cs` | Sending to and pulling from AppDeployHub. The JSON format and the sign-in must match the server |
| `Build/` | iOS capability and macOS native library |
| `UpdateChecker.cs`, `PackageHubBootstrap/` | Copied from the sibling packages. Port a fix to them by hand |

### UI Toolkit

Do not start a `Button.text` or a `Label` with an emoji: on Windows the icon covers the text. Use
`NativeSocialUIStyle.ApplyIconText(button, text)` or `CreateIconLabel`.

## Release

Every push to `master` runs `.github/workflows/bump-version.yml`. It computes the version from the commit messages (`feat:` = minor, others =
patch), writes `package.json` and `CHANGELOG.md`, commits and then creates the tag. Add `[skip ci]` when a change needs no release.

The tag must be created **after** the version commit. In the wrong order, the tagged `package.json` has the old version and Package Hub
reports an update forever.
