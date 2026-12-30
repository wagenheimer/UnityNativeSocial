# Changelog
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.63.2] - 2026-12-30
- d70c6fd fix: keep the dashboard header readable next to long tabs, and add screenshots to the docs

## [1.63.1] - 2026-12-30
- 19f748a docs: rewrite the documentation and add guides, an AI index and a banner

## [1.63.0] - 2026-12-30
- b649465 feat: Steam stats shared by several achievements (RaiseSteamStat)

## [1.62.3] - 2026-12-15
- 8945a14 docs: sign-in troubleshooting lists Google Auth Platform audience in Testing

## [1.62.2] - 2026-12-13
- ed86876 docs: point Buy Me a Coffee link to profile

## [1.62.1] - 2026-12-12
- 807d38e docs: add Buy Me a Coffee link

## [1.62.0] - 2026-12-11
- 927d3d5 feat: show the debug overlay through the shared Debug Kit

## [1.61.3] - 2026-12-11
- 0496232 fix: debug overlay no longer throws with the new Input System only

## [1.61.2] - 2026-12-11
- a2a63f1 fix: NativeSocial.IsAuthenticated exists on every build target

## [1.61.1] - 2026-12-10
- 334f4f6 fix(mac): do not add the Game Center bridge to Steam builds

## [1.61.0] - 2026-12-10
- 3a274be feat: own GameKit bridge for Game Center (Unity 6000.7 removed it)

## [1.60.0] - 2026-12-09
- b1b2ed3 feat: Google Play quality targets (first-hour achievements, cloud save) in audit, checklist and docs

### Added
- Google Play quality targets: `FirstHour` flag on achievement entries, Setup Audit checks (10+ achievements, 4+ in the first hour, cloud save), two checklist items and the matching README/AGENTS.md sections.

## [1.59.0] - 2026-12-09
- aee7c09 feat: point Google Play achievements to the ZIP import, never the API push

### Changed
- Google Play achievements: the API push sends no icons (Play Games cannot publish) and conflicts with the ZIP import, so the tool now points to the correct flow (AppDeployHub "Exportar ZIP (Play Console)" + Play Console import + sync + Pull) in the Tier Map card, the Send dialog, the automation report, the audit hint, README, AI_AUTOMATION.md and AGENTS.md.

## [1.58.2] - 2026-12-09
- 0be4673 fix: do not log the quick-cancel GPGS error in the Editor (DummyClient always cancels in 0 ms)

## [1.58.1] - 2026-12-08
- 7312f04 fix(steam): honour DISABLESTEAMWORKS so non-Steam builds use their own backend

## [1.58.0] - 2026-12-07
- fb0d119 feat: Initialize signs in by itself on iOS and Android

## [1.57.0] - 2026-12-07
- 8967d4f feat: warn once when progress queues but sign-in was never attempted

## [1.56.1] - 2026-12-06

### Fixed
- fix(audit): the Game Center prefix check no longer throws (ArgumentOutOfRange) when every Apple id already has a game prefix.

## [1.56.0] - 2026-12-06

### Added
- feat(audit): "Game Center achievement ids carry a game prefix" (Info). Apple wants an Achievement ID unique across every app of the account, so a generic id such as `Trophy1_1` is refused (VENDOR_IDENTIFIER_DUPLICATE) once another game uses it. The check names the ids with no game prefix and points to AppDeployHub's Game Center ID prefix.

## [1.55.0] - 2026-12-06
- 16173dc feat(appdeployhub): sign in with browser, default server appdeployhub.com

### Added
- feat(appdeployhub): "Sign in with browser" is the main way to connect. It opens AppDeployHub in the default browser; you sign in there (password, passkey, 2FA, Google/GitHub) and click Allow, and the editor receives its key by itself, over a loopback address with PKCE. No password is typed into Unity. E-mail + password and a pasted API key are still there under Advanced.
- feat(automation): `NativeSocialAutomation.SignInWithBrowser()` (poll `IsBusy` / `LastReport`), `CancelSignIn()` and `SignOut()`, so an AI agent driving the editor through the Unity CLI can get a session without anyone typing a password. See AI_AUTOMATION.md.

