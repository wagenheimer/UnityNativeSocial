# Game Center on iOS and macOS

Unity 6000.7 removed its Game Center implementation ([release notes](https://unity.com/releases/editor/whats-new/6000.7.0f1)), and no
setting brings it back. Since 1.61.0 this package talks to Apple's GameKit through its own native bridge, in every Unity version. The
public API did not change.

> **Do not use `UnityEngine.Social` for Game Center.** It no longer reaches it.

## What goes into the build

| Platform | How |
|---|---|
| iOS | Xcode compiles `Runtime/Plugins/Apple/NativeSocialGameKit.mm`. A build step adds the Game Center capability |
| macOS | After the build, `GameCenterMacPluginBuildStep` compiles the same file with `clang` into `App.app/Contents/PlugIns`. Skipped in Steam builds |

Build the Mac player **on a Mac**, and sign the app **after** the Unity build, so that the library is signed too.

A game that ships on iOS without Game Center can add the `WAGENHEIMER_NATIVESOCIAL_NO_GAMECENTER` define to skip the capability.

## iOS checklist

1. Enable Game Center for the App ID in the Apple Developer portal, and for the app in App Store Connect.
2. Create the achievements and leaderboards in App Store Connect.
3. Put their ids in the `iosMap`, or in the `AppleId` column of the [tier map](ACHIEVEMENT_MAP.md).
4. Test on a device signed in to Game Center.

## Mac App Store checklist

Game Center accepts the app only when all three are true:

1. It is signed with the `com.apple.developer.game-center` entitlement.
2. `Contents/embedded.provisionprofile` is a Mac App Store profile for the same App ID, with Game Center enabled.
3. It was installed from the App Store or TestFlight. A local copy fails even when it is signed correctly.

Turn it on for that build only. Builds for Steam, itch.io and other stores must not call Game Center:

```csharp
NativeSocial.AutoConnect(enablePlatformSocial: isMacAppStoreBuild);
```

## When sign-in fails

The log explains what is missing, and you can print it at any time:

```csharp
Debug.Log(NativeSocial.GetAppleDiagnostics());
```

| Message or symptom | What to do |
|---|---|
| No embedded profile | Embed the Mac App Store provisioning profile before signing |
| Profile without the entitlement | Enable Game Center on the App ID and create the profile again |
| Profile for another bundle id | Use the profile of this app |
| Not installed from the App Store | Test through TestFlight |
| The callback never arrives | A known macOS issue. Use a timeout, then read `NativeSocial.IsAuthenticated` |
| `'GameCenter' does not exist in the namespace` | Update this package to 1.61.0 or newer and remove `Social.*` from the Apple code of the game |
