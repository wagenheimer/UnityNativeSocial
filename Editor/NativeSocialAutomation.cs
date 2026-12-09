using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Wagenheimer.NativeSocial.Editor
{
    /// <summary>
    /// Everything the NativeSocial windows do with a button, as plain static calls with no dialogs, for AI agents and scripts driving an open editor
    /// (Unity CLI: <c>unity command script eval 'Wagenheimer.NativeSocial.Editor.NativeSocialAutomation.Status()'</c>). It reuses the editor's
    /// AppDeployHub session (<see cref="SignInWithBrowser"/>, the Tier Map's AppDeployHub card, or APPDEPLOYHUB_API_KEY) and never prints the key.
    /// Network calls run in the background: <see cref="Send"/>, <see cref="Pull"/> and <see cref="SetupPlayGames"/> return at once; read
    /// <see cref="IsBusy"/> and <see cref="LastReport"/> (also logged to the Console) to see how they ended. See AI_AUTOMATION.md.
    /// </summary>
    public static class NativeSocialAutomation
    {
        private const string Tag = "[NativeSocial automation] ";

        /// <summary>True while a sign-in, Send, Pull or Play Games setup is still running.</summary>
        public static bool IsBusy { get; private set; }

        /// <summary>The report of the last finished operation (or why it could not start).</summary>
        public static string LastReport { get; private set; } = string.Empty;

        /// <summary>Signed-in state, selected apps, the tier map's store ids, icon folders and the Play Games setup, as text.</summary>
        public static string Status()
        {
            var sb = new StringBuilder();
            var map = FindMap();
            sb.AppendLine($"AppDeployHub: {(AppDeployHubSettings.IsSignedIn ? "signed in" : "NOT signed in (SignInWithBrowser(), or APPDEPLOYHUB_API_KEY)")} at {AppDeployHubSettings.BaseUrl}");
            sb.AppendLine($"Selected apps: {(AppDeployHubSettings.AppIds.Length == 0 ? "(none: call SelectApps)" : string.Join(", ", AppDeployHubSettings.AppIds))}");
            if (map == null)
            {
                sb.AppendLine("Tier map: none found (create one in NativeSocial > Tier Map).");
            }
            else
            {
                int total = map.Entries.Count;
                sb.AppendLine($"Tier map: {AssetDatabase.GetAssetPath(map)} — {total} achievements");
                sb.AppendLine($"  Google Play ids: {map.Entries.Count(e => !string.IsNullOrEmpty(e.GooglePlayId))}/{total}");
                sb.AppendLine($"  Game Center ids: {map.Entries.Count(e => !string.IsNullOrEmpty(e.AppleId))}/{total}");
                sb.AppendLine($"  Icon folders: Google Play '{map.GooglePlayIconFolder}', Game Center '{map.GameCenterIconFolder}'");
            }
            sb.AppendLine($"Google Play Games plugin: {(GpgsInstaller.IsInstalled() ? GpgsInstaller.GetInstalledVersion() : "NOT installed (InstallPlayGamesPlugin)")}");
            sb.AppendLine($"Play Games application id (decoded from the map): {GpgsAppIdSetup.SuggestAppId() ?? "(none yet)"}");
            sb.AppendLine($"Busy: {IsBusy}");
            return sb.ToString();
        }

        /// <summary>
        /// Signs in to AppDeployHub through the user's browser, with no password: opens the AppDeployHub page (default
        /// https://appdeployhub.com); the user signs in there if needed and clicks Allow, and the key comes back to the editor
        /// by itself (stored like a normal sign-in, never printed). Returns at once; poll <see cref="IsBusy"/>, then read
        /// <see cref="LastReport"/>. The user must act in the browser within 5 minutes. Pass a server URL only for a self-hosted AppDeployHub.
        /// </summary>
        public static string SignInWithBrowser(string serverUrl = null)
        {
            if (IsBusy) return Finish("Sign in not started: another operation is still running.");
            if (!string.IsNullOrWhiteSpace(serverUrl)) AppDeployHubSettings.BaseUrl = serverUrl;

            IsBusy = true;
            LastReport = "Sign in: waiting for the browser (the user signs in at " + AppDeployHubSettings.BaseUrl + " and clicks Allow)…";
            var started = AppDeployHubBrowserSignIn.Start((ok, message) =>
            {
                IsBusy = false;
                Finish("Sign in:\n" + (ok ? message : "FAILED — " + message));
            });
            if (!started)
            {
                IsBusy = false;
                return Finish("Sign in not started: a browser sign-in is already waiting (CancelSignIn() to stop it).");
            }
            Debug.Log(Tag + LastReport);
            return LastReport;
        }

        /// <summary>Stops waiting for the browser started by <see cref="SignInWithBrowser"/>.</summary>
        public static string CancelSignIn()
        {
            AppDeployHubBrowserSignIn.Cancel();
            return "Cancel requested.";
        }

        /// <summary>Signs out of AppDeployHub: the server drops this machine's key (best effort) and the editor forgets it.</summary>
        public static string SignOut()
        {
            if (AppDeployHubSettings.TokenFromEnvironment) return Finish("Signed in with " + AppDeployHubSettings.TokenEnvVar + ": unset the variable to sign out.");
            if (AppDeployHubSettings.IsSignedIn) AppDeployHubClient.RunThen(AppDeployHubClient.LogoutAsync(), _ => { });
            AppDeployHubSettings.ClearSession();
            return Finish("Signed out of AppDeployHub.");
        }

        /// <summary>The Setup Audit as Markdown (the same findings as the Setup Audit tab).</summary>
        public static string Audit() => NativeSocialAudit.ToMarkdown(NativeSocialAudit.RunAudit());

        /// <summary>Runs every one-click fix the Setup Audit offers (for example the androidx.fragment pin). Returns what it ran.</summary>
        public static string ApplyAuditFixes()
        {
            var fixes = NativeSocialAudit.RunAudit().Where(r => r.Fix != null && (r.Severity == AuditSeverity.Warning || r.Severity == AuditSeverity.Fail)).ToList();
            var done = new List<string>();
            GpgsInstaller.Unattended = true;
            try
            {
                foreach (var fix in fixes)
                {
                    try { fix.Fix(); done.Add($"✔ {fix.Title}: {fix.FixLabel}"); }
                    catch (Exception ex) { done.Add($"✖ {fix.Title}: {ex.Message}"); }
                }
            }
            finally { GpgsInstaller.Unattended = false; }
            return Finish(done.Count == 0 ? "No automatic fix to apply." : string.Join("\n", done));
        }

        /// <summary>The AppDeployHub apps this editor may use, one per line: id, platform, name, Play Games application id.</summary>
        public static void ListApps() => Run("List apps", async () =>
        {
            var response = await AppDeployHubClient.GetAppsAsync();
            if (!response.Ok) return "FAILED — " + response.Error;
            return string.Join("\n", AppDeployHubClient.ParseApps(response.Body)
                .Select(a => $"{a.id}  {a.platform,-13} {a.name}  (package {a.packageName ?? "-"}, bundle {a.bundleId ?? "-"}, Play Games app id {a.googlePlayGamesApplicationId ?? "-"})"));
        });

        /// <summary>Chooses the AppDeployHub apps Send / Pull work on (usually the Android and the iOS record of the game).</summary>
        public static string SelectApps(params string[] appIds)
        {
            AppDeployHubSettings.SetApps(appIds);
            return Finish($"Selected apps: {string.Join(", ", AppDeployHubSettings.AppIds)}");
        }

        /// <summary>
        /// Sends the tier map to the selected apps (texts, translations, then the icons from the icon folders) and, when asked, queues the store push
        /// (creates the achievements on Google Play / Game Center for real). Same as the Tier Map's Send button, without the dialogs.
        /// </summary>
        public static void Send(bool pushGooglePlay, bool pushGameCenter) => Run("Send", async () =>
        {
            var map = FindMap();
            if (map == null || map.Entries.Count == 0) return "No tier map with achievements.";
            var targets = await SelectedAppsAsync();
            if (targets.Error != null) return targets.Error;

            var language = I2Bridge.DefaultLanguage;
            var warning = I2Bridge.IsAvailable && AchievementI2Tools.FindMissingTerms(map).Count > 0
                ? $"⚠ {AchievementI2Tools.FindMissingTerms(map).Count} I2 term(s) are missing: those achievements go without text (create them in the Tier Map).\n\n"
                : string.Empty;
            var json = AchievementExchangeExporter.BuildJson(map, PlayerSettings.productName, AchievementExchangeExporter.LocaleFor(language), language);
            var root = System.IO.Path.GetDirectoryName(Application.dataPath);
            var plans = targets.Apps.ToDictionary(t => t.id, t => AchievementIconUploader.Plan(map, t.platform, root));

            var result = await AchievementHubFlows.SendAsync(targets.Apps, json, plans, pushGooglePlay, pushGameCenter);
            // Always remind the agent: even without the push, Google Play still needs the ZIP import to get icons.
            return warning + Describe(result) + "\n\n" + AchievementHubFlows.GooglePlayCorrectFlow;
        });

        /// <summary>
        /// Reads the store ids from the selected apps into the tier map (run it after the store push has finished). Same as the Tier Map's Pull button.
        /// </summary>
        public static void Pull() => Run("Pull", async () =>
        {
            var map = FindMap();
            if (map == null) return "No tier map.";
            var targets = await SelectedAppsAsync();
            if (targets.Error != null) return targets.Error;

            var state = new AchievementPull(map.Entries.Select(e => (AchievementTierMap.LocId(e.TrophyNumber, e.Tier), e.GooglePlayId, e.AppleId)));
            var lines = new List<string>();
            var files = new List<(AppDeployHubClient.AppSummary App, AppDeployHubClient.ExchangeFile File)>();
            foreach (var app in targets.Apps)
            {
                var response = await AppDeployHubClient.GetAchievementsAsync(app.id);
                if (AchievementHubFlows.IsDeadSession(response)) return "The AppDeployHub session expired: call SignInWithBrowser() again.";
                if (!response.Ok) { lines.Add($"{app.name}: FAILED — {response.Error}"); continue; }
                files.Add((app, AppDeployHubClient.ParseExchangeFile(response.Body)));
            }

            // The map is a Unity object: write it on the main thread.
            await MainThread(() =>
            {
                Undo.RecordObject(map, "Pull Achievements from AppDeployHub");
                foreach (var (app, file) in files) lines.AddRange(AchievementHubFlows.Merge(map, app, file, state).Where(l => !l.Contains("is not in AppDeployHub")));
                EditorUtility.SetDirty(map);
                AssetDatabase.SaveAssetIfDirty(map);
            });

            int total = map.Entries.Count;
            lines.Add($"Google Play ids: {map.Entries.Count(e => !string.IsNullOrEmpty(e.GooglePlayId))}/{total}, Game Center ids: {map.Entries.Count(e => !string.IsNullOrEmpty(e.AppleId))}/{total}.");
            lines.AddRange(state.Conflicts.Select(c => "⚠ conflict: " + c));
            return string.Join("\n", lines);
        });

        /// <summary>
        /// Fills the Play Games tab: the application id comes from the selected Android app in AppDeployHub (or is decoded from the pulled achievement ids)
        /// and is applied with the plugin's own setup. <paramref name="webClientId"/> is optional (only Cloud Save / server auth code needs it).
        /// Needs the Google Play Games plugin: run <see cref="InstallPlayGamesPlugin"/> first.
        /// </summary>
        public static void SetupPlayGames(string webClientId = null) => Run("Play Games setup", async () =>
        {
            if (!GpgsInstaller.IsInstalled()) return "The Google Play Games plugin is not installed: call InstallPlayGamesPlugin() and wait for the editor to reload.";

            string appId = null;
            var targets = await SelectedAppsAsync();
            if (targets.Error == null)
                appId = targets.Apps.Where(a => StoreRoles.GoogleRank(a.platform) > StoreRoles.NotASource)
                    .Select(a => a.googlePlayGamesApplicationId).FirstOrDefault(id => !string.IsNullOrWhiteSpace(id));
            appId ??= await MainThread(GpgsAppIdSetup.SuggestAppId);
            if (string.IsNullOrEmpty(appId))
                return "No Play Games application id: set it on the Android app in AppDeployHub (Play Console > Play Games Services > Configuration), or Send + push + Pull first.";

            var message = string.Empty;
            var ok = await MainThread(() => GpgsAppIdSetup.Apply(appId, webClientId, out message));
            return (ok ? "✔ " : "✖ ") + message;
        });

        /// <summary>Adds the Google Play Games plugin (com.google.play.games) through the Package Manager. The editor reloads when it lands.</summary>
        public static string InstallPlayGamesPlugin()
        {
            if (GpgsInstaller.IsInstalled()) return Finish($"Google Play Games plugin already installed ({GpgsInstaller.GetInstalledVersion()}).");
            GpgsInstaller.Install((ok, message) => Finish("Install Play Games plugin: " + (ok ? "✔ " : "✖ ") + message), interactive: false);
            return "Installing the Google Play Games plugin; the editor reloads when it is done. Call Status() afterwards.";
        }

        // ── plumbing ─────────────────────────────────────────────────────────────

        internal static AchievementTierMap FindMap()
        {
            var guid = AssetDatabase.FindAssets("t:AchievementTierMap").FirstOrDefault();
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<AchievementTierMap>(AssetDatabase.GUIDToAssetPath(guid));
        }

        private static async Task<(List<AppDeployHubClient.AppSummary> Apps, string Error)> SelectedAppsAsync()
        {
            if (!AppDeployHubSettings.IsSignedIn) return (null, "Not signed in to AppDeployHub: call SignInWithBrowser() (the user clicks Allow in the browser), or set APPDEPLOYHUB_API_KEY.");
            var ids = AppDeployHubSettings.AppIds;
            if (ids.Length == 0) return (null, "No app selected: call ListApps() and SelectApps(\"<android id>\", \"<ios id>\").");

            var response = await AppDeployHubClient.GetAppsAsync();
            if (AchievementHubFlows.IsDeadSession(response)) return (null, "The AppDeployHub session expired: call SignInWithBrowser() again.");
            if (!response.Ok) return (null, "Could not list the apps: " + response.Error);

            var apps = AppDeployHubClient.ParseApps(response.Body).Where(a => ids.Contains(a.id)).ToList();
            return apps.Count == 0 ? (null, "None of the selected apps belongs to this account any more: call ListApps() and SelectApps(...).") : (apps, null);
        }

        private static string Describe(AchievementHubFlows.Result result) =>
            result.Unauthorized.HasValue
                ? "The AppDeployHub session expired: call SignInWithBrowser() again."
                : string.Join("\n\n", result.Report);

        private static void Run(string name, Func<Task<string>> work)
        {
            if (IsBusy)
            {
                Debug.LogWarning(Tag + $"{name} not started: another operation is still running.");
                return;
            }

            IsBusy = true;
            LastReport = name + ": running…";
            Task<string> task;
            try { task = work(); }
            catch (Exception ex) { task = Task.FromException<string>(ex); }

            AppDeployHubClient.RunThen(task.ContinueWith(t => t.IsFaulted ? "FAILED — " + t.Exception?.GetBaseException().Message : t.Result), report =>
            {
                IsBusy = false;
                Finish($"{name}:\n{report}");
            });
        }

        private static string Finish(string report)
        {
            LastReport = report;
            Debug.Log(Tag + report);
            return report;
        }

        /// <summary>Runs <paramref name="action"/> on the editor's main thread and waits for it.</summary>
        private static Task MainThread(Action action) => MainThread(() => { action(); return true; });

        private static Task<T> MainThread<T>(Func<T> func)
        {
            var source = new TaskCompletionSource<T>();
            void Tick()
            {
                EditorApplication.update -= Tick;
                try { source.SetResult(func()); }
                catch (Exception ex) { source.SetException(ex); }
            }
            EditorApplication.update += Tick;
            return source.Task;
        }
    }
}