### Changed
- AppDeployHub's server URL defaults to https://appdeployhub.com; the field only matters for a self-hosted server (Advanced).

## [1.54.1] - 2026-12-06
- 3ee122a fix(gpgs): treat Unity's own External Dependency Manager as installed
- a1d7e93 fix(automation): install the Play Games plugin with no dialog when automation runs it

### Fixed
- fix(automation): installing the Google Play Games plugin from `NativeSocialAutomation` (or its audit fixes) shows no dialog, so an agent driving the editor is never stuck on a modal.
- fix(gpgs): Unity's own External Dependency Manager counts as installed, so the plugin install no longer adds Google's copy next to it.

## [1.54.0] - 2026-12-06
- 38b452a feat(automation): no-dialog API for AI agents, Play Games id from AppDeployHub, smarter audit

### Added
- feat(automation): `NativeSocialAutomation`, public static calls for everything the windows do with a button (Status, Audit, ApplyAuditFixes, ListApps, SelectApps, Send, Pull, InstallPlayGamesPlugin, SetupPlayGames), with no dialogs, so an AI agent can drive an open editor through `unity command script eval`. See AI_AUTOMATION.md.
- feat(playgames): the Play Games application id comes from the Android app in AppDeployHub, so the Play Games tab can be filled without typing it.
- feat(audit): the androidx.fragment finding has a one-click fix that pins 1.8.9 in mainTemplate.gradle and in an External Dependency Manager XML.

### Fixed
- fix(audit): Steam names no longer flag a non-progress achievement that has only its Steam achievement name (explicit unlock mode needs a SteamStat only for progress achievements).
- fix(audit): a missing Google Play Games plugin is a Warning when the tier map targets Android (it was easy to miss among Info lines).

## [1.53.0] - 2026-12-06
- 587b45e feat(appdeployhub): upload each achievement's own icon on Send

### Added
- feat(appdeployhub): the map has a Google Play icon folder and a Game Center icon folder. Send to AppDeployHub now also uploads each achievement's own icon (matched by Steam API name, name term or key), and when a store push is ticked it is queued after the icons, so the store receives them. A new "Upload icons" button sends only the icons.

## [1.52.0] - 2026-12-05
- 8e3c745 feat: hide this debug overlay with the shared Wagenheimer switch

## [1.51.4] - 2026-12-05
- c20bd61 fix(steam): fill {0} targets and use Steam's brazilian/latam language codes in the pack

### Fixed
- fix(steam): the Steam pack's localization CSV no longer writes an unresolved `{0}` in names and descriptions ("Clear {0} snow blocks."); it is replaced with the tier target, the same number written as `progress_stat_max`, in every language column.
- fix(steam): language columns are now chosen from the I2 language code first, then the name. Brazilian Portuguese (`pt`, `pt-BR`, "Portuguese", "Portuguese (Brazil)") is now `brazilian`; `portuguese` (Portugal) is kept only for `pt-PT` / "Portuguese (Portugal)". Latin American Spanish (`es-419`) is now `latam`, `zh-TW` is `tchinese`, and the other Steam languages (Arabic, Bulgarian, Danish, Finnish, Greek, Hungarian, Indonesian, Norwegian, Romanian, Swedish, Thai, Ukrainian, Vietnamese) are recognised. A second I2 language that maps to a column already taken is skipped and listed in the README.

## [1.51.3] - 2026-11-28
- 2056cef chore: re-slot menu under Tools/Wagenheimer

### Changed
- menu: the package's items now sit on a fixed alphabetical slot under **Tools ▸ Wagenheimer** (Package Hub first, Check for Updates last); internal order unchanged

