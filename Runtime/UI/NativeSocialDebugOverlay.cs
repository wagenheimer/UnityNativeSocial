using UnityEngine;
#if WAGENHEIMER_DEBUGKIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using Wagenheimer.DebugKit;
#endif

namespace Wagenheimer.NativeSocial.UI
{
#if WAGENHEIMER_DEBUGKIT
    /// <summary>
    /// In-game debug page for inspecting and testing NativeSocial, hosted by the shared Wagenheimer DebugKit.
    /// Provides live authentication state, visual achievement cards with progress simulation,
    /// leaderboard triggers, manual command dispatch, and a live event stream in
    /// Unity Editor and Development Builds.
    /// </summary>
    [AddComponentMenu("Tools/Wagenheimer/Native Social/Native Social Debug Overlay")]
    [DisallowMultipleComponent]
    public partial class NativeSocialDebugOverlay : DebugModule
    {
        #region Private Fields

        // Header and diagnostics
        private Label _statusBanner;
        private Label _statusSubtext;
        private string _androidDiagnostics;
        private string _appleDiagnostics;
        private Label _platformLabel;
        private Label _authStatusLabel;
        private Label _userLabel;
        private Label _mapsCountLabel;

        // Log container
        private VisualElement _eventLogContainer;
        private readonly List<LogItem> _eventHistory = new List<LogItem>();
        private const int MaxHistoryCount = 60;
        private string _logFilter = "All"; // All, Reports, Auth, Errors

        // Progress simulation memory
        private readonly Dictionary<string, SimProgress> _simProgressMap = new Dictionary<string, SimProgress>();

        private struct LogItem
        {
            public string Time;
            public string Message;
            public LogType Type;
        }

        private class SimProgress
        {
            public int Current;
            public int Total = 100;
            public bool Completed;
        }

        #endregion

        #region Module

        public NativeSocialDebugOverlay()
        {
            toggleKey = KeyCode.F7;
        }

        public override string Title => "Native Social";
        public override string Hint => "Sign-in, achievements, leaderboards and event log";
        public override int Order => 60;
        public override float PreferredWidth => 520f;

        public override string Badge
        {
            get
            {
                GetPlatformBadge(out var text, out _);
                return text;
            }
        }

        public override Color BadgeColor
        {
            get
            {
                GetPlatformBadge(out _, out var color);
                return color;
            }
        }

        private static void GetPlatformBadge(out string text, out Color color)
        {
#if (UNITY_ANDROID && WAGENHEIMER_NATIVESOCIAL_GPGS) || UNITY_IOS || (UNITY_STANDALONE_OSX && (!WAGENHEIMER_NATIVESOCIAL_STEAM || DISABLESTEAMWORKS))
            bool ok = NativeSocial.IsAuthenticated;
            text = ok ? "SIGNED IN" : "SIGNED OUT";
            color = ok ? DebugUi.Green : DebugUi.Amber;
#elif WAGENHEIMER_NATIVESOCIAL_STEAM && !DISABLESTEAMWORKS && !UNITY_ANDROID && !UNITY_IOS
            bool ok = NativeSocial.SteamReady;
            text = ok ? "STEAM OK" : "NO STEAM";
            color = ok ? DebugUi.Green : DebugUi.Red;
#else
            bool ok = NativeSocial.IsInitialized;
            text = ok ? "SIMULATION" : "NOT INIT";
            color = ok ? DebugUi.Cyan : DebugUi.Amber;
#endif
        }

        protected override void BuildContent(VisualElement content)
        {
            BuildStatusSection(content);
            BuildQuickActionsSection(content);
            BuildAchievementsSection(content);
            BuildManualDispatcherSection(content);
            BuildLogSection(content);
        }

        protected override void OnOpened()
        {
            RefreshAchievementsList();
            RefreshEventLog();
        }

        protected override void RefreshContent() => RefreshDiagnostics();

        #endregion

        #region Auto-Initialization & Lifecycle

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (Wagenheimer.DebugKit.DebugKit.IsStripped) return;
            if (!Debug.isDebugBuild && !Application.isEditor)
                return;

