using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Wagenheimer.NativeSocial.Editor.UI;

namespace Wagenheimer.NativeSocial.Editor
{
    /// <summary>
    /// The AppDeployHub round trips with no UI: Send (import + icons + push), icon upload and the merge of a Pull into a tier map. The Tier Map window
    /// and <see cref="NativeSocialAutomation"/> both run these, so a click and an AI agent driving the editor do exactly the same thing.
    /// </summary>
    internal static class AchievementHubFlows
    {
        /// <summary>The report of one flow; <see cref="Unauthorized"/> is set when the session died (401) and the user has to sign in again.</summary>
        internal sealed class Result
        {
            public readonly List<string> Report = new List<string>();
            public AppDeployHubClient.Response? Unauthorized;
        }

        /// <summary>
        /// The one correct way to create Google Play achievements. The API push sends texts and points only, no icons, and Play Games Services will not
        /// publish while any achievement has no 512x512 icon; the ZIP import also avoids duplicates and keeps the order.
        /// </summary>
        internal const string GooglePlayCorrectFlow =
            "Google Play: do NOT use the API push (it sends no icons, so Play Games cannot be published). Use AppDeployHub > the app's Google Play " +
            "Achievements page > \"Exportar ZIP (Play Console)\", import that ZIP in Play Console > Play Games Services > Achievements > Import, then " +
            "\"Sincronizar IDs do Google\" in AppDeployHub and Pull here to write the CgkI… ids into the map.";

        internal static bool IsDeadSession(AppDeployHubClient.Response response) => response.Status == 401 && !AppDeployHubSettings.TokenFromEnvironment;

        /// <summary>
        /// Imports into every app, then uploads the icons, then queues the store push. The push goes last on purpose: queued with the import it could
        /// leave before the icons arrive. The second import changes nothing; it only queues the push.
        /// </summary>
        internal static async Task<Result> SendAsync(List<AppDeployHubClient.AppSummary> targets, string json,
            Dictionary<string, (List<AchievementIconUploader.Upload> Uploads, List<string> Missing)> plans, bool pushGooglePlay, bool pushGameCenter)
        {
            var result = new Result();
            var imported = new List<AppDeployHubClient.AppSummary>();
            var anyIcons = plans.Values.Any(p => p.Uploads.Count > 0);
            var pushNow = !anyIcons;

            foreach (var target in targets)
            {
                var title = $"{target.name} — {AppDeployHubAppPicker.PlatformLabel(target)}";
                var response = await AppDeployHubClient.ImportAsync(target.id, json, pushNow && pushGooglePlay, pushNow && pushGameCenter);
                if (!response.Ok)
                {
                    if (IsDeadSession(response)) { result.Unauthorized = response; return result; }
                    result.Report.Add(title + ": FAILED — " + (response.Error ?? "unknown error"));
                    continue;
                }

                var r = AppDeployHubClient.ParseImportResult(response.Body);
                result.Report.Add(title + ":\n" +
                                  (r.googlePlayCreated + r.googlePlayUpdated > 0 ? $"  Google Play: {r.googlePlayCreated} created, {r.googlePlayUpdated} updated\n" : string.Empty) +
                                  (r.gameCenterCreated + r.gameCenterUpdated > 0 ? $"  Apple Game Center: {r.gameCenterCreated} created, {r.gameCenterUpdated} updated\n" : string.Empty) +
                                  $"  Languages: {(r.locales == null ? "?" : string.Join(", ", r.locales))}" +
                                  (r.googlePlayPushQueued || r.gameCenterPushQueued ? "\n  Store push queued." : string.Empty));
                imported.Add(target);
            }

            if (!anyIcons) return result;

            var icons = await UploadIconsAsync(imported, plans);
            result.Report.AddRange(icons.Report);
            if (icons.Unauthorized.HasValue) { result.Unauthorized = icons.Unauthorized; return result; }

            if (!pushGooglePlay && !pushGameCenter) return result;
            foreach (var target in imported)
            {
                var response = await AppDeployHubClient.ImportAsync(target.id, json, pushGooglePlay, pushGameCenter);
                if (IsDeadSession(response)) { result.Unauthorized = response; return result; }
                result.Report.Add($"{target.name}: " + (response.Ok ? "store push queued (after the icons)." : "push FAILED — " + (response.Error ?? "unknown error")));
            }
            return result;
        }