## [1.49.0] - 2026-11-06
- feat(map): `AchievementTierMap.Platforms` chooses the stores a game ships achievements on (Android, Apple, Steam, any combination). A disabled store gets an empty map, and the audit and checklist stop counting its missing IDs.
- feat(map): `UseAppDeployHub` hides the AppDeployHub tools. They are also hidden when neither Google Play nor Game Center is enabled.
- feat(steam): "Export Steam pack" writes the definitions and localization CSV files and the achieved and unachieved icons for the Steamworks Bulk Import/Export tab, plus the stats to create by hand, which Steamworks has no bulk import for. `SteamAppId` and `IconFolder` configure it.
- feat(report): `NativeSocial.ReportProgress` sends only new unlocks and higher progress, so a game can report every achievement on each evaluation.
- fix(steam): `BuildSteamMap` also includes achievements without a stat, which only need an explicit unlock.

## [1.48.0] - 2026-11-06
- feat(android): The Google Play Games plugin is now optional. Every Android code path is gated on `UNITY_ANDROID && WAGENHEIMER_NATIVESOCIAL_GPGS`, so a project without `com.google.play.games` compiles for Android and `NativeSocial` becomes a no-op there. A loose `Assets/GooglePlayGames` install must define `WAGENHEIMER_NATIVESOCIAL_GPGS` itself (the Setup Audit already reports this).

## [1.23.2] - 2026-10-05
- fix(ui): `NativeSocialDebugOverlay` now defines the `FindMapAsset()` helper it calls, and `ResolveLocIdTitle` iterates the entries instead of comparing the `AchievementTierEntry` struct to null (`CS0103` / `CS0019`).
- fix(audit): Escape the literal braces in the "Manual Edit Needed" dialog's interpolated string (`CS8635`).

## [1.23.1] - 2026-10-05
- fix(ui): Added the missing `using System.Collections;` to `NativeSocialDebugOverlay` so `HideToastRoutine`'s non-generic `IEnumerator` return type resolves (fixes `CS0305: Using the generic type 'IEnumerator<T>' requires 1 type arguments`).

## [1.23.0] - 2026-10-05
- feat(steam): Steam achievements can now go through `NativeSocial.Report` on every platform. `SteamEntry` gains `Mode` (`SteamUnlockMode.StatThreshold` / `ExplicitAchievement`) and `SetStatAbsolute`; `StatThreshold` + absolute writes reproduce the legacy Storm Tale 2 behavior (stats only, no `SetAchievement`), so a single cross-platform `Report` call covers Android, iOS and Steam.
- feat(map): `AchievementTierMap` gains map-wide `SteamDefaultUnlockMode` / `SteamSetStatAbsolute` and a per-tier `SteamAchievement` name; `BuildSteamMap()` honors them. Defaults keep pre-existing maps behaving exactly as before.
- feat(ui): Achievement editor gains a "Steam unlock model" card (dropdowns + live help); Setup Audit reports the active model; Checklist, Docs and README document both models.
- tests: Cover the new `BuildSteamMap` modes and the backward-compatible `SteamEntry` constructor.

## [1.22.3] - 2026-10-05
- feat(ios): Enable GameKit default achievement completion banner (`ShowDefaultAchievementCompletionBanner(true)`) automatically on iOS during initialization and authentication.
- feat(ui): Added in-game achievement unlock toast notification to `NativeSocialDebugOverlay` for visual feedback in Editor and builds.
- feat(audit): Added Mobile Player Authentication audit check and 1-click `Add Authenticate to <file>` automatic script injector.
- feat(audit): Added Best Practice check for In-Game Achievements UI Button (`ShowAchievementsUI()`) across Core, Android, and iOS audits and checklists.
- feat(bootstrap): Updated `NativeSocialBootstrap` template with `autoAuthenticateOnMobile = true` to authenticate automatically at startup.

