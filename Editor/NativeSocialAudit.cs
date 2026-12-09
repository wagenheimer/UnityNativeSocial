using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using UnityEditor;

using UnityEngine;

namespace Wagenheimer.NativeSocial.Editor
{
    public enum AuditSeverity
    {
        Pass,
        Info,
        Warning,
        Fail
    }

    public struct AuditResult
    {
        public string Category;
        public string Title;
        public AuditSeverity Severity;
        public string Detail;
        public string FixHint;

        /// <summary>Path to the source file or asset detected by this check (e.g. "Assets/.../Main.cs"), if any.</summary>
        public string AssetPath;

        /// <summary>Plain-language explanation of what this check is, why it exists and how it behaves —
        /// shown under the title so a developer unfamiliar with platform SDKs understands the finding
        /// without needing to read source code.</summary>
        public string WhatIsThis;

        /// <summary>Ready-to-paste task for an AI coding agent. Empty for Pass results.</summary>
        public string Prompt;

        /// <summary>One-click in-Editor fix (label + action). Null when the finding needs manual work.</summary>
        public string FixLabel;
        public Action Fix;
    }

    /// <summary>
    /// Headless-friendly audit of the project's Native Social setup: which platform SDKs are present,
    /// whether a bootstrap/initialization exists, and whether an <see cref="AchievementTierMap"/> covers
    /// every platform. Run from the Dashboard, or in CI:
    /// <code>Unity -batchmode -quit -projectPath "&lt;project&gt;" -logFile - -executeMethod Wagenheimer.NativeSocial.Editor.NativeSocialAudit.RunHeadlessAndLog</code>
    /// </summary>
    public static partial class NativeSocialAudit
    {
        public const string CategoryCommon = "⚙️ Core & Mapping";
        public const string CategorySteam = "🖥️ Steam (Steamworks.NET)";
        public const string CategoryAndroid = "🤖 Android (Google Play Games)";
        public const string CategoryIOS = "🍎 iOS (Game Center)";
        public const string CategoryRecommended = "⚙️ Recommended project settings";

        public struct ProjectCodeAnalysis
        {
            public bool HasInitialize;
            public string InitializePath;
            public bool HasAuthenticate;
            public string AuthenticatePath;
            public bool HasReport;
            public string ReportPath;
            public bool HasLocId;
            public string LocIdPath;
            public bool HasSyncCompleted;
            public string SyncCompletedPath;
            public bool HasShowAchievementsUI;
            public string ShowAchievementsUIPath;
            public bool HasGameStats;
            public string GameStatsPath;
        }

        private static ProjectCodeAnalysis? _cachedAnalysis;

        [MenuItem("Tools/Wagenheimer/Native Social/Verify Setup...", priority = 26)]
        public static void OpenWindow() => NativeSocialDashboardWindow.Open(NativeSocialDashboardWindow.Tab.SetupAudit);

        /// <summary>Writes a Markdown report to the log and exits with code 1 if any check failed (batch mode).</summary>
        public static void RunHeadlessAndLog()
        {
            var results = RunAudit();
            Debug.Log(ToMarkdown(results));

            if (results.Any(r => r.Severity == AuditSeverity.Fail))
                EditorApplication.Exit(1);
        }

        public static List<AuditResult> RunAudit()
        {
            var results = new List<AuditResult>();

            AuditCommon(results);
            AuditSteam(results);
            AuditAndroid(results);
            AuditIOS(results);
            AuditRecommendedSettings(results);
            AttachPrompts(results);

            return results;
        }

        #region Core & Mapping

        public static ProjectCodeAnalysis AnalyzeProjectCode(bool forceRefresh = false)
        {
            if (_cachedAnalysis.HasValue && !forceRefresh)
                return _cachedAnalysis.Value;

            var analysis = new ProjectCodeAnalysis();
            var guids = AssetDatabase.FindAssets("t:MonoScript");
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) continue;
                if (path.IndexOf("NativeSocial", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    (path.EndsWith("NativeSocialAudit.cs", StringComparison.OrdinalIgnoreCase) ||
                     path.EndsWith("NativeSocialAuditView.cs", StringComparison.OrdinalIgnoreCase) ||
                     path.EndsWith("NativeSocialChecklistView.cs", StringComparison.OrdinalIgnoreCase) ||
                     path.EndsWith("NativeSocialBootstrap.cs", StringComparison.OrdinalIgnoreCase)))
                    continue;

                var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script == null) continue;
                var text = script.text;
                if (string.IsNullOrEmpty(text)) continue;

                if (!analysis.HasInitialize && text.Contains("NativeSocial.Initialize"))
                {
                    analysis.HasInitialize = true;
                    analysis.InitializePath = path;
                }

                // Initialize signs in by itself on iOS/Android unless the game opts out with autoConnect: false.
                var initializeSignsIn = text.Contains("NativeSocial.Initialize") && !text.Contains("autoConnect: false");
                if (!analysis.HasAuthenticate && (initializeSignsIn || text.Contains("NativeSocial.AutoConnect") || text.Contains("NativeSocial.Authenticate") || text.Contains("Social.localUser.Authenticate") || text.Contains("PlayGamesPlatform.Instance.Authenticate")))
                {
                    analysis.HasAuthenticate = true;
                    analysis.AuthenticatePath = path;
                }

                if (!analysis.HasReport && text.Contains("NativeSocial.Report"))
                {
                    analysis.HasReport = true;
                    analysis.ReportPath = path;
                }

                if (!analysis.HasLocId && (text.Contains("AchievementTierMap.LocId") || text.Contains(".LocId(")))
                {
                    analysis.HasLocId = true;
                    analysis.LocIdPath = path;
                }

                if (!analysis.HasSyncCompleted && (text.Contains("NativeSocial.SyncCompleted") || text.Contains(".SyncCompleted") || text.Contains("SyncAchievementTiers")))
                {
                    analysis.HasSyncCompleted = true;
                    analysis.SyncCompletedPath = path;
                }

                if (!analysis.HasShowAchievementsUI && (text.Contains("NativeSocial.OpenAchievementsUI") || text.Contains("NativeSocial.ShowAchievementsUI") || text.Contains("Social.ShowAchievementsUI")))
                {
                    analysis.HasShowAchievementsUI = true;
                    analysis.ShowAchievementsUIPath = path;
                }

                if (!analysis.HasGameStats && text.Contains("RecordGameEvent"))
                {
                    analysis.HasGameStats = true;
                    analysis.GameStatsPath = path;
                }

                if (analysis.HasInitialize && analysis.HasAuthenticate && analysis.HasReport && analysis.HasLocId && analysis.HasSyncCompleted && analysis.HasShowAchievementsUI && analysis.HasGameStats)
                    break;
            }

