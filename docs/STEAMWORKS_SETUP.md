# Steam achievements and stats

What you need: [Steamworks.NET](https://github.com/rlabrecque/Steamworks.NET) as a UPM package, and access to the app on
[Steamworks](https://partner.steamgames.com).

> **Nothing you save in Steamworks reaches players until you publish it.** Publish new achievements together with the first build that can
> unlock them.

## 1. In the game

```csharp
#if WAGENHEIMER_NATIVESOCIAL_STEAM && !DISABLESTEAMWORKS && UNITY_STANDALONE
NativeSocial.SteamReady = SteamManager.Initialized; // after SteamAPI.Init()
#endif
```

`SteamManager` only starts the API. Until `SteamReady` is true every report is skipped, so call `SyncCompleted` with the finished
achievements once it is.

## 2. Choose how progress works

### One stat per achievement

Give each entry its stat and write absolute values:

```csharp
{ "bombs_25", new SteamEntry("bombs", "BOMBS_25", SteamUnlockMode.ExplicitAchievement, setStatAbsolute: true) }
```

### One stat behind several achievements

"Win 5, 10 and 25 levels" are three achievements and one number. Map them without a stat and send the number once:

```csharp
steamMap["levels_5"]  = new SteamEntry(null, "LEVELS_5");
steamMap["levels_10"] = new SteamEntry(null, "LEVELS_10");

bool changed = NativeSocial.RaiseSteamStat("levels", levelsWon);     // INT
changed |= NativeSocial.RaiseSteamStat("hours", minutesPlayed / 60f); // FLOAT
if (changed) NativeSocial.Flush();                                    // once, after the group
NativeSocial.SyncCompleted(finishedKeys);
```

`RaiseSteamStat` never lowers a stat, so another save slot or a new computer cannot take progress back.

### Unlock models

| `SteamUnlockMode` | The game | Steamworks |
|---|---|---|
| `ExplicitAchievement` (default) | Calls `SetAchievement` when it is completed | The achievement has that API name |
| `StatThreshold` | Only writes the stat | Unlocks when the stat reaches the maximum of the achievement |

## 3. Create the stats

Steamworks has no bulk import for stats. In **Edit Steamworks Settings > Stats & Achievements > Stats**, create one row per stat:

| Column | Value |
|---|---|
| API Name | The name used in the code. It is case-sensitive |
| Type | `INT` for counters, `FLOAT` for hours |
| Set By | `Client` |
| Default | `0` |
| Max | Empty, or at least the highest target |

## 4. Import the achievements

In the achievement editor, **Export Steam Pack** writes the files Steamworks accepts:

| File | Content |
|---|---|
| `<AppID>-achievements-definitions.csv` | API names, linked stats and targets |
| `<AppID>-achievements-localization.csv` | Names and descriptions in every language with a translation |
| `icons/<API_NAME>_ACHIEVED.png`, `_UNACHIEVED.png` | Colour icon and its grey version |
| `stats-to-create.csv` | The list for step 3 |

Then, in **Stats & Achievements > Achievements > Bulk Import/Export**:

1. **Reload the page** if it was open while you created the stats. It does not see new ones and reports "stat does not exist".
2. Use **Configure Languages** so that they match the columns of the localization file.
3. Drop the CSV files and icons on the upload area, and turn off the automatic grey icons, since the pack has them.
4. Read the pending changes. The number under "to add" and "to change" should be the ones you expect. Then save.

An API name that already exists is updated and players keep what they earned. **Never rename the API name of a published achievement.**

## 5. Publish and check

1. Upload the build that reports the achievements.
2. In **Publish**, review the differences and publish.
3. Play with the build started by Steam. The Steam console (`steam://open/console`) has `achievement_clear <AppID> <API_NAME>` to test an
   unlock again.
4. Run **Tools > Wagenheimer > Native Social > Verify Setup**.
