# Editor tools

Open the dashboard with **Tools > Wagenheimer > Native Social > Dashboard**.

![The Setup Audit tab](../.github/images/setup-audit.png)

| Tab | What it does |
|---|---|
| **Setup Audit** | Checks SDKs, defines, startup code, ids and project settings. Many findings have a fix button. Copies a report, or a prompt for an AI agent |
| **Play Games** | Application id, Android resources and the optional Web client id, applied with Google's own setup |
| **Steam Setup** | The stats to create and the Steam pack |
| **Achievements** | Every [tier map](ACHIEVEMENT_MAP.md) of the project and what it still lacks |
| **Live Tester** | Sign in, report and submit a score by hand in Play Mode |
| **Checklist** | Release steps for each store console, ticked per computer |
| **Docs & Updates** | Code to copy and the update check |

![The Checklist tab](../.github/images/checklist.png)

The audit reads your project. It cannot see the store consoles, so a green result does not prove that a certificate is registered or that
an achievement is published.

## Audit in CI

```bash
Unity -batchmode -quit -projectPath "<project>" -logFile - \
  -executeMethod Wagenheimer.NativeSocial.Editor.NativeSocialAudit.RunHeadlessAndLog
```

It writes a Markdown report to the log and exits with code 1 if a check failed.

## In-game debug page

Tests everything on a device without a line of code. It needs the optional [Debug Kit](https://github.com/wagenheimer/UnityDebugKit):

```
https://github.com/wagenheimer/UnityDebugKit.git#v1.0.0
```

It appears by itself in the Editor and in development builds. Press **F7**, or tap **DEBUG** and choose **Native Social**, to:

- see the connection state and the platform diagnostics;
- add steps to an achievement, unlock it or reset it on the page;
- sign in, open the native screens and send the finished achievements again;
- report any key or score by hand, and follow the log of every call.

**Hide it for screenshots:** **Tools > Wagenheimer > Debug Overlays** turns off the overlays of all Wagenheimer packages. The
`WAGENHEIMER_NO_DEBUG_OVERLAYS` define keeps them from being created.

## Scripting defines

| Define | Set by | Effect |
|---|---|---|
| `WAGENHEIMER_NATIVESOCIAL_GPGS` | The Google Play Games UPM package | Compiles the Android backend |
| `WAGENHEIMER_NATIVESOCIAL_STEAM` | The Steamworks.NET UPM package | Compiles the Steam backend. Add it to the Steam build too if game code uses it |
| `WAGENHEIMER_NATIVESOCIAL_NO_GAMECENTER` | You | iOS: does not add the Game Center capability |

> The Google plugin imported from a `.unitypackage` is loose files, not a package, so the define never appears and Android calls do
> nothing. **Install Google Play Games (UPM)** replaces it.