            EnsureOverlay();
        }

        /// <summary>
        /// Creates or returns the single runtime instance of NativeSocialDebugOverlay.
        /// </summary>
        public static NativeSocialDebugOverlay EnsureOverlay()
        {
            var existing = FindFirstObjectByType<NativeSocialDebugOverlay>();
            if (existing != null) return existing;

            var go = new GameObject("[NativeSocialDebugOverlay]");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            return go.AddComponent<NativeSocialDebugOverlay>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            NativeSocial.OnReport += HandleOnReport;
            NativeSocial.OnSubmitScore += HandleOnSubmitScore;
            NativeSocial.OnAuthenticated += HandleOnAuthenticated;
            NativeSocial.OnAuthenticated += AutoSyncAfterAuth;
            NativeSocial.OnLog += HandleOnLog;
        }

        protected override void OnDisable()
        {
            NativeSocial.OnReport -= HandleOnReport;
            NativeSocial.OnSubmitScore -= HandleOnSubmitScore;
            NativeSocial.OnAuthenticated -= HandleOnAuthenticated;
            NativeSocial.OnAuthenticated -= AutoSyncAfterAuth;
            NativeSocial.OnLog -= HandleOnLog;

            base.OnDisable();
        }

        #endregion

        #region Event Callbacks

        private void HandleOnReport(string locId, int delta, int current, int total, bool completed)
        {
            UpdateSimProgress(locId, delta, current, total, completed);
            AddLog($"[REPORT] {locId} (+{delta}, {current}/{total}, comp={completed})", completed ? LogType.Log : LogType.Log);
            if (completed)
            {
                string title = ResolveLocIdTitle(locId);
                ShowUnlockToast(title);
            }
            if (IsOpen) RefreshAchievementsList();
        }

