#if WAGENHEIMER_DEBUGKIT
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using Wagenheimer.DebugKit;

namespace Wagenheimer.NativeSocial.UI
{
    public partial class NativeSocialDebugOverlay
    {
        // Enabled/disabled from the live auth state.
        private Button _authButton;
        private Button _manualAuthButton;
        private Button _showAchievementsButton;
        private Button _showLeaderboardButton;
        private Button _resyncButton;
        private Button _checkIosButton;
        private Button _testIosButton;

        private void BuildQuickActionsSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Quick Platform Actions");

            var row1 = DebugUi.ButtonRow(card);

            var authBtn = DebugUi.Button(row1, "Authenticate", () =>
            {
                AddLog("Calling NativeSocial.Authenticate()...", LogType.Log);
                NativeSocial.Authenticate(success =>
                {
                    AddLog($"Authenticate result: {success}", success ? LogType.Log : LogType.Warning);
                    if (!string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport))
                        AddLog(NativeSocial.LastAuthenticationReport, success ? LogType.Log : LogType.Warning);
                    RefreshDiagnostics();
                });
            });
            _authButton = authBtn;

            var manualAuthBtn = DebugUi.Button(row1, "Manual Auth (GPGS)", () =>
            {
                AddLog("Calling NativeSocial.AuthenticateManually()...", LogType.Log);
                NativeSocial.AuthenticateManually(success =>
                {
                    AddLog($"AuthenticateManually result: {success}", success ? LogType.Log : LogType.Warning);
                    if (!string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport))
                        AddLog(NativeSocial.LastAuthenticationReport, success ? LogType.Log : LogType.Warning);
                    RefreshDiagnostics();
                });
            });
            _manualAuthButton = manualAuthBtn;

            DebugUi.Button(row1, "Request Consent", () =>
            {
                AddLog("Calling NativeSocial.RequestConsent()...", LogType.Log);
                NativeSocial.RequestConsent(success =>
                {
                    AddLog($"RequestConsent result: {success}", success ? LogType.Log : LogType.Warning);
                    if (!string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport))
                        AddLog(NativeSocial.LastAuthenticationReport, success ? LogType.Log : LogType.Warning);
                    RefreshDiagnostics();
                });
            });

            DebugUi.Button(row1, "Reset Declined", () =>
            {
                NativeSocial.ResetManualSignInDeclined();
                AddLog("Manual sign-in declined flag cleared; next startup will prompt again.", LogType.Log);
                RefreshDiagnostics();
            });

            DebugUi.Button(row1, "Full Sign-In Test", () =>
            {
                AddLog("=== Full GPGS sign-in test starting ===", LogType.Log);
                NativeSocial.ResetManualSignInDeclined();
                NativeSocial.Authenticate(success =>
                {
                    AddLog($"[1/2] Authenticate: {success} (status={NativeSocial.LastSignInStatus})", success ? LogType.Log : LogType.Warning);
                    if (!string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport))
                        AddLog(NativeSocial.LastAuthenticationReport, success ? LogType.Log : LogType.Warning);
                    if (success)
                    {
                        AddLog("=== Sign-in OK ===", LogType.Log);
                        RefreshDiagnostics();
                        return;
                    }
                    AddLog("[2/2] Falling back to AuthenticateManually (consent UI)...", LogType.Log);
                    NativeSocial.AuthenticateManually(manualSuccess =>
                    {
                        AddLog($"[2/2] AuthenticateManually: {manualSuccess} (status={NativeSocial.LastSignInStatus})", manualSuccess ? LogType.Log : LogType.Error);
                        if (!string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport))
                            AddLog(NativeSocial.LastAuthenticationReport, manualSuccess ? LogType.Log : LogType.Error);
                        AddLog(manualSuccess ? "=== Sign-in OK ===" : "=== Sign-in FAILED (check remote config/tester/publication) ===",
                            manualSuccess ? LogType.Log : LogType.Error);
                        RefreshDiagnostics();
                    });
                });
            });

            DebugUi.Button(row1, "Copy Logcat Cmd", () =>
            {
                GUIUtility.systemCopyBuffer = "adb logcat -d -v time -s Unity 'PlayGamesServices[SignInAuthenticator]' SignInChimeraActivity";
                AddLog("Logcat command copied to clipboard.", LogType.Log);
            });

            DebugUi.Button(row1, "Copy Integration Snippet", () =>
            {
                GUIUtility.systemCopyBuffer =
                    "NativeSocial.Initialize(androidMap: tierMap.BuildAndroidMap(), iosMap: tierMap.BuildIosMap(), steamMap: tierMap.BuildSteamMap());\n" +
                    "NativeSocial.AutoConnect(enablePlatformSocial: Main.main.IsMobile);\n" +
                    "// Achievements button:\n" +
                    "NativeSocial.OpenAchievementsUI((opened, err) => { if (!opened) Debug.LogWarning(err); });";
                AddLog("Integration snippet copied to clipboard.", LogType.Log);
            });