## [1.22.0] - 2026-10-05
- feat: Comprehensive modern UI Toolkit in-game `NativeSocialDebugOverlay` matching `UnityIAPHelper`, `UnityRateControl`, and `UnityBuildPipeline`:
  - **Auto-Initialization**: Runs automatically via `[RuntimeInitializeOnLoadMethod]` in Development Builds and Editor (zero manual setup).
  - **Floating Pill Button**: Draggable `"🎮 SOCIAL DBG"` button with live status LED dot (Green/Amber/Red).
  - **Interactive Achievement Tester**: Dynamically renders card list of all achievements from `AchievementTierMap` and registered maps with live progress bars, `+1 Step`, `+5 Steps`, `✓ Unlock (100%)`, and `↺ Reset` buttons.
  - **Search & Filters**: Live search by title, LocID or platform key, platform filter pills (All / Android / iOS / Steam), and completion state filters (All / In Progress / Completed).
  - **Diagnostics & Quick Actions**: 1-click `Authenticate`, `Manual Auth (GPGS)`, `Show Achievements UI`, `Show Leaderboard UI`, and `Re-Sync Completed`.
  - **Manual Command Dispatcher**: Test arbitrary LocIDs, step counters, and leaderboard score submissions.
  - **Live Event Log**: Real-time event stream tracking all `Report`, `Authenticate`, and `SubmitScore` calls with timestamps and severity highlights.
  - **Mobile Touch Zoom & Maximize**: `A-` / `A+` zoom controls and `⛶` maximize toggle, with automatic mobile scale and PlayerPrefs persistence.
  - **PanelSettings Resource**: Bundled `NativeSocialDebugPanelSettings.asset` and `NativeSocialDebugTheme.tss` for error-free rendering on device builds.
- feat: Added observability properties (`IsInitialized`, `AndroidMap`, `IosMap`, `SteamMap`, `AndroidLeaderboardMap`, `IosLeaderboardMap`) and event hooks (`OnReport`, `OnSubmitScore`, `OnAuthenticated`, `OnLog`) to `NativeSocial`.

## [1.21.2] - 2026-10-03
- fix: Use the `UnityEngine.Social` facade for Game Center calls on iOS (`GameCenterPlatform` static methods no longer exist in Unity 6), fixing CS0120/CS1501 iOS build errors. `ShowLeaderboardUI` now opens the default Game Center leaderboards screen.

## [1.21.1] - 2026-10-03
- fix: Exclude Steamworks code from Android/iOS builds (Steamworks.NET has no mobile assembly), fixing CS0246 "The type or namespace name 'Steamworks' could not be found".

## [1.15.0] - 2026-09-30
- feat: Add "Pull from AppDeployHub" button in Achievements view to pull store-generated Google Play IDs and Apple IDs directly into `AchievementTierMap`.
- feat: Achievement list tooltips + I2 source/refresh, points card with store-limit validation and auto-distribute.
- feat: Searchable multi-select AppDeployHub app picker with platform badges.

## [1.14.0] - 2026-09-30
- chore: Automated version bump to v1.14.0.

## [1.4.1] - 2026-09-26
- fix: Replace invalid `Color.transparent` with `Color.clear` in `NativeSocialHubWindow.cs`.
- fix: Fix `PackageHubWindow.Open` method invocation to `PackageHubWindow.ShowWindow`.

## [1.4.0] - 2026-09-26
- feat: Add runtime in-game `NativeSocialDebugOverlay` and scene menu helper.

## [1.3.0] - 2026-09-26
- feat: UI Toolkit Dashboard (`Tools/Wagenheimer/Native Social/Dashboard...`, priority = 0) with comprehensive Checker and Helper:
  - **Overview**: System platform summary, detected SDKs, architecture highlights.
  - **Checker & Audit**: Platform diagnostics for Android GPGS, iOS Game Center, and Steamworks.NET with 1-click scripting define switcher.
  - **Helper & Live Tester**: Interactive test runner for Authenticate, Report progress, Submit leaderboard score, and platform UI invocations.
  - **Guides & Snippets**: Ready-to-copy code snippets with 1-click clipboard actions.
  - **About**: Ecosystem directory and author bio.
- feat: Fail-safe dual styling (inline flex layouts + `NativeSocialCommon.uss`).
- chore: Reorganize menu priorities with Dashboard as the primary option.

## [1.2.3] - 2026-09-18
- feat: migrate to centralized UnityPackageHub (`com.wagenheimer.packagehub`)