        private string ResolveLocIdTitle(string locId)
        {
            if (string.IsNullOrEmpty(locId)) return "Achievement";
            var map = FindMapAsset();
            if (map != null && map.Entries != null)
            {
                foreach (var entry in map.Entries)
                {
                    if (AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier) == locId)
                        return ResolveAchievementTitle(entry);
                }
            }
            return locId;
        }

        /// <summary>Best-effort lookup of the project's AchievementTierMap (Resources first, then any loaded asset).</summary>
        private static AchievementTierMap FindMapAsset()
        {
            var map = Resources.Load<AchievementTierMap>("Social/AchievementTierMap");
            if (map != null) return map;

            map = Resources.Load<AchievementTierMap>("AchievementTierMap");
            if (map != null) return map;

            var maps = Resources.FindObjectsOfTypeAll<AchievementTierMap>();
            return maps != null && maps.Length > 0 ? maps[0] : null;
        }

        private void HandleOnSubmitScore(string locId, long score)
        {
            AddLog($"[SCORE] {locId} => {score}", LogType.Log);
        }

        private void HandleOnAuthenticated(bool success)
        {
            AddLog($"[AUTH] Result: {(success ? "SUCCESS" : "FAILED")}", success ? LogType.Log : LogType.Warning);
            RefreshDiagnostics();
        }

        private void HandleOnLog(string msg)
        {
            AddLog(msg, LogType.Log);
        }

        private void AutoSyncAfterAuth(bool success)
        {
            if (!success) return;
            var completedKeys = _simProgressMap
                .Where(p => p.Value.Completed)
                .Select(p => p.Key)
                .ToList();
            if (completedKeys.Count > 0)
            {
                NativeSocial.SyncCompleted(completedKeys);
                AddLog($"[AUTO-SYNC] Sent {completedKeys.Count} completed achievements after auth.", LogType.Log);
            }
            else
            {
                AddLog("[AUTO-SYNC] No completed achievements to sync.", LogType.Log);
            }
        }

        private void UpdateSimProgress(string locId, int delta, int current, int total, bool completed)
        {
            if (string.IsNullOrEmpty(locId)) return;
            if (!_simProgressMap.TryGetValue(locId, out var sim))
            {
                sim = new SimProgress();
                _simProgressMap[locId] = sim;
            }

            if (total > 0) sim.Total = total;
            if (completed)
            {
                sim.Completed = true;
                sim.Current = sim.Total;
            }
            else
            {
                if (current > 0) sim.Current = current;
                else if (delta > 0) sim.Current += delta;

                if (sim.Current >= sim.Total) sim.Completed = true;
            }
        }

        #endregion
        #region Unlock Toast

        public void ShowUnlockToast(string title) =>
            Wagenheimer.DebugKit.DebugKit.Toast("ACHIEVEMENT UNLOCKED", title);

        #endregion

        #region Status & Diagnostics Card

        private void BuildStatusSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Environment & Diagnostics");

            var bannerBox = DebugUi.LogBox(card);
            bannerBox.style.marginBottom = 8;

            _statusBanner = DebugUi.Label(bannerBox, "CHECKING...", 12.5f, DebugUi.Amber);
            _statusBanner.style.unityFontStyleAndWeight = FontStyle.Bold;

            _statusSubtext = DebugUi.Label(bannerBox, "Evaluating social platform integration...", 10, DebugUi.Muted);
            _statusSubtext.style.marginTop = 2;
            _statusSubtext.selection.isSelectable = true;

            _platformLabel = DebugUi.Row(card, "Platform Target:", Application.platform.ToString());
            _authStatusLabel = DebugUi.Row(card, "Auth State:");
            _userLabel = DebugUi.Row(card, "Player Info:");
            _mapsCountLabel = DebugUi.Row(card, "Registered Maps:");
        }

        #endregion

        #region Live Event Log

        private void BuildLogSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Live Event Log & Console");

            DebugUi.Filters(card, new[] { "All", "Reports", "Auth", "Errors" }, _logFilter, SetLogFilter);
            DebugUi.Button(DebugUi.ButtonRow(card), "Clear", () =>
            {
                _eventHistory.Clear();
                RefreshEventLog();
            }, DebugButtonStyle.Mini);

            _eventLogContainer = DebugUi.LogBox(card);
            _eventLogContainer.style.minHeight = 80;
        }

        private void SetLogFilter(string filter)
        {
            _logFilter = filter;
            RefreshEventLog();
        }

        private void AddLog(string msg, LogType type)
        {
            var item = new LogItem
            {
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Message = msg,
                Type = type
            };

            _eventHistory.Insert(0, item);
            if (_eventHistory.Count > MaxHistoryCount) _eventHistory.RemoveAt(_eventHistory.Count - 1);

            if (IsOpen) RefreshEventLog();
        }

        private void RefreshEventLog()
        {
            if (_eventLogContainer == null) return;
            _eventLogContainer.Clear();

            var filtered = _eventHistory.Where(item =>
            {
                if (_logFilter == "Reports") return item.Message.IndexOf("Report", StringComparison.OrdinalIgnoreCase) >= 0;
                if (_logFilter == "Auth") return item.Message.IndexOf("Auth", StringComparison.OrdinalIgnoreCase) >= 0;
                if (_logFilter == "Errors") return item.Type == LogType.Error || item.Type == LogType.Warning || item.Message.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0 || item.Message.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0;
                return true;
            }).Take(20);

            foreach (var item in filtered)
            {
                var color = item.Type == LogType.Warning ? DebugUi.Amber :
                            item.Type == LogType.Error ? DebugUi.Red : DebugUi.Text;
                DebugUi.LogLine(_eventLogContainer, $"[{item.Time}] {item.Message}", color);
            }

            if (_eventLogContainer.childCount == 0)
                DebugUi.LogLine(_eventLogContainer, "No logged events.", DebugUi.Muted);
        }

        #endregion

        #region Data Refresh & Diagnostics

        private void RefreshDiagnostics()
        {
            if (!IsBuilt) return;

            bool isInit = NativeSocial.IsInitialized;
            int androidCount = NativeSocial.AndroidMap != null ? NativeSocial.AndroidMap.Count : 0;
            int iosCount = NativeSocial.IosMap != null ? NativeSocial.IosMap.Count : 0;
            int steamCount = NativeSocial.SteamMap != null ? NativeSocial.SteamMap.Count : 0;

            if (_platformLabel != null)
                _platformLabel.text = $"{Application.platform} (v{Application.version})";

            if (_mapsCountLabel != null)
                _mapsCountLabel.text = $"Android: {androidCount} | iOS: {iosCount} | Steam: {steamCount}";

            string userString = "None";
            try
            {
#if UNITY_IOS || (UNITY_STANDALONE_OSX && (!WAGENHEIMER_NATIVESOCIAL_STEAM || DISABLESTEAMWORKS))
                if (!string.IsNullOrEmpty(AppleGameCenter.PlayerName))
                    userString = $"{AppleGameCenter.PlayerName} ({AppleGameCenter.PlayerId})";
#else
                if (Social.Active != null && Social.localUser != null && !string.IsNullOrEmpty(Social.localUser.userName))
                    userString = $"{Social.localUser.userName} ({Social.localUser.id})";
#endif
            }
            catch
            {
                userString = "Unavailable (Social.Active is null)";
            }
            if (_userLabel != null) _userLabel.text = userString;

            // Unified auth state for the action buttons (filled per platform below).
            bool authenticated;

#if UNITY_ANDROID && WAGENHEIMER_NATIVESOCIAL_GPGS
            bool isAuth = NativeSocial.IsAuthenticated;
            if (_authStatusLabel != null)
            {
                var statusText = isAuth ? "Authenticated (GPGS)" : "Signed Out";
                if (!isAuth && !string.IsNullOrEmpty(NativeSocial.LastSignInStatus))
                    statusText += $" (last: {NativeSocial.LastSignInStatus})";
                _authStatusLabel.text = statusText;
                _authStatusLabel.style.color = isAuth ? DebugUi.Green : DebugUi.Amber;
            }
            if (_statusBanner != null)
            {
                _statusBanner.text = isAuth ? "GOOGLE PLAY GAMES CONNECTED" : "GPGS SIGNED OUT";
                _statusBanner.style.color = isAuth ? DebugUi.Green : DebugUi.Amber;
            }
            if (_statusSubtext != null)
            {
                // Signed out: also show what Google checks (signing SHA-1, installer, app id...), so the cause is
                // visible on the device without logcat. Read once - it goes through JNI and never changes at runtime.
                if (!isAuth && _androidDiagnostics == null)
                    _androidDiagnostics = NativeSocial.GetAndroidDiagnostics();

                _statusSubtext.text = isAuth
                    ? "Google Play Games Services signed in and ready."
                    : (string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport)
                        ? "Click Authenticate to sign in with Play Games Services."
                        : NativeSocial.LastAuthenticationReport) + "\n\n" + _androidDiagnostics;
            }
            authenticated = isAuth;