#if UNITY_ANDROID && WAGENHEIMER_NATIVESOCIAL_GPGS
            // Reads the built manifest's Play Games application id: an empty one makes every sign-in fail.
            DebugUi.Button(row1, "Check Config", () =>
            {
                var problem = NativeSocial.FindAndroidAppIdProblem();
                AddLog(problem == null ? "Play Games application id is present in the manifest." : "Not configured: " + problem,
                    problem == null ? LogType.Log : LogType.Error);
            });

            DebugUi.Button(row1, "Copy Diag", () =>
            {
                var diag = NativeSocial.GetAndroidDiagnostics();
                GUIUtility.systemCopyBuffer = diag;
                AddLog("Android diagnostics copied to clipboard.", LogType.Log);
            });
#endif
            var row2 = DebugUi.ButtonRow(card);

            var showAchBtn = DebugUi.Button(row2, "Show Achievements UI", () =>
            {
                var shown = NativeSocial.ShowAchievementsUI();
                AddLog($"ShowAchievementsUI() -> {shown}", shown ? LogType.Log : LogType.Warning);
            });
            _showAchievementsButton = showAchBtn;

            var showLbBtn = DebugUi.Button(row2, "Show Leaderboard UI", () =>
            {
                var shown = NativeSocial.ShowLeaderboardUI();
                AddLog($"ShowLeaderboardUI() -> {shown}", shown ? LogType.Log : LogType.Warning);
            });
            _showLeaderboardButton = showLbBtn;

            var syncBtn = DebugUi.Button(row2, "Re-Sync Completed", () =>
            {
                var completedKeys = _simProgressMap.Where(p => p.Value.Completed).Select(p => p.Key).ToList();
                NativeSocial.SyncCompleted(completedKeys);
                AddLog($"SyncCompleted dispatched for {completedKeys.Count} achievements.", LogType.Log);
            });
            _resyncButton = syncBtn;

            // New button: Check iOS Achievement IDs
            var checkIosBtn = DebugUi.Button(row2, "Check iOS IDs", () =>
            {
                AddLog("Starting iOS Achievement ID check...", LogType.Log);
                // Use the same best-effort lookup as the explorer (Resources, then any loaded asset) so this
                // does not report "not found" for a map the list is already showing.
                var map = FindMapAsset();
                if (map == null)
                {
                    AddLog("No AchievementTierMap asset found in the project. Cannot perform check.", LogType.Error);
                    return;
                }
                int checkedCount = 0;
                foreach (var entry in map.Entries)
                {
                    if (string.IsNullOrEmpty(entry.AppleId)) continue;
                    checkedCount++;
                    // Report 0% progress to trigger logging (total must be >0)
                    NativeSocial.Report(AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier), 0, 0, 100, false);
                }
                AddLog($"iOS ID check completed for {checkedCount} entries. Check overlay logs for failures.", LogType.Log);
            });
            _checkIosButton = checkIosBtn;

            // New button: Test iOS Report
            var testIosBtn = DebugUi.Button(row2, "Test iOS Report", () =>
            {
                AddLog("Starting iOS Report test...", LogType.Log);
                var map = FindMapAsset();
                if (map == null)
                {
                    AddLog("No AchievementTierMap asset found in the project. Cannot perform test.", LogType.Error);
                    return;
                }
                int tested = 0;
                foreach (var entry in map.Entries)
                {
                    if (string.IsNullOrEmpty(entry.AppleId)) continue;
                    tested++;
                    // Report 0% progress to trigger logging (total must be >0)
                    NativeSocial.Report(AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier), 0, 0, 100, false);
                }
                AddLog($"iOS Report test completed for {tested} entries. Check overlay logs for results.", LogType.Log);
            });
            _testIosButton = testIosBtn;
        }
    }
}
#endif