        internal static async Task<Result> UploadIconsAsync(List<AppDeployHubClient.AppSummary> targets,
            Dictionary<string, (List<AchievementIconUploader.Upload> Uploads, List<string> Missing)> plans)
        {
            var result = new Result();
            foreach (var target in targets)
            {
                var plan = plans[target.id];
                if (plan.Uploads.Count == 0 && plan.Missing.Count == 0) continue;

                int ok = 0;
                var failed = new List<string>();
                foreach (var upload in plan.Uploads)
                {
                    var response = await AppDeployHubClient.UploadImageAsync(target.id, upload.Key, upload.Store, System.IO.File.ReadAllBytes(upload.Path));
                    if (response.Ok) { ok++; continue; }
                    if (IsDeadSession(response)) { result.Unauthorized = response; return result; }
                    failed.Add($"{upload.Key} ({upload.Store}): {response.Error}");
                }

                result.Report.Add($"{target.name} icons: {ok} uploaded" +
                                  (failed.Count > 0 ? $", {failed.Count} failed:\n  " + string.Join("\n  ", failed.Take(10)) : string.Empty) +
                                  (plan.Missing.Count > 0 ? $"\n  No file for: {string.Join(", ", plan.Missing.Take(10))}" + (plan.Missing.Count > 10 ? "…" : string.Empty) : string.Empty));
            }
            return result;
        }

        /// <summary>
        /// Writes what one app returned into the map. Each store reads only the records that really are a source for it (StoreRoles), and a dedicated
        /// record always beats a shared one, whatever the order of the selection. Returns one line per change (and per local achievement the hub lacks).
        /// The caller records Undo and saves the asset.
        /// </summary>
        internal static List<string> Merge(AchievementTierMap map, AppDeployHubClient.AppSummary target, AppDeployHubClient.ExchangeFile file, AchievementPull state)
        {
            var log = new List<string>();
            if (file?.entries == null) return log;

            for (int i = 0; i < map.Entries.Count; i++)
            {
                var entry = map.Entries[i];
                var key = AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier);
                var match = file.entries.FirstOrDefault(e => string.Equals(e.key, key, StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    log.Add($"[{key}] '{entry.DisplayName}' is not in AppDeployHub (app '{target.name}').");
                    continue;
                }

                bool changed = false;
                if (state.OwnsGoogle(key, target.name, match.googlePlayId, StoreRoles.GoogleRank(target.platform)) && entry.GooglePlayId != match.googlePlayId)
                {
                    log.Add($"GooglePlayId [{key}] ({target.name}): {Show(entry.GooglePlayId)} -> {match.googlePlayId}");
                    entry.GooglePlayId = match.googlePlayId;
                    changed = true;
                }

                // The hub may answer with App Store Connect's internal UUID instead of the Achievement ID the game reports with; that is never written.
                var appleId = match.appleId;
                if (StoreRoles.LooksLikeStoreResourceId(appleId))
                {
                    state.NoteIgnoredResourceId();
                    appleId = null;
                }

                if (state.OwnsApple(key, target.name, appleId, StoreRoles.AppleRank(target.platform)) && entry.AppleId != appleId)
                {
                    log.Add($"AppleId [{key}] ({target.name}): {Show(entry.AppleId)} -> {appleId}");
                    entry.AppleId = appleId;
                    changed = true;
                }

                if (match.isIncremental && (!entry.IsIncremental || entry.StepsToUnlock != match.stepsToUnlock))
                {
                    entry.IsIncremental = true;
                    entry.StepsToUnlock = match.stepsToUnlock;
                    changed = true;
                }

                if (changed) map.Entries[i] = entry;
            }
            return log;
        }

        private static string Show(string id) => string.IsNullOrEmpty(id) ? "(empty)" : id;
    }
}
