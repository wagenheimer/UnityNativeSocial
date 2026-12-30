# Achievement Tier Map

One asset with every achievement of the game: store ids, texts, points and icons. Create it with
**Assets > Create > Wagenheimer > Native Social > Achievement Tier Map**.

```csharp
[SerializeField] private AchievementTierMap map;

private void Awake() =>
    NativeSocial.Initialize(map.BuildAndroidMap(), map.BuildIosMap(), map.BuildSteamMap());

// Trophy 4, tier 2 (silver): 2 of 3
NativeSocial.ReportProgress(AchievementTierMap.LocId(4, 2), current: 2, total: 3, completed: false);
```

> Always build the key with `AchievementTierMap.LocId(trophy, tier)`. A key typed by hand can stop matching the map, and nothing warns you.

## Fields

Each row is one tier of one trophy. A trophy without tiers is a single row with tier 1.

| Field | Used for |
|---|---|
| `TrophyNumber`, `Tier` | The key, `Trophy{N}_{tier}` |
| `GooglePlayId`, `AppleId` | Store ids. Leave them empty until they exist: the row is skipped |
| `SteamAchievement`, `SteamStat` | Steam names. Without an achievement name, the stat name is used |
| `StepsToUnlock`, `IsIncremental` | Progress target |
| `NameTerm`, `EarnedDescriptionTerm`, `NotEarnedDescriptionTerm` | [I2 Localization](https://inter-illusion.com/tools/i2-localization) terms |
| `DisplayName`, `EarnedDescription`, `NotEarnedDescription` | Plain text, used when there is no term or no translation |
| `Points`, `IsHidden` | Sent to the stores, not used in the game |
| `FirstHour` | Marks what a new player earns in the first hour, for the Google Play quality check |

Settings of the whole map: the stores you ship on, the icon folders, the Steam App ID, `SteamDefaultUnlockMode` and
`SteamSetStatAbsolute`. Turn the last one on if you use `ReportProgress`.

## The editor

![Example map: three trophies, one of them without its Google Play id](../.github/images/achievement-map.png)

Select the asset, or open **Dashboard > Achievements**. Each trophy is a card with its tiers, texts and the stores that still lack an id.
Search and filters find the gaps, and the language selector shows the texts as players will read them.

I2 Localization is optional and never a dependency. With it installed:

- **Fill default term keys** names the empty terms.
- **Generate missing I2 terms** creates them with the English text. An existing translation is never changed.

## Google Play quality targets

The Setup Audit checks what [Google recommends](https://developer.android.com/games/guidelines): at least 10 achievements (better 40), at
least 4 of them within the first hour, and progress saved in the cloud. The "Unlockable within 1 hour" column of Play Console is computed
by Google and cannot be set. `FirstHour` is only for this audit.

## Sending to the stores

### Steam

**Export Steam Pack** writes the CSV files and icons for the bulk import. See the [Steam guide](STEAMWORKS_SETUP.md#4-import-the-achievements).

### Google Play and Game Center, with AppDeployHub

[AppDeployHub](https://appdeployhub.com) is an optional service that publishes store data. The **AppDeployHub** card of the editor sends the
texts, translations and icons there:

1. **Sign in with browser** and click **Allow**. No password goes through Unity, and the key stays in the preferences of your editor.
2. Choose the Android and iOS records of the game. This is saved in `ProjectSettings/NativeSocialAppDeployHub.json`, without secrets.
3. **Send to AppDeployHub**. A confirmation shows what goes. Nothing is deleted, and a store changes only if you tick its push box.
4. **Pull from AppDeployHub** brings the new store ids back into the map.

For CI, set the `APPDEPLOYHUB_API_KEY` environment variable.

> [!WARNING]
> **Google Play: import the ZIP, do not use the push.** The push sends no icons, and Play Games Services does not publish achievements
> without a 512x512 icon. Importing the ZIP afterwards creates duplicates.
>
> 1. Send to AppDeployHub without the Google Play push.
> 2. On its Google Play Achievements page, choose **Exportar ZIP (Play Console)**.
> 3. Import the ZIP in Play Console > Play Games Services > Achievements.
> 4. In AppDeployHub choose **Sincronizar IDs do Google**, then pull in Unity.
>
> The Game Center push has no such limit.

### Without AppDeployHub

**Export for AppDeployHub** writes plain versioned JSON (`appdeployhub-achievements/v1`), a good base for your own importer.