            _cachedAnalysis = analysis;
            return analysis;
        }

        private static void AuditCommon(List<AuditResult> results)
        {
            var code = AnalyzeProjectCode(forceRefresh: true);
            var bootstrapGuids = AssetDatabase.FindAssets("NativeSocialBootstrap t:MonoScript");
            bool hasBootstrapScript = bootstrapGuids.Length > 0;
            string bootstrapPath = hasBootstrapScript ? AssetDatabase.GUIDToAssetPath(bootstrapGuids[0]) : null;

            // 1. Startup Initialization
            if (code.HasInitialize)
            {
                Add(results, CategoryCommon, "Startup Initialization", true,
                    $"NativeSocial.Initialize(...) detected in project code: '{code.InitializePath}'.",
                    null,
                    whatIsThis: "NativeSocial is initialized at startup directly from your game code with your achievement maps.",
                    assetPath: code.InitializePath);
            }
            else if (hasBootstrapScript)
            {
                Add(results, CategoryCommon, "Startup Initialization", true,
                    "NativeSocialBootstrap component found in project assets. Ensure it is placed in your startup/bootstrap scene.",
                    null,
                    whatIsThis: "NativeSocialBootstrap automatically loads your AchievementTierMap and calls NativeSocial.Initialize at scene start.",
                    assetPath: bootstrapPath);
            }
            else
            {
                Add(results, CategoryCommon, "Startup Initialization", false,
                    null,
                    "No initialization found: NativeSocial.Initialize(...) must be called once at startup (in your main game manager or via NativeSocialBootstrap), or achievement calls silently no-op.",
                    "Generates NativeSocialBootstrap.cs linked to your AchievementTierMap asset.",
                    "Generate NativeSocialBootstrap.cs",
                    CreateBootstrapScriptAsset,
                    AuditSeverity.Warning,
                    whatIsThis: "NativeSocial requires a single Initialize() call before achievement progress can be reported.");
            }

            // 2. Mobile Player Authentication
            if (code.HasAuthenticate)
            {
                Add(results, CategoryCommon, "Mobile Player Authentication", true,
                    $"Player authentication detected in project code: '{code.AuthenticatePath}'.",
                    null,
                    whatIsThis: "NativeSocial.Authenticate(...) signs in with Google Play Games (Android) and Apple Game Center (iOS). Without authentication, mobile achievement progress is rejected.",
                    assetPath: code.AuthenticatePath);
            }
            else
            {
                string targetScript = code.HasInitialize ? code.InitializePath : (hasBootstrapScript ? bootstrapPath : null);
                string fixLabel = !string.IsNullOrEmpty(targetScript) ? $"Add Authenticate to {Path.GetFileName(targetScript)}" : null;
                Action fixAction = !string.IsNullOrEmpty(targetScript) ? () => AddAuthenticateToScript(targetScript) : (Action)null;

                Add(results, CategoryCommon, "Mobile Player Authentication", false,
                    null,
                    "No player authentication found: NativeSocial.Authenticate(...) must be called at startup on mobile (Android/iOS) so Game Center and Google Play Games can accept achievement updates.",
                    "Call NativeSocial.Authenticate(success => { ... }) at startup after NativeSocial.Initialize.",
                    fixLabel, fixAction,
                    AuditSeverity.Warning,
                    whatIsThis: "On iOS, Game Center rejects Social.ReportProgress with GKErrorNotAuthenticated until authenticated. On Android, Google Play Games requires sign-in before recording achievements.",
                    assetPath: targetScript);
            }

            // 3. Progress Reporting Calls
            if (code.HasReport)
            {
                Add(results, CategoryCommon, "Progress Reporting Calls", true,
                    $"NativeSocial.Report(...) call detected in project code: '{code.ReportPath}'.",
                    null,
                    whatIsThis: "Gameplay code dispatches achievement progress through NativeSocial.Report(...) without platform-specific code.",
                    assetPath: code.ReportPath);
            }
            else
            {
                Add(results, CategoryCommon, "Progress Reporting Calls", false,
                    null,
                    "No NativeSocial.Report(...) call detected in project code: achievements will not be updated as the player progresses.",
                    "Call NativeSocial.Report(locId, delta, current, total, completed) from your achievement/stat manager.",
                    null, null,
                    AuditSeverity.Info,
                    whatIsThis: "NativeSocial.Report routes achievement unlocks to the active platform (Steam, Android, or iOS).");
            }

            // 4. In-Game Achievements UI Button (Best Practice)
            if (code.HasShowAchievementsUI)
            {
                Add(results, CategoryCommon, "In-Game Achievements UI Button", true,
                    $"NativeSocial.ShowAchievementsUI() call detected in project code: '{code.ShowAchievementsUIPath}'.",
                    null,
                    whatIsThis: "Opening the platform's achievements overlay allows players to view their progress, percentage and unlocked trophies directly from your UI.",
                    assetPath: code.ShowAchievementsUIPath);
            }
            else
            {
                Add(results, CategoryCommon, "In-Game Achievements UI Button", false,
                    null,
                    "Best Practice: No call to NativeSocial.ShowAchievementsUI() detected. Adding a trophy button in your Settings/Options or Main Menu lets players view their Game Center / Google Play Games achievements on demand.",
                    "Add a trophy/achievements button in your UI calling NativeSocial.ShowAchievementsUI().",
                    null, null,
                    AuditSeverity.Info,
                    whatIsThis: "Apple Human Interface Guidelines and Google Play Games recommend providing an in-game entry point so players can inspect achievements anytime.");
            }

            // 5. Check AchievementTierMap asset
            var maps = FindAllAchievementTierMaps();
            if (maps.Count == 0)
            {
                Add(results, CategoryCommon, "Achievement Tier Map Asset", false,
                    null,
                    "No AchievementTierMap asset found: there is nowhere to keep this game's per-platform achievement IDs.",
                    "Creates an empty AchievementTierMap asset under Assets/Social.",
                    "Create Achievement Tier Map",
                    CreateAchievementTierMapAsset,
                    AuditSeverity.Warning,
                    whatIsThis: "AchievementTierMap holds all trophies and their corresponding platform IDs (Steam, Google Play, Apple Game Center).");
            }
            else
            {
                var map = maps[0];
                int total = map.Entries.Count;
                var mapPath = AssetDatabase.GetAssetPath(map);
                Add(results, CategoryCommon, "Achievement Tier Map Asset", total > 0,
                    $"Found '{mapPath}' with {total} configured entries.",
                    $"'{mapPath}' has 0 entries: no achievements will be reported.",
                    "Add achievement entries to your AchievementTierMap asset.",
                    "Select Map Asset", () => Selection.activeObject = map,
                    AuditSeverity.Warning,
                    whatIsThis: "Central asset containing all your trophies, points, and platform IDs.",
                    assetPath: mapPath);

                if (maps.Count > 1)
                {
                    results.Add(Result(CategoryCommon, "Multiple Achievement Tier Map assets", AuditSeverity.Info,
                        $"{maps.Count} AchievementTierMap assets found; NativeSocial.Initialize should be built from exactly one."));
                }
            }
        }

        internal static (bool Found, string ScriptPath) FindInitializeCallInProject()
        {
            var analysis = AnalyzeProjectCode();
            return (analysis.HasInitialize, analysis.InitializePath);
        }

        internal static void CreateBootstrapScriptAsset()
        {
            const string dir = "Assets/Scripts/Social";
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var path = Path.Combine(dir, "NativeSocialBootstrap.cs");
            if (File.Exists(path))
            {
                EditorUtility.DisplayDialog("Script Exists", $"A script already exists at {path}", "OK");
                return;
            }

            const string content = @"using UnityEngine;
using Wagenheimer.NativeSocial;

/// <summary>
/// Bootstrap component for NativeSocial.
/// Automatically binds to an AchievementTierMap asset and calls NativeSocial.Initialize at startup.
/// </summary>
public class NativeSocialBootstrap : MonoBehaviour
{
    [Tooltip(""The AchievementTierMap containing all trophy definitions and platform IDs. If left empty, will try loading from Resources 'Social/AchievementTierMap' or finding any map asset."")]
    [SerializeField] private AchievementTierMap tierMap;

    [Tooltip(""Whether to automatically authenticate with Google Play Games (Android) or Game Center (iOS) at startup."")]
    [SerializeField] private bool autoAuthenticateOnMobile = true;

    [Tooltip(""Whether to mark this GameObject as persistent across scene loads."")]
    [SerializeField] private bool dontDestroyOnLoad = true;

    private void Awake()
    {
        if (dontDestroyOnLoad)
            DontDestroyOnLoad(gameObject);

        if (tierMap == null)
        {
            tierMap = Resources.Load<AchievementTierMap>(""Social/AchievementTierMap"");
            if (tierMap == null)
            {
                var maps = Resources.FindObjectsOfTypeAll<AchievementTierMap>();
                if (maps != null && maps.Length > 0) tierMap = maps[0];
            }
        }

        if (tierMap != null)
        {
            NativeSocial.Initialize(
                androidMap: tierMap.BuildAndroidMap(),
                iosMap: tierMap.BuildIosMap(),
                steamMap: tierMap.BuildSteamMap()
            );
            Debug.Log($""[NativeSocial] Initialized from '{tierMap.name}' ({tierMap.Entries.Count} entries)."");
        }
        else
        {
            NativeSocial.Initialize();
            Debug.LogWarning(""[NativeSocial] Initialized with empty maps because no AchievementTierMap was found."");
        }

#if UNITY_ANDROID || UNITY_IOS
        if (autoAuthenticateOnMobile)
        {
            NativeSocial.Authenticate(success =>
            {
                Debug.Log($""[NativeSocial] Mobile player authentication: "" + (success ? ""Success"" : ""Failed""));
            });
        }
#endif
    }
}
";

            File.WriteAllText(path, content);
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Created", $"NativeSocialBootstrap.cs created at {path}", "OK");
        }

        internal static void AddBootstrapToCurrentScene()
        {
            var type = FindBootstrapType();
            if (type == null)
            {
                bool created = AssetDatabase.FindAssets("NativeSocialBootstrap t:MonoScript").Length == 0;
                if (created) CreateBootstrapScriptAsset();

                var message = created
                    ? "NativeSocialBootstrap.cs was just generated and Unity needs to recompile before it can be attached to a GameObject. Click 'Add Bootstrap to Scene' again in a few seconds, once compiling finishes."
                    : "NativeSocialBootstrap.cs exists but isn't compiled yet (still compiling, or it has a compile error — check the Console). Try again once Unity finishes compiling.";
                EditorUtility.DisplayDialog("Not ready yet", message, "OK");
                Debug.LogWarning("[NativeSocial] " + message);
                return;
            }

            var go = new GameObject("NativeSocialBootstrap");
            Undo.RegisterCreatedObjectUndo(go, "Create NativeSocialBootstrap");
            var comp = go.AddComponent(type);
            var maps = FindAllAchievementTierMaps();
            if (maps.Count > 0)
            {
                var so = new SerializedObject(comp);
                var prop = so.FindProperty("tierMap");
                if (prop != null)
                {
                    prop.objectReferenceValue = maps[0];
                    so.ApplyModifiedProperties();
                }
            }
            Selection.activeGameObject = go;
            Debug.Log("[NativeSocial] Created 'NativeSocialBootstrap' GameObject with the NativeSocialBootstrap component attached and linked to AchievementTierMap.");
        }

        private static Type FindBootstrapType() =>
            AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
                .FirstOrDefault(t => t.Name == "NativeSocialBootstrap" && typeof(MonoBehaviour).IsAssignableFrom(t));

        internal static void AddAuthenticateToScript(string scriptPath)
        {
            if (string.IsNullOrEmpty(scriptPath) || !File.Exists(scriptPath))
            {
                EditorUtility.DisplayDialog("File Not Found", $"Could not find file at '{scriptPath}'.", "OK");
                return;
            }

            try
            {
                string text = File.ReadAllText(scriptPath);
                if (text.Contains("NativeSocial.Authenticate"))
                {
                    EditorUtility.DisplayDialog("Already Present", $"NativeSocial.Authenticate is already called in '{scriptPath}'.", "OK");
                    return;
                }

                // Look for the end of the NativeSocial.Initialize call block
                int initIndex = text.IndexOf("NativeSocial.Initialize", StringComparison.Ordinal);
                if (initIndex >= 0)
                {
                    int semiColonIndex = text.IndexOf(';', initIndex);
                    if (semiColonIndex >= 0)
                    {
                        // Determine indent from the line of Initialize
                        int lineStart = text.LastIndexOf('\n', initIndex);
                        string indent = "            ";
                        if (lineStart >= 0)
                        {
                            int spaceCount = 0;
                            for (int i = lineStart + 1; i < initIndex && (text[i] == ' ' || text[i] == '\t'); i++)
                                spaceCount += (text[i] == '\t' ? 4 : 1);
                            indent = new string(' ', spaceCount > 0 ? spaceCount : 12);
                        }

                        string codeToInsert = "\n\n" +
                            indent + "#if UNITY_ANDROID || UNITY_IOS\n" +
                            indent + "NativeSocial.Authenticate(success =>\n" +
                            indent + "{\n" +
                            indent + "    Debug.Log($\"[NativeSocial] Mobile player authentication: {(success ? \"Success\" : \"Failed\")}\");\n" +
                            indent + "});\n" +
                            indent + "#endif";

                        text = text.Insert(semiColonIndex + 1, codeToInsert);
                        File.WriteAllText(scriptPath, text);
                        AssetDatabase.Refresh();
                        Debug.Log($"[NativeSocial] Added NativeSocial.Authenticate to '{scriptPath}'.");
                        EditorUtility.DisplayDialog("Authentication Added", $"Successfully added NativeSocial.Authenticate call to '{scriptPath}'.", "OK");
                        return;
                    }
                }

                // Fallback: Ping the file so the user can add it manually
                OpenAssetOrFile(scriptPath);
                EditorUtility.DisplayDialog("Manual Edit Needed",
                    $"Opened '{Path.GetFileName(scriptPath)}'. Please add:\n\n#if UNITY_ANDROID || UNITY_IOS\nNativeSocial.Authenticate(success => {{ ... }});\n#endif", "OK");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[NativeSocial] Failed to add Authenticate to script: {ex.Message}");
            }
        }

        #endregion

        #region Steam

        private static void AuditSteam(List<AuditResult> results)
        {
            bool steamFound = IsTypeAvailable("Steamworks.SteamUserStats") || IsPackageRegistered("com.rlabrecque.steamworks.net");
            bool steamDefine = HasDefine("WAGENHEIMER_NATIVESOCIAL_STEAM");

            Add(results, CategorySteam, "Steamworks.NET Plugin (Steam)", steamFound,
                "Steamworks.NET is installed.",
                "Steamworks.NET not installed (only required for Steam desktop builds).",
                whatIsThis: "Steamworks.NET enables Steam achievement and stat synchronization for desktop builds.");

            if (steamFound)
            {
                Add(results, CategorySteam, "Steam Scripting Define Symbol", steamDefine,
                    "WAGENHEIMER_NATIVESOCIAL_STEAM is active in the current build target.",
                    "Steamworks.NET is installed but WAGENHEIMER_NATIVESOCIAL_STEAM is not defined in Player Settings. (Note: if you use UnityBuildPipeline/PublisherProfile, it applies defines automatically during build).",
                    "Add the define to active build target's Scripting Define Symbols for local testing.",
                    "Add Define", () => SetDefine("WAGENHEIMER_NATIVESOCIAL_STEAM", true),
                    AuditSeverity.Info,
                    whatIsThis: "Compiler switch for Steam achievement calls. Can be added to local PlayerSettings or configured in PublisherProfile for automated builds.");
            }

            bool hasAppId = File.Exists("steam_appid.txt");
            Add(results, CategorySteam, "Steam AppID File (Local Testing)", hasAppId,
                "steam_appid.txt found in project root.",
                "steam_appid.txt not found in project root (only needed for local Editor/standalone testing with Steam client).",
                failSeverity: AuditSeverity.Info,
                whatIsThis: "steam_appid.txt tells the Steam client which game is running during local development outside of the Steam launcher.",
                assetPath: hasAppId ? "steam_appid.txt" : null);

            var maps = FindAllAchievementTierMaps();
            if (maps.Count > 0)
            {
                var map = maps[0];
                int total = map.Entries.Count;
                var mapPath = AssetDatabase.GetAssetPath(map);
                int missingSteam = map.Entries.Count(e => SteamNameMissing(map, e));
                Add(results, CategorySteam, "Steam Stat/Achievement Names", missingSteam == 0,
                    map.SteamDefaultUnlockMode == SteamUnlockMode.StatThreshold
                        ? $"All {total} achievement tiers have a SteamStat name (stat-threshold model)."
                        : $"All {total} achievement tiers have a Steam achievement name, and every progress achievement has its SteamStat.",
                    map.SteamDefaultUnlockMode == SteamUnlockMode.StatThreshold
                        ? $"{missingSteam} of {total} achievement tiers are missing a SteamStat name (the stat-threshold model unlocks every achievement from its stat)."
                        : $"{missingSteam} of {total} achievement tiers are missing a Steam name: a Steam achievement name, or a SteamStat on a progress achievement.",
                    "Configure the Steam achievement name (and the SteamStat for progress achievements) in your AchievementTierMap.",
                    "Select Map Asset", () => Selection.activeObject = map,
                    steamFound ? AuditSeverity.Warning : AuditSeverity.Info,
                    whatIsThis: "Steam achievements use the stat/achievement API names configured in Steamworks Partner site.",
                    assetPath: mapPath);

                var modelResult = Result(CategorySteam, "Steam Unlock Model", AuditSeverity.Info,
                    DescribeSteamModel(map),
                    whatIsThis: "How NativeSocial drives Steam achievements. 'Stat threshold' only writes the stat and relies on the Steamworks partner site to unlock each achievement from its stat threshold (the legacy Storm Tale 2 behavior). 'Explicit achievement' calls SetAchievement when a tier is completed.");
                modelResult.AssetPath = mapPath;
                results.Add(modelResult);
            }
        }

        /// <summary>
        /// Whether a tier lacks the Steam name its unlock model needs. Stat threshold: every tier needs a stat. Explicit achievement: a
        /// one-shot achievement only needs a name (achievement or stat), and only a progress achievement needs a stat to show progress.
        /// </summary>
        internal static bool SteamNameMissing(AchievementTierMap map, AchievementTierEntry e)
        {
            if (map.SteamDefaultUnlockMode == SteamUnlockMode.StatThreshold) return string.IsNullOrEmpty(e.SteamStat);
            if (string.IsNullOrEmpty(e.SteamAchievement) && string.IsNullOrEmpty(e.SteamStat)) return true;
            return e.IsIncremental && e.StepsToUnlock > 1 && string.IsNullOrEmpty(e.SteamStat);
        }

        /// <summary>Plain-language summary of the map's Steam unlock model, shown in the Setup Audit.</summary>
        private static string DescribeSteamModel(AchievementTierMap map)
        {
            if (map.SteamDefaultUnlockMode == SteamUnlockMode.StatThreshold)
            {
                int ignoredNames = map.Entries.Count(e => !string.IsNullOrEmpty(e.SteamAchievement));
                var ignored = ignoredNames > 0
                    ? $" ({ignoredNames} per-tier 'Steam achievement' name(s) are ignored in this mode.)"
                    : string.Empty;
                return "Stat threshold: the game writes the Steam stat" +
                       (map.SteamSetStatAbsolute ? " as an absolute counter" : " by accumulating deltas") +
                       " and never calls SetAchievement - configure each achievement on the Steamworks partner site to unlock when its stat reaches the tier value." + ignored;
            }

            int explicitNames = map.Entries.Count(e => !string.IsNullOrEmpty(e.SteamAchievement));
            return "Explicit achievement: on completion the game calls SetAchievement with each tier's 'Steam achievement' name " +
                   $"({explicitNames} set; the stat name is used for the rest).";
        }

        #endregion

        #region Android

        private static void AuditAndroid(List<AuditResult> results)
        {
            string gpgsVersion = GpgsInstaller.GetInstalledVersion();
            bool gpgsPackageInstalled = !string.IsNullOrEmpty(gpgsVersion);
            bool gpgsLoose = GpgsInstaller.FindLoosePluginRoots().Count > 0;
            bool gpgsEditorType = IsTypeAvailable("GooglePlayGames.Editor.GPGSProjectSettings");
            bool gpgsRuntimeType = IsTypeAvailable("GooglePlayGames.PlayGamesPlatform");
            bool gpgsFound = gpgsPackageInstalled || gpgsLoose || gpgsEditorType || gpgsRuntimeType;

            Add(results, CategoryAndroid, "Google Play Games Plugin (Android)", gpgsFound,
                gpgsPackageInstalled
                    ? $"Google Play Games is installed via Git as UPM package com.google.play.games v{gpgsVersion}."
                    : (gpgsLoose ? "PlayGamesPlatform detected in project (loose Assets/ import — consider migrating to UPM)." : "Google Play Games plugin detected."),
                "Google Play Games plugin not detected: Android achievements/leaderboards will silently no-op.",
                $"Installs Google's official plugin v{GpgsInstaller.PackageVersion} from its git repository as a UPM package.",
                "Install via Package Manager", () => GpgsInstaller.Install(),
                MapTargets(AchievementPlatforms.Android) ? AuditSeverity.Warning : AuditSeverity.Info,
                whatIsThis: "Google's SDK for reporting achievements and leaderboards on Android. NativeSocial talks to it automatically once installed.");

            bool gpgsDefine = gpgsPackageInstalled || HasDefine("WAGENHEIMER_NATIVESOCIAL_GPGS");
            if (gpgsFound)
            {
                Add(results, CategoryAndroid, "GPGS Scripting Define Symbol", gpgsDefine,
                    gpgsPackageInstalled
                        ? "WAGENHEIMER_NATIVESOCIAL_GPGS is active automatically via com.google.play.games UPM versionDefine."
                        : "WAGENHEIMER_NATIVESOCIAL_GPGS is active in Scripting Define Symbols.",
                    "Google Play Games plugin found as loose files but WAGENHEIMER_NATIVESOCIAL_GPGS is not defined in Player Settings.",
                    "Add WAGENHEIMER_NATIVESOCIAL_GPGS to Scripting Define Symbols or reinstall as UPM package.",
                    "Add Define", () => SetDefine("WAGENHEIMER_NATIVESOCIAL_GPGS", true),
                    AuditSeverity.Warning,
                    whatIsThis: "WAGENHEIMER_NATIVESOCIAL_GPGS enables the GPGS integration inside NativeSocial.");
            }

            if (gpgsFound)
            {
                AuditGpgsApplicationId(results);
                AuditGpgsAdvanced(results);
            }

            AuditExternalDependencyManager(results);
            AuditEdm4uLeftovers(results);

            var maps = FindAllAchievementTierMaps();
            if (maps.Count > 0)
            {
                var map = maps[0];
                int total = map.Entries.Count;
                var mapPath = AssetDatabase.GetAssetPath(map);
                int missingGoogle = map.CountMissingGooglePlay();
                Add(results, CategoryAndroid, "Google Play Achievement IDs", missingGoogle == 0,
                    $"All {total} achievement tiers have a Google Play ID assigned.",
                    $"{missingGoogle} of {total} achievement tiers are missing a Google Play ID.",
                    StoreIdHint(map, "Create achievements in Google Play Console (Play Console > Grow > Play Games Services > Achievements), then paste the alphanumeric IDs into the map asset."),
                    "Select Map Asset", () => Selection.activeObject = map,
                    gpgsFound ? AuditSeverity.Warning : AuditSeverity.Info,
                    whatIsThis: "Each achievement must have its Google Play Console ID configured in your AchievementTierMap so it can unlock on Android.",
                    assetPath: mapPath);

                AuditPlayQuality(results, map, mapPath);
            }

            AuditSavedGames(results);

            var code = AnalyzeProjectCode();
            Add(results, CategoryAndroid, "Google Play Games Player Sign-In", code.HasAuthenticate,
                $"Sign-in detected in project code: '{code.AuthenticatePath}'.",
                "No authentication call found: NativeSocial.Authenticate(...) must be called at startup so Google Play Games accepts achievement reports.",
                "Call NativeSocial.Authenticate(success => { ... }) at startup after NativeSocial.Initialize.",
                !string.IsNullOrEmpty(code.InitializePath) ? $"Add Authenticate to {Path.GetFileName(code.InitializePath)}" : null,
                !string.IsNullOrEmpty(code.InitializePath) ? () => AddAuthenticateToScript(code.InitializePath) : (Action)null,
                AuditSeverity.Warning,
                whatIsThis: "Google Play Games ignores or fails achievement reporting if the local user is not signed in.",
                assetPath: code.AuthenticatePath ?? code.InitializePath);

            AuditGameStats(results);
        }

        /// <summary>Google Play quality guidelines that the Play Console does not warn about until Google measures them.</summary>
        private static void AuditPlayQuality(List<AuditResult> results, AchievementTierMap map, string mapPath)
        {
            if (!map.Targets(AchievementPlatforms.Android)) return;

            int total = map.Entries.Count;
            Add(results, CategoryAndroid, "Google Play quality: number of achievements", total >= AchievementTierMap.PlayMinAchievements,
                $"{total} achievements (minimum {AchievementTierMap.PlayMinAchievements}, 40 or more recommended).",
                $"Only {total} achievements; Google Play asks for at least {AchievementTierMap.PlayMinAchievements} (40 or more recommended).",
                "Add achievements to the tier map and import them in Play Console.",
                "Select Map Asset", () => Selection.activeObject = map, AuditSeverity.Warning,
                whatIsThis: "Part of Google Play Games quality guidelines (Level Up).", assetPath: mapPath);

            int firstHour = map.CountFirstHour();
            Add(results, CategoryAndroid, "Google Play quality: achievements in the first hour", firstHour >= AchievementTierMap.PlayMinFirstHourAchievements,
                $"{firstHour} achievements are marked as reachable in the first hour.",
                $"{firstHour} achievements marked as reachable in the first hour; Google Play asks for at least {AchievementTierMap.PlayMinFirstHourAchievements}.",
                "Play the first hour, then tick 'First Hour' on the achievements a new player reliably earns. If there are fewer than 4, add early ones to the game design.",
                "Select Map Asset", () => Selection.activeObject = map, AuditSeverity.Warning,
                whatIsThis: "Required for Play Games Quests. The Play Console column 'Unlockable within 1 hour' is computed by Google from player data; it cannot be ticked there.", assetPath: mapPath);
        }

        /// <summary>The "Saved games" switch lives in the Play Console, so only the project side can be detected.</summary>
        private static void AuditSavedGames(List<AuditResult> results)
        {
            var manifest = ReadProjectFile("Packages/manifest.json");
            bool cloudSave = manifest != null &&
                             (manifest.Contains("\"com.wagenheimer.cloudsave\"") || manifest.Contains("\"com.unity.services.cloudsave\""));

            Add(results, CategoryAndroid, "Google Play quality: cloud save", cloudSave,
                "A cloud save package is installed. Check on a second device that progress really comes back.",
                "No cloud save package found: players lose progress when they change device, and Google Play quality guidelines ask for it.",
                "Add com.wagenheimer.cloudsave (https://github.com/wagenheimer/UnityCloudSave). If you use Play Games Snapshots instead, also enable 'Saved games' in Play Games Services > Configuration.",
                failSeverity: AuditSeverity.Info,
                whatIsThis: "Turning on 'Saved games' in Play Console does nothing by itself: the game has to save and load the data.");
        }

        #endregion

        #region iOS

        private const string GpgsAppIdPattern = "com\\.google\\.android\\.gms\\.games\\.APP_ID\"\\s+android:value=\"([^\"]*)\"";

        /// <summary>
        /// The Play Games application id lives in the manifest generated by the plugin's Android setup. Left empty (only the escape prefix is written), sign-in
        /// fails on the device with no clear message, so this is checked before building.
        /// </summary>
        private static void AuditGpgsApplicationId(List<AuditResult> results)
        {
            var appId = ReadGpgsManifestAppId(out var guid);
            var digits = appId == null ? 0 : appId.Length;
            Add(results, CategoryAndroid, "Google Play Games Application ID", digits >= 8,
                $"The Play Games application id is set in {guid}.",
                guid == null
                    ? "The plugin's Android setup was never run: there is no GooglePlayGamesManifest.androidlib, so the build has no application id and Google sign-in will fail."
                    : $"The application id in {guid} is empty or invalid. Google sign-in will fail on the device.",
                "Open Tools > Wagenheimer > Native Social > Set Google Play Games Application ID (works from any build target; Google's own \"Android setup\" window is greyed out unless the active build target is Android).",
                "Set Application ID...", GpgsAppIdSetup.OpenWindow,
                AuditSeverity.Fail,
                whatIsThis: "Android's Google Play Games SDK needs your game's application id (a 12-digit project number) in the manifest to talk to Play Games Services. It is written by the plugin's Android setup window.");
        }

        #region Google Play Games - deeper checks

        private const string GpgsSettingsFile = "ProjectSettings/GooglePlayGameSettings.txt";

        /// <summary>The application id written in the generated Play Games manifest, or null (also returns the manifest path, or null when there is none).</summary>
        private static string ReadGpgsManifestAppId(out string manifestPath)
        {
            manifestPath = FindGpgsManifestPath();
            if (manifestPath == null) return null;

            var match = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(manifestPath), GpgsAppIdPattern);
            if (!match.Success) return null;

            // The plugin writes a backslash-u-0-0-3 escape followed by the id (it keeps Android from reading the number as an int); only the id after it matters.
            var value = System.Text.RegularExpressions.Regex.Replace(match.Groups[1].Value, @"^\\u003", string.Empty);
            var digits = new string(value.Where(char.IsDigit).ToArray());
            return digits.Length >= 8 ? digits : null;
        }

        /// <summary>
        /// The plugin's generated manifest. It is found on disk: Unity treats a folder named *.androidlib as one opaque library and does NOT index the files
        /// inside it, so AssetDatabase.FindAssets never sees AndroidManifest.xml (that made this check report "never run" right after a successful setup).
        /// </summary>
        private static string FindGpgsManifestPath()
        {
            try
            {
                var root = Path.Combine(Directory.GetCurrentDirectory(), "Assets");
                foreach (var folder in Directory.GetDirectories(root, "GooglePlayGamesManifest.androidlib", SearchOption.AllDirectories))
                {
                    var file = Path.Combine(folder, "AndroidManifest.xml");
                    if (File.Exists(file))
                        return file.Substring(Directory.GetCurrentDirectory().Length + 1).Replace('\\', '/');
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            return null;
        }

        /// <summary>Reads "key=value" lines of the plugin's own settings file (ProjectSettings/GooglePlayGameSettings.txt).</summary>
        private static string ReadGpgsSetting(string key)
        {
            if (!File.Exists(GpgsSettingsFile)) return null;

            foreach (var line in File.ReadAllLines(GpgsSettingsFile))
            {
                var separator = line.IndexOf('=');
                if (separator > 0 && line.Substring(0, separator).Trim() == key)
                    return line.Substring(separator + 1).Trim();
            }

            return null;
        }

        /// <summary>
        /// Deeper Android checks. The plugin cannot tell you most of these; each one maps to a way sign-in or unlocking fails on a device while
        /// everything "looks fine" in the Editor.
        /// </summary>
        private static void AuditGpgsAdvanced(List<AuditResult> results)
        {
            var manifestAppId = ReadGpgsManifestAppId(out var manifestPath);
            var googleIds = FindAllAchievementTierMaps()
                .SelectMany(m => m.Entries)
                .Select(e => e.GooglePlayId)
                .Where(id => !string.IsNullOrEmpty(id))
                .ToList();

            AuditGoogleIdsConsistency(results, googleIds, manifestAppId);
            AuditGpgsPluginSetup(results, manifestAppId, manifestPath);
            AuditAndroidSigning(results);
            AuditSigningFingerprint(results);
            AuditAndroidShrinking(results);
        }

        /// <summary>The ids copied from Play Console must be well formed, unique and belong to the same Play Games app as the manifest application id.</summary>
        private static void AuditGoogleIdsConsistency(List<AuditResult> results, List<string> googleIds, string manifestAppId)
        {
            if (googleIds.Count == 0) return;

            var decoded = googleIds.Select(GpgsAppIdSetup.DecodeAppId).ToList();
            var malformed = googleIds.Where((id, i) => decoded[i] == null).Take(3).ToList();
            var duplicates = googleIds.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).Take(3).ToList();
            var apps = decoded.Where(d => d != null).Distinct().ToList();

            var problems = new List<string>();
            if (malformed.Count > 0) problems.Add($"{malformed.Count}+ id(s) are not valid Play Games ids (e.g. '{malformed[0]}'): likely a typo or a copy of something else");
            if (duplicates.Count > 0) problems.Add($"duplicated id(s): {string.Join(", ", duplicates)}");
            if (apps.Count > 1) problems.Add($"the ids come from {apps.Count} different Play Games apps ({string.Join(", ", apps)}): some were copied from another game");

            Add(results, CategoryAndroid, "Google Play achievement ids are well formed and unique", problems.Count == 0,
                $"{googleIds.Count} ids, all valid and unique, all from Play Games app {apps.FirstOrDefault()}.",
                string.Join("; ", problems) + ".",
                "Re-copy the ids from Play Console (Play Games Services > Achievements) into the AchievementTierMap.",
                whatIsThis: "Play Console gives every achievement a long id. A typo, a duplicate or an id from another game makes that achievement fail to unlock, with no error in the game.");

            if (apps.Count == 1 && manifestAppId != null)
            {
                Add(results, CategoryAndroid, "Achievement ids match the manifest application id", apps[0] == manifestAppId,
                    $"Both point to Play Games app {manifestAppId}.",
                    $"The achievement ids belong to Play Games app {apps[0]}, but the manifest application id is {manifestAppId}: sign-in works for one app while unlocks target another, so nothing unlocks.",
                    "Set the application id to the one in your achievement ids (Tools > Wagenheimer > Native Social > Set Google Play Games Application ID).",
                    "Set Application ID...", GpgsAppIdSetup.OpenWindow,
                    whatIsThis: "The application id in the manifest and the ids inside every achievement id must be the same Play Games project.");
            }
        }

        /// <summary>The plugin's own settings must record the application id the manifest uses, and come from the installed plugin version.</summary>
        private static void AuditGpgsPluginSetup(List<AuditResult> results, string manifestAppId, string manifestPath)
        {
            var storedAppId = ReadGpgsSetting("proj.AppId");
            var storedVersion = ReadGpgsSetting("proj.pluginVersion");
            var installed = GpgsInstaller.GetInstalledVersion();

            var complete = !string.IsNullOrEmpty(storedAppId) && storedAppId == manifestAppId;
            Add(results, CategoryAndroid, "Play Games Android setup was completed", complete,
                $"The plugin's settings record application id {storedAppId}, the same as the manifest.",
                string.IsNullOrEmpty(storedAppId)
                    ? $"{GpgsSettingsFile} has no application id: the plugin's Android setup was never run in this project, so its manifest is incomplete."
                    : $"The plugin's settings say {storedAppId} but the manifest has {manifestAppId ?? "none"}: regenerate the manifest.",
                "Run the setup again from Tools > Wagenheimer > Native Social > Set Google Play Games Application ID.",
                "Set Application ID...", GpgsAppIdSetup.OpenWindow,
                whatIsThis: "Google's plugin keeps what you configured in ProjectSettings/GooglePlayGameSettings.txt and generates the Android manifest from it.");

            if (!string.IsNullOrEmpty(installed) && !string.IsNullOrEmpty(storedVersion))
            {
                Add(results, CategoryAndroid, "Play Games setup was made with the installed plugin version", installed == storedVersion,
                    $"Setup and plugin are both v{installed}.",
                    $"The setup was made with plugin v{storedVersion} but v{installed} is installed; the generated manifest may be outdated.",
                    "Run the Application ID step again so the manifest is regenerated by the installed version.",
                    "Set Application ID...", GpgsAppIdSetup.OpenWindow, AuditSeverity.Info,
                    whatIsThis: "The plugin regenerates its Android manifest only when you run its setup; updating the package alone does not.");
            }

            // Cloud Save (Unity Authentication link) needs a server auth code, which only a Web OAuth client of the same project can issue.
            var webClientId = GpgsAppIdSetup.ReadWebClientId();
            var webClientProblem = GpgsResourcesXml.ValidateWebClientId(webClientId, manifestAppId);
            var hasWebClientId = !string.IsNullOrWhiteSpace(webClientId);

            Add(results, CategoryAndroid, "Web client ID for server auth codes (Cloud Save)", hasWebClientId && webClientProblem == null,
                $"Web client {webClientId} is configured and belongs to Play Games app {manifestAppId}.",
                hasWebClientId
                    ? webClientProblem
                    : "No Web client ID. Sign-in and achievements do not need it; Cloud Save does, because the Unity Authentication link requires a server auth code.",
                "Google Cloud > APIs & Services > Credentials: open (or create) the OAuth client of type \"Web application\" in the same Cloud project as the Play Games app and paste its full Client ID (123456789012-abcdefghijklm.apps.googleusercontent.com).",
                "Set Web Client ID...", GpgsAppIdSetup.OpenWindow,
                hasWebClientId ? AuditSeverity.Warning : AuditSeverity.Info,
                whatIsThis: "The server auth code is issued by a Web OAuth client of the same project. It is not the numeric application id in the manifest, and it does not affect achievements or sign-in.");
        }

        /// <summary>
        /// Google deprecated the Git distribution of EDM4U in favour of the official Unity package
        /// (<c>com.unity.external-dependency-manager</c>, 2.1+). The Git URL keeps working, so this is a warning, never a failure:
        /// the Google Play packages still declare the old <c>com.google.external-dependency-manager</c> id, and replacing it
        /// without checking that they resolve would break the Android build.
        /// </summary>
        private static void AuditExternalDependencyManager(List<AuditResult> results)
        {
            var manifest = ReadProjectFile("Packages/manifest.json");

            var hasOfficial = manifest != null && manifest.Contains("\"com.unity.external-dependency-manager\"");
            var hasLegacy = manifest != null && manifest.Contains("\"com.google.external-dependency-manager\"");
            var usesDeprecatedGit = hasLegacy && manifest.Contains("unity-jar-resolver");

            if (hasOfficial)
            {
                Add(results, CategoryAndroid, "External Dependency Manager (EDM4U)", true,
                    "Using the official Unity package com.unity.external-dependency-manager.",
                    string.Empty,
                    whatIsThis: "EDM4U resolves the Android AAR/POM and iOS CocoaPods dependencies of the Google Play packages. Unity now ships it as an official package.");
                return;
            }

            Add(results, CategoryAndroid, "External Dependency Manager (EDM4U)", false,
                string.Empty,
                usesDeprecatedGit
                    ? "EDM4U is installed from the deprecated Git URL (github.com/googlesamples/unity-jar-resolver). Unity and Google now ship it as the official package com.unity.external-dependency-manager 2.1+."
                    : hasLegacy
                        ? "EDM4U is installed but not as the official Unity package (com.unity.external-dependency-manager)."
                        : "EDM4U is not installed. Only the Google Play packages need it; installing the Play Games plugin adds it through Package Manager.",
                "Read the official package manual before switching. The Google Play packages still declare the old com.google.external-dependency-manager id, so confirm they resolve after the change (otherwise the Android build loses its AAR resolution).",
                "Open official docs", () => Application.OpenURL("https://docs.unity3d.com/Packages/com.unity.external-dependency-manager@2.1/manual/index.html"),
                usesDeprecatedGit ? AuditSeverity.Warning : AuditSeverity.Info,
                whatIsThis: "The dependency resolver used by Google's Unity plugins. The Git distribution is deprecated, but the warning does not affect achievements or sign-in by itself.");
        }

        private static string ReadProjectFile(string path)
        {
            try
            {
                return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Legacy EDM4U imports live under Assets/ (MobileDependencyResolver for the older .unitypackage, ExternalDependencyManager for
        /// the newer one). The UPM migration removes their assemblies but not always the folders, and Unity's Package Manager never deletes
        /// files that a .unitypackage imported. The Trash button is only offered when the folder cannot be the real install.
        /// </summary>
        private static void AuditEdm4uLeftovers(List<AuditResult> results)
        {
            var legacyRoots = new[] { "Assets/MobileDependencyResolver", "Assets/ExternalDependencyManager" };
            var upmInstalled = IsEdm4uUpmInstalled();

            foreach (var root in legacyRoots)
            {
                if (!AssetDatabase.IsValidFolder(root)) continue;

                string[] files;
                try
                {
                    files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
                }
                catch
                {
                    files = Array.Empty<string>();
                }

                // Debug symbols and .meta files are what a migration leaves behind; anything else can still be a working resolver.
                var hasResolverFiles = files.Any(file =>
                    !file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) &&
                    !file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase));

                if (!hasResolverFiles)
                {
                    Add(results, CategoryAndroid, "EDM4U legacy folder leftover", false,
                        string.Empty,
                        $"{root} is left over from the old .unitypackage: only debug symbols and .meta files remain. Unity's Package Manager migration never cleans Assets/ folders.",
                        "Nothing else uses this folder; the resolver comes from the UPM package. Moving it to the Trash is safe.",
                        "Move to Trash", () => AssetDatabase.MoveAssetToTrash(root),
                        AuditSeverity.Warning,
                        whatIsThis: "Files imported by a .unitypackage are project assets, not packages, so a package migration cannot remove them.");
                }
                else if (upmInstalled)
                {
                    Add(results, CategoryAndroid, "EDM4U duplicated under Assets/", false,
                        string.Empty,
                        $"{root} contains a legacy EDM4U install while the UPM package is also installed, which defines the resolver twice (duplicate types / Version Handler conflicts).",
                        "Keep the UPM package and move the Assets/ copy to the Trash.",
                        "Move to Trash", () => AssetDatabase.MoveAssetToTrash(root),
                        AuditSeverity.Fail,
                        whatIsThis: "The resolver must exist once. Two copies fight over the same Google.JarResolver assemblies and dependency files.");
                }
                else
                {
                    Add(results, CategoryAndroid, "EDM4U legacy install (Assets/)", false,
                        string.Empty,
                        $"{root} contains a legacy EDM4U install. It works, but Google deprecated this distribution and the Package Manager cannot update it.",
                        "Install com.unity.external-dependency-manager (or the Git package your Google plugins require) before deleting this folder, or the Android/iOS resolver disappears.",
                        "Open official docs", () => Application.OpenURL("https://docs.unity3d.com/Packages/com.unity.external-dependency-manager@2.1/manual/index.html"),
                        AuditSeverity.Info,
                        whatIsThis: "Old .unitypackage installs of EDM4U are not managed by the Package Manager, so they do not receive updates or deprecation notices.");
                }
            }
        }

        private static bool IsEdm4uUpmInstalled()
        {
            try
            {
                return UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                    .Any(package => package.name == "com.google.external-dependency-manager"
                                 || package.name == "com.unity.external-dependency-manager");
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Google only accepts a sign-in from a build signed with a key whose SHA-1 is registered under Play Games Services &gt; Credentials.
        /// A build signed with Unity's debug keystore fails with DeveloperError unless that debug SHA-1 was registered too.
        /// </summary>
        private static void AuditAndroidSigning(List<AuditResult> results)
        {
            var custom = PlayerSettings.Android.useCustomKeystore;
            Add(results, CategoryAndroid, "Android builds are signed with your own keystore", custom,
                $"Custom keystore in use ({Path.GetFileName(PlayerSettings.Android.keystoreName)}). Make sure its SHA-1, and the Play app-signing SHA-1, are registered under Play Games Services > Credentials.",
                "Builds are signed with Unity's debug keystore. Google Play Games rejects the sign-in (DeveloperError) unless that debug key's SHA-1 is registered in Play Console.",
                "Sign release builds with your upload keystore, or register the debug keystore SHA-1 (keytool -list -v -keystore ~/.android/debug.keystore) as a Play Games credential.",
                failSeverity: AuditSeverity.Warning,
                whatIsThis: "Play Games identifies your app by package name + the SHA-1 of the signing key. A key that is not registered cannot sign in, even with a perfect application id.");
        }

        /// <summary>Shows the fingerprint to register, read from the keystore Player Settings signs with.</summary>
        private static void AuditSigningFingerprint(List<AuditResult> results)
        {
            var signing = AndroidSigningInfo.Read();
            Add(results, CategoryAndroid, "Signing key SHA-1 (register it in Play Console)", false, string.Empty,
                signing.HasFingerprint
                    ? $"{signing.Description}: SHA-1 {signing.Sha1}. Register this exact fingerprint under Play Games Services > Credentials (an Android OAuth client for your package name), or sign-in fails with DeveloperError."
                    : $"Could not read the fingerprint of the {signing.Description}: {signing.Error}.",
                "Play Console > Play Games Services > Configuration > Credentials > Add credential > Android, with this package name and SHA-1. Builds made by an external pipeline may use another key: use the SHA-1 of THAT key too.",
                signing.HasFingerprint ? "Copy SHA-1" : null,
                signing.HasFingerprint ? () => GUIUtility.systemCopyBuffer = signing.Sha1 : (Action)null,
                AuditSeverity.Info,
                whatIsThis: "The fingerprint that identifies the key your Android build is signed with. Google compares it with the ones you registered before letting the game sign in.");
        }

        private static void AuditAndroidShrinking(List<AuditResult> results)
        {
            var shrinking = PlayerSettings.Android.minifyRelease || PlayerSettings.Android.minifyDebug;
            Add(results, CategoryAndroid, "Code shrinking does not break the Play Games bridge", !shrinking,
                "Code shrinking (R8) is off, so the Play Games classes are kept.",
                "Code shrinking (minify) is on. The Play Games bridge (com.google.games.bridge, com.google.android.gms.games) must be kept by a proguard rule or sign-in can fail only in the shrunk build.",
                "If sign-in works in a non-minified build but not here, add keep rules for com.google.games.bridge.** and com.google.android.gms.games.** to the project's proguard-user.txt.",
                failSeverity: AuditSeverity.Info,
                whatIsThis: "R8 removes code it thinks is unused; the Unity plugin reaches the Play Games SDK through Java reflection-like calls.");
        }

        #endregion

        #region Game Center - deeper checks

        /// <summary>Apple achievement identifiers are plain strings and are case sensitive; a duplicate or an empty one never unlocks.</summary>
        private static void AuditAppleAchievementIds(List<AuditResult> results)
        {
            var appleIds = FindAllAchievementTierMaps()
                .SelectMany(m => m.Entries)
                .Select(e => e.AppleId)
                .Where(id => !string.IsNullOrEmpty(id))
                .ToList();
            if (appleIds.Count == 0) return;

            var duplicates = appleIds.GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).Take(3).ToList();
            var padded = appleIds.Where(id => id != id.Trim()).Take(3).ToList();
            var problems = new List<string>();
            if (duplicates.Count > 0) problems.Add($"duplicated id(s): {string.Join(", ", duplicates)}");
            if (padded.Count > 0) problems.Add($"id(s) with leading/trailing spaces: {string.Join(", ", padded.Select(p => "'" + p + "'"))}");

            var guidLike = appleIds.Count(id => Guid.TryParse(id, out _));
            if (guidLike == appleIds.Count)
            {
                Add(results, CategoryIOS, "Game Center achievement ids are the in-game identifiers (not App Store Connect resource ids)", false, string.Empty,
                    $"All {appleIds.Count} Apple ids are UUIDs. Game Center reports progress by the achievement's \"Achievement ID\" (its vendor identifier, e.g. Trophy1_1), not by App Store Connect's internal UUID. If these came from a sync, they may be the internal ids and iOS achievements would not unlock.",
                    "In App Store Connect > Game Center > Achievements, open one achievement and compare its Achievement ID with the value in the map; they must be identical (case sensitive). If App Store Connect shows the UUID as the Achievement ID, this is fine.",
                    failSeverity: AuditSeverity.Warning,
                    whatIsThis: "Apple has two identifiers per achievement: an internal UUID used by the App Store Connect API and the Achievement ID you type, which is the only one the game can report with.");
            }

            Add(results, CategoryIOS, "Game Center achievement ids are unique and clean", problems.Count == 0,
                $"{appleIds.Count} ids, all unique.",
                string.Join("; ", problems) + ".",
                "Fix the ids in the AchievementTierMap to match App Store Connect exactly (case sensitive).",
                whatIsThis: "Game Center matches achievements by the identifier you typed in App Store Connect. Any difference means the achievement never unlocks.");

            var generic = appleIds.Where(LooksLikeGenericAppleId).ToList();
            Add(results, CategoryIOS, "Game Center achievement ids carry a game prefix", generic.Count == 0,
                "Every Apple id has a game-specific prefix, so it cannot collide with another app of the account.",
                $"{generic.Count} of {appleIds.Count} Apple ids have no game prefix (e.g. '{generic.FirstOrDefault()}'). Apple wants an Achievement ID unique across ALL apps of the account: if another game already uses it, App Store Connect refuses it (VENDOR_IDENTIFIER_DUPLICATE) and the achievement is never created.",
                "Before the first Game Center push, set a game prefix in AppDeployHub (Game Center page > 'Prefixo dos Achievement IDs', or the set_game_center_id_prefix MCP tool, e.g. 'mygame.') and pull the ids again. Achievements already live keep their id.",
                failSeverity: AuditSeverity.Info,
                whatIsThis: "Unlike Google Play, whose achievement ids are generated per game, Game Center uses the Achievement ID you choose, and it must be unique in the whole developer account.");
        }

        /// <summary>
        /// An Apple id with no game-specific part ("Trophy1_1"): no period once the group prefix "grp." is removed. A prefixed id
        /// ("santas.Trophy1_1") or a reverse-DNS one ("com.studio.game.first_win") is taken as specific to the game.
        /// </summary>
        internal static bool LooksLikeGenericAppleId(string appleId)
        {
            var id = appleId.Trim();
            if (id.StartsWith("grp.", StringComparison.OrdinalIgnoreCase)) id = id.Substring(4);
            return id.Length > 0 && id.IndexOf('.') < 0 && !Guid.TryParse(id, out _);
        }

        #endregion

        private static void AuditIOS(List<AuditResult> results)
        {
            AuditAppleAchievementIds(results);

            bool isIosTarget = EditorUserBuildSettings.activeBuildTarget == BuildTarget.iOS;
            Add(results, CategoryIOS, "Apple Game Center Support", true,
                isIosTarget ? "Active build target is iOS." : "Game Center is built directly into Unity iOS support.",
                null,
                whatIsThis: "Apple Game Center requires no third-party package; it is built into Unity's iOS runtime.");

            var maps = FindAllAchievementTierMaps();
            if (maps.Count > 0)
            {
                var map = maps[0];
                int total = map.Entries.Count;
                var mapPath = AssetDatabase.GetAssetPath(map);
                int missingApple = map.CountMissingApple();
                Add(results, CategoryIOS, "Apple Game Center Achievement IDs", missingApple == 0,
                    $"All {total} achievement tiers have an Apple Game Center ID assigned.",
                    $"{missingApple} of {total} achievement tiers are missing an Apple Game Center ID.",
                    StoreIdHint(map, "Create achievements in App Store Connect (Features > Game Center > Achievements) and paste their IDs into the map asset."),
                    "Select Map Asset", () => Selection.activeObject = map,
                    AuditSeverity.Info,
                    whatIsThis: "Each achievement must have its App Store Connect ID configured in your AchievementTierMap to unlock on iOS.",
                    assetPath: mapPath);
            }

            var code = AnalyzeProjectCode();
            Add(results, CategoryIOS, "Game Center Player Authentication", code.HasAuthenticate,
                $"Authentication detected in project code: '{code.AuthenticatePath}'.",
                "No authentication call found: NativeSocial.Authenticate(...) must be called at startup so Game Center accepts achievement updates and unlocks.",
                "Call NativeSocial.Authenticate(success => { ... }) at startup after NativeSocial.Initialize.",
                !string.IsNullOrEmpty(code.InitializePath) ? $"Add Authenticate to {Path.GetFileName(code.InitializePath)}" : null,
                !string.IsNullOrEmpty(code.InitializePath) ? () => AddAuthenticateToScript(code.InitializePath) : (Action)null,
                AuditSeverity.Warning,
                whatIsThis: "On iOS, calling Social.ReportProgress without authenticating first fails with GKErrorNotAuthenticated, leaving achievements locked at 0%.",
                assetPath: code.AuthenticatePath ?? code.InitializePath);

            Add(results, CategoryIOS, "Game Center In-Game Achievements Button", code.HasShowAchievementsUI,
                $"NativeSocial.ShowAchievementsUI() detected in project code: '{code.ShowAchievementsUIPath}'.",
                "Best Practice: No call to NativeSocial.ShowAchievementsUI() detected. Apple HIG recommends placing a Game Center achievements button in your Settings/Options or Main Menu so players can view their achievements and progress directly.",
                "Add a trophy/achievements button in your UI calling NativeSocial.ShowAchievementsUI().",
                null, null,
                AuditSeverity.Info,
                whatIsThis: "ShowAchievementsUI() opens the native iOS Game Center modal overlay, showing all unlocked and locked achievements with progress bars.",
                assetPath: code.ShowAchievementsUIPath);

            AuditGameCenterCapability(results);
            AuditGameCenterMacSigning(results);
        }

        #endregion

        #region Helpers

        public static void OpenAssetOrFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return;

            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (obj != null)
            {
                AssetDatabase.OpenAsset(obj);
                EditorGUIUtility.PingObject(obj);
                return;
            }

            if (File.Exists(path))
            {
                UnityEditorInternal.InternalEditorUtility.OpenFileAtLineExternal(path, 1);
            }
        }

        internal static List<AchievementTierMap> FindAllAchievementTierMaps() =>
            AssetDatabase.FindAssets("t:AchievementTierMap")
                .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
                .Where(p => !p.StartsWith("Packages/com.wagenheimer.nativesocial/Tests", StringComparison.OrdinalIgnoreCase))
                .Select(p => AssetDatabase.LoadAssetAtPath<AchievementTierMap>(p))
                .Where(m => m != null)
                .OrderByDescending(m => AssetDatabase.GetAssetPath(m).StartsWith("Assets/Resources", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(m => AssetDatabase.GetAssetPath(m).StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                .ToList();

        /// <summary>Whether the project's achievement map ships on <paramref name="platform"/>; true when there is no map yet.</summary>
        private static bool MapTargets(AchievementPlatforms platform)
        {
            var maps = FindAllAchievementTierMaps();
            return maps.Count == 0 || maps[0].Targets(platform);
        }

        /// <summary>How to fill the store IDs: with AppDeployHub it is Send (with the push) and Pull, not copy and paste.</summary>
        private static string StoreIdHint(AchievementTierMap map, string manual) =>
            map.ShowsAppDeployHub
                ? "In the achievement map: Send to AppDeployHub (Game Center: tick its push). Google Play: use AppDeployHub's \"Exportar ZIP (Play Console)\" and import it in Play Console, never the API push (no icons). Then Pull from AppDeployHub to write the IDs here."
                : manual;

        internal static bool IsPackageRegistered(string packageId)
        {
            try
            {
                return UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                    .Any(p => p.name == packageId);
            }
            catch
            {
                return false;
            }
        }

        internal static void CreateAchievementTierMapAsset()
        {
            const string dir = "Assets/Social";
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder("Assets", "Social");

            var path = AssetDatabase.GenerateUniqueAssetPath(dir + "/AchievementTierMap.asset");
            var asset = ScriptableObject.CreateInstance<AchievementTierMap>();
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            Selection.activeObject = asset;
            Debug.Log($"[NativeSocial] Created '{path}'. Fill in TrophyNumber/Tier/SteamStat/GooglePlayId/AppleId for each achievement tier.");
        }

        private static void Add(List<AuditResult> results, string category, string title, bool pass, string passDetail,
            string failDetail, string hint = null, string fixLabel = null, Action fix = null, AuditSeverity failSeverity = AuditSeverity.Fail,
            string whatIsThis = null, string assetPath = null)
        {
            var result = Result(category, title, pass ? AuditSeverity.Pass : failSeverity, pass ? passDetail : failDetail, whatIsThis);
            result.AssetPath = assetPath;
            if (!pass)
            {
                result.FixHint = hint;
                result.FixLabel = fixLabel;
                result.Fix = fix;
            }
            results.Add(result);
        }

        private static AuditResult Result(string category, string title, AuditSeverity severity, string detail, string whatIsThis = null) =>
            new AuditResult { Category = category, Title = title, Severity = severity, Detail = detail, WhatIsThis = whatIsThis };

        internal static bool IsTypeAvailable(string typeFullName) =>
            AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
                .Any(t => t.FullName == typeFullName);

        internal static bool HasDefine(string symbol)
        {
            var group = EditorUserBuildSettings.selectedBuildTargetGroup;
#if UNITY_2021_2_OR_NEWER
            var namedGroup = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(group);
            var defines = PlayerSettings.GetScriptingDefineSymbols(namedGroup);
#else
            var defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
#endif
            return defines.Split(';').Contains(symbol);
        }

        internal static void SetDefine(string symbol, bool enable)
        {
            var group = EditorUserBuildSettings.selectedBuildTargetGroup;
#if UNITY_2021_2_OR_NEWER
            var namedGroup = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(group);
            var defines = PlayerSettings.GetScriptingDefineSymbols(namedGroup).Split(';').Select(d => d.Trim()).Where(d => !string.IsNullOrEmpty(d)).ToList();
#else
            var defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group).Split(';').Select(d => d.Trim()).Where(d => !string.IsNullOrEmpty(d)).ToList();
#endif
            if (enable && !defines.Contains(symbol)) defines.Add(symbol);
            else if (!enable && defines.Contains(symbol)) defines.Remove(symbol);

            var joined = string.Join(";", defines);
#if UNITY_2021_2_OR_NEWER
            PlayerSettings.SetScriptingDefineSymbols(namedGroup, joined);
#else
            PlayerSettings.SetScriptingDefineSymbolsForGroup(group, joined);
#endif
            Debug.Log($"[NativeSocial] {symbol} is now {(enable ? "ENABLED" : "DISABLED")}.");
        }

        #endregion

        #region Export

        private static void AttachPrompts(List<AuditResult> results)
        {
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                bool isActionable = r.Severity == AuditSeverity.Fail || r.Severity == AuditSeverity.Warning ||
                                    (r.Severity == AuditSeverity.Info && !string.IsNullOrEmpty(r.FixHint));
                if (!isActionable) continue;

                r.Prompt = $"In the Unity project, resolve this Native Social audit finding.\nCategory: {r.Category}\nFinding: {r.Title}\n" +
                           $"Evidence: {r.Detail}\nExpected fix: {r.FixHint}\n" +
                           "Keep the change minimal and re-run Tools > Wagenheimer > Native Social > Verify Setup to confirm.";
                results[i] = r;
            }
        }

        public static string ToMarkdown(List<AuditResult> results)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Native Social - Audit Report").AppendLine();
            sb.AppendLine($"Fails: {results.Count(r => r.Severity == AuditSeverity.Fail)}  |  " +
                          $"Warnings: {results.Count(r => r.Severity == AuditSeverity.Warning)}  |  " +
                          $"Passed: {results.Count(r => r.Severity == AuditSeverity.Pass)}");

            foreach (var group in results.GroupBy(r => r.Category))
            {
                sb.AppendLine().AppendLine($"## {group.Key}");
                foreach (var r in group)
                {
                    sb.AppendLine($"- **[{r.Severity}]** {r.Title}");
                    if (!string.IsNullOrEmpty(r.Detail)) sb.AppendLine($"  - {r.Detail}");
                    if (!string.IsNullOrEmpty(r.FixHint)) sb.AppendLine($"  - Fix: {r.FixHint}");
                }
            }
            return sb.ToString();
        }

        public static string ToPromptMarkdown(List<AuditResult> results)
        {
            var pending = results.Where(r => !string.IsNullOrEmpty(r.Prompt)).ToList();
            if (pending.Count == 0) return "No actionable Native Social findings.";

            var sb = new StringBuilder("Fix every Native Social finding below, then re-run the audit.\n");
            for (int i = 0; i < pending.Count; i++)
                sb.AppendLine().AppendLine($"### {i + 1}. {pending[i].Title}").AppendLine(pending[i].Prompt);
            return sb.ToString();
        }

        #endregion
    }
}