## [1.2.2] - 2026-09-05
- 9b8b256 fix: declare missing _iosLeaderboardMap field
- 351295e chore: bump version to v1.2.1

## [1.2.1] - 2026-09-05
- 06a9259 fix: expose WAGENHEIMER_NATIVESOCIAL_GPGS version define for com.google.play.games
- 096029e chore: bump version to v1.2.0

## [1.2.0] - 2026-09-05
- 979b1c9 feat: Android GPGS authentication (auto + manual), server auth code and leaderboards
- 8b7b5f7 chore: bump version to v1.1.4

## [1.1.4] - 2026-07-19
- a452ad6 fix: avoid false Report-before-Initialize warnings and log spam
- 03d763e chore: bump version to v1.1.3

## [1.1.3] - 2026-07-16
- f5e4b87 chore: translate UI, docs and comments to English
- c39d41f chore: bump version to v1.1.1

## [1.1.1] - 2026-07-09
- 2524ad9 fix: add missing .meta for Editor/ and Runtime/ folders
- 1c346fc chore: bump version to v1.1.0

## [1.1.0] - 2026-07-09
- 0deb51e feat: fix manual check ignoring 24h throttle, show dialog, redesign popup
- 93b9b40 chore: bump version to v1.0.3

## [1.0.3] - 2026-07-08
- a7c1fe6 fix: corrige geracao do CHANGELOG.md no workflow de bump de versao
### Changed
- `NativeSocial.ShowAchievementsUI()` now returns `bool` instead of `void`: true when a native achievements screen was shown, false when there is none for the current platform/state (e.g. Steam/standalone has no scriptable achievements overlay, or Android where the player isn't signed in). Callers should show their own custom achievements UI when it returns false.

## [1.0.2] - 2026-07-08
### Fixed
- `Editor/UpdateChecker.cs`: ambiguous `PackageInfo` reference (CS0104) between `UnityEditor.PackageInfo` and `UnityEditor.PackageManager.PackageInfo` — now fully qualified.
- `Editor/UpdateChecker.cs`: update-check URLs pointed at the `github.com` repo page on the `main` branch instead of `raw.githubusercontent.com` on `master` — the check silently never worked before this fix.
- `Editor/UpdateAvailableWindow.cs`: "Update Now" blocked the Editor UI thread with a busy-wait loop on the UPM `AddRequest`; now polled non-blockingly via `EditorApplication.update`.
### Added
- `Runtime/Wagenheimer.NativeSocial.asmdef`: explicit reference to the Steamworks.NET assembly (`com.rlabrecque.steamworks.net`), required to compile the Steam code path.
- `Runtime/Wagenheimer.NativeSocial.asmdef`: `versionDefines` entry that auto-defines `WAGENHEIMER_NATIVESOCIAL_STEAM` whenever Steamworks.NET is present, removing the manual Scripting Define Symbols step.
- Full English XML-doc/inline comments across `Runtime/NativeSocial.cs`, `Editor/UpdateChecker.cs`, `Editor/UpdateAvailableWindow.cs`, `Editor/NativeSocialMenuItems.cs`, and `Samples~/DefaultSetup/NativeSocialBootstrap.cs`.

## [1.0.0] - 2026-07-08
### Added
- NativeSocial static API: `Initialize`, `Report`, `SyncCompleted`, `ShowAchievementsUI`, `Authenticate`, `Flush`
- Android: Google Play Games integration via PlayGamesPlatform (IncrementAchievement, UnlockAchievement, ShowAchievementsUI)
- iOS: Game Center integration via GameCenterPlatform (ReportProgress, ShowAchievementsUI, Authenticate)
- Steam: Steamworks integration via SteamUserStats (SetStat, SetAchievement, StoreStats)
- Configurable achievement ID maps per platform (`Initialize` with LocID → PlatformID dictionaries)
- Editor auto-update checker (checks GitHub releases every 24h)
- UpdateAvailableWindow with one-click upgrade via UPM
- Menu items under Tools/Wagenheimer/Native Social
- CI workflow for automatic version bump on push to main