#elif UNITY_IOS || (UNITY_STANDALONE_OSX && (!WAGENHEIMER_NATIVESOCIAL_STEAM || DISABLESTEAMWORKS))
            bool isAuth = NativeSocial.IsAuthenticated;
            if (_authStatusLabel != null)
            {
                _authStatusLabel.text = isAuth ? "Authenticated (Game Center)" : "Game Center Available";
                _authStatusLabel.style.color = isAuth ? DebugUi.Green : DebugUi.Amber;
            }
            if (_statusBanner != null)
            {
                _statusBanner.text = isAuth ? "GAME CENTER CONNECTED" : "GAME CENTER AVAILABLE";
                _statusBanner.style.color = isAuth ? DebugUi.Green : DebugUi.Amber;
            }
            if (_statusSubtext != null)
            {
                if (isAuth)
                {
                    _statusSubtext.text = "Apple Game Center authenticated and active.";
                }
                else
                {
                    // Read once: the signing/profile state never changes at runtime, and this explains a
                    // Mac App Store sign-in failure on the device without needing Console.app.
                    if (_appleDiagnostics == null)
                        _appleDiagnostics = NativeSocial.GetAppleDiagnostics();

                    _statusSubtext.text = (string.IsNullOrEmpty(NativeSocial.LastAuthenticationReport)
                        ? "Game Center ready for authentication."
                        : NativeSocial.LastAuthenticationReport) + "\n\n" + _appleDiagnostics;
                }
            }
            authenticated = isAuth;

