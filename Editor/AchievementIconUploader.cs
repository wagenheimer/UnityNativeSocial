using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wagenheimer.NativeSocial.Editor
{
    /// <summary>
    /// Finds the game's own icon of each achievement for Google Play and Game Center, so a Send also uploads them to AppDeployHub
    /// (which sends them with the next store push). Each store has its own folder because the stores want different art
    /// (Google: 512 px with transparency, Apple: 1024 px opaque). A file matches an achievement by its Steam API name, its name term
    /// or its key (Trophy1_1), case-insensitive, as .png or .jpg.
    /// </summary>
    internal static class AchievementIconUploader
    {
        internal const string GooglePlayStore = "google_play";
        internal const string GameCenterStore = "game_center";

        private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg" };

        /// <summary>One icon to upload: the achievement key, the store and the file on disk.</summary>
        internal readonly struct Upload
        {
            public readonly string Key;
            public readonly string Store;
            public readonly string Path;

            public Upload(string key, string store, string path)
            {
                Key = key;
                Store = store;
                Path = path;
            }
        }

        /// <summary>The stores AppDeployHub keeps rows for on this record: Android → Google Play, Apple records → Game Center, Cross-platform → both.</summary>
        internal static IEnumerable<string> StoresOf(string platform)
        {
            if (StoreRoles.GoogleRank(platform) > StoreRoles.NotASource) yield return GooglePlayStore;
            if (StoreRoles.AppleRank(platform) > StoreRoles.NotASource) yield return GameCenterStore;
        }

        /// <summary>The folder configured for <paramref name="store"/>, or empty.</summary>
        internal static string FolderFor(AchievementTierMap map, string store) =>
            store == GooglePlayStore ? map.GooglePlayIconFolder : map.GameCenterIconFolder;

        /// <summary>Whether any store folder is set, i.e. a Send should also upload icons.</summary>
        internal static bool HasFolders(AchievementTierMap map) =>
            !string.IsNullOrWhiteSpace(map.GooglePlayIconFolder) || !string.IsNullOrWhiteSpace(map.GameCenterIconFolder);

        /// <summary>
        /// The icons to upload to a record of <paramref name="platform"/>, and the keys that have no file in a configured folder.
        /// A store without a folder is skipped silently: its icons are managed on the site.
        /// </summary>
        internal static (List<Upload> Uploads, List<string> Missing) Plan(AchievementTierMap map, string platform, string projectRoot)
        {
            var uploads = new List<Upload>();
            var missing = new List<string>();
            foreach (var store in StoresOf(platform))
            {
                var folder = FolderFor(map, store);
                if (string.IsNullOrWhiteSpace(folder)) continue;

                var files = IndexFolder(Path.IsPathRooted(folder) ? folder : Path.Combine(projectRoot, folder));
                foreach (var entry in map.Entries)
                {
                    var key = AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier);
                    var path = Find(files, entry.SteamAchievement, entry.NameTerm, key);
                    if (path == null) missing.Add($"{key} ({store})");
                    else uploads.Add(new Upload(key, store, path));
                }
            }
            return (uploads, missing);
        }

        /// <summary>Image files of a folder by lower-case name without extension; empty when the folder does not exist.</summary>
        internal static Dictionary<string, string> IndexFolder(string folder)
        {
            var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(folder)) return index;

            foreach (var file in Directory.GetFiles(folder).Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.Ordinal))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                if (!index.ContainsKey(stem)) index[stem] = file;
            }
            return index;
        }

        /// <summary>The first candidate name that has a file.</summary>
        internal static string Find(Dictionary<string, string> files, params string[] names) =>
            names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => files.TryGetValue(n.Trim(), out var path) ? path : null).FirstOrDefault(p => p != null);
    }
}