#elif WAGENHEIMER_NATIVESOCIAL_STEAM && !DISABLESTEAMWORKS && !UNITY_ANDROID && !UNITY_IOS
            bool steam = NativeSocial.SteamReady;
            if (_authStatusLabel != null)
            {
                _authStatusLabel.text = steam ? "Steamworks Initialized" : "Waiting SteamAPI";
                _authStatusLabel.style.color = steam ? DebugUi.Green : DebugUi.Red;
            }
            if (_statusBanner != null)
            {
                _statusBanner.text = steam ? "STEAMWORKS READY" : "STEAM NOT INITIALIZED";
                _statusBanner.style.color = steam ? DebugUi.Green : DebugUi.Red;
            }
            if (_statusSubtext != null)
            {
                _statusSubtext.text = steam ? "Steam stat & achievement dispatch active." : "Check Steam client and SteamAPI.Init().";
            }
            authenticated = steam;

#else
            if (_authStatusLabel != null)
            {
                _authStatusLabel.text = isInit ? "Active (Editor Simulation)" : "Not Initialized";
                _authStatusLabel.style.color = isInit ? DebugUi.Cyan : DebugUi.Amber;
            }
            if (_statusBanner != null)
            {
                _statusBanner.text = isInit ? "SIMULATION MODE ACTIVE" : "AWAITING INITIALIZATION";
                _statusBanner.style.color = isInit ? DebugUi.Cyan : DebugUi.Amber;
            }
            if (_statusSubtext != null)
            {
                _statusSubtext.text = isInit ? "Dispatches simulated events cleanly without errors." : "Call NativeSocial.Initialize() to register achievement maps.";
            }
            authenticated = false; // no native sign-in in the editor: keep the platform actions disabled
#endif

            UpdateActionButtons(authenticated);
        }

        /// <summary>
        /// Keeps the Quick Platform Actions in sync with the live auth state: sign-in buttons are only useful
        /// while signed out; every platform action (achievements/leaderboard UI, re-sync, ID checks) only does
        /// anything once signed in, so it is disabled until then.
        /// </summary>
        private void UpdateActionButtons(bool authenticated)
        {
            _authButton?.SetEnabled(!authenticated);
            _manualAuthButton?.SetEnabled(!authenticated);

            _showAchievementsButton?.SetEnabled(authenticated);
            _showLeaderboardButton?.SetEnabled(authenticated);
            _resyncButton?.SetEnabled(authenticated);
            _checkIosButton?.SetEnabled(authenticated);
            _testIosButton?.SetEnabled(authenticated);
        }

        #endregion
    }
#else
    /// <summary>
    /// No-op stand-in used when <c>com.wagenheimer.debugkit</c> is not installed: scenes and code that
    /// reference the overlay keep working, but nothing is drawn.
    /// </summary>
    [AddComponentMenu("Tools/Wagenheimer/Native Social/Native Social Debug Overlay")]
    [DisallowMultipleComponent]
    public class NativeSocialDebugOverlay : MonoBehaviour
    {
        public KeyCode toggleKey = KeyCode.F7;
        public bool enableInReleaseBuilds;

        public static NativeSocialDebugOverlay EnsureOverlay()
        {
            var existing = FindFirstObjectByType<NativeSocialDebugOverlay>();
            if (existing != null) return existing;

            return new GameObject("[NativeSocialDebugOverlay]").AddComponent<NativeSocialDebugOverlay>();
        }

        public void SetOpen(bool open) { }

        public void ShowUnlockToast(string title) { }
    }
#endif
}
