#if WAGENHEIMER_DEBUGKIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;
using Wagenheimer.DebugKit;

namespace Wagenheimer.NativeSocial.UI
{
    public partial class NativeSocialDebugOverlay
    {
        // Filter and Search for Achievements
        private string _searchFilter = "";
        private string _platformFilter = "All"; // All, Android, iOS, Steam
        private string _statusFilter = "All";   // All, InProgress, Completed
        private VisualElement _achievementsContainer;
        private Label _achCountBadge;

        private void BuildAchievementsSection(VisualElement parent)
        {
            // Collapsible (collapsed by default) so the Live Event Log stays visible while testing buttons.
            var card = DebugUi.Card(parent);
            var foldout = new Foldout { text = "Achievements Explorer & Interactive Tester", value = false };
            foldout.style.color = DebugUi.Cyan;
            foldout.style.unityFontStyleAndWeight = FontStyle.Bold;
            card.Add(foldout);

            var content = new VisualElement();
            content.style.marginTop = 6;
            content.style.color = DebugUi.Text;
            content.style.unityFontStyleAndWeight = FontStyle.Normal;
            foldout.Add(content);

            DebugUi.Label(content, "Click actions to test live reports & progress", 10, DebugUi.Muted);
            _achCountBadge = DebugUi.Label(content, "0 items", 9.5f, DebugUi.Cyan);
            _achCountBadge.style.marginBottom = 6;

            var searchField = new TextField("Search") { value = _searchFilter };
            searchField.style.marginBottom = 6;
            searchField.labelElement.style.minWidth = 50;
            searchField.labelElement.style.color = DebugUi.Text;
            searchField.RegisterValueChangedCallback(evt =>
            {
                _searchFilter = evt.newValue ?? "";
                RefreshAchievementsList();
            });
            content.Add(searchField);

            DebugUi.Filters(content, new[] { "All", "Android", "iOS", "Steam" }, _platformFilter, SetPlatformFilter);

            var status = _statusFilter == "Completed" ? "Done" : _statusFilter == "InProgress" ? "In Progress" : "Any status";
            DebugUi.Filters(content, new[] { "Any status", "Done", "In Progress" }, status,
                choice => SetStatusFilter(choice == "Done" ? "Completed" : choice == "In Progress" ? "InProgress" : "All"));

            _achievementsContainer = new VisualElement();
            content.Add(_achievementsContainer);
        }

        private void SetPlatformFilter(string platform)
        {
            _platformFilter = platform;
            RefreshAchievementsList();
        }

        private void SetStatusFilter(string status)
        {
            _statusFilter = status;
            RefreshAchievementsList();
        }

        private void RefreshAchievementsList()
        {
            if (_achievementsContainer == null) return;
            _achievementsContainer.Clear();

            var entries = GatherAllAchievementEntries();
            int displayedCount = 0;

            foreach (var item in entries)
            {
                // Apply Search
                if (!string.IsNullOrEmpty(_searchFilter))
                {
                    bool match = item.LocId.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 item.Title.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (!string.IsNullOrEmpty(item.AndroidId) && item.AndroidId.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (!string.IsNullOrEmpty(item.AppleId) && item.AppleId.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (!string.IsNullOrEmpty(item.SteamStat) && item.SteamStat.IndexOf(_searchFilter, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!match) continue;
                }

                // Apply Platform Filter
                if (_platformFilter == "Android" && string.IsNullOrEmpty(item.AndroidId)) continue;
                if (_platformFilter == "iOS" && string.IsNullOrEmpty(item.AppleId)) continue;
                if (_platformFilter == "Steam" && string.IsNullOrEmpty(item.SteamStat)) continue;

                // Progress state
                if (!_simProgressMap.TryGetValue(item.LocId, out var sim))
                {
                    sim = new SimProgress { Total = item.TotalSteps > 0 ? item.TotalSteps : 100 };
                    _simProgressMap[item.LocId] = sim;
                }

                // Status Filter
                if (_statusFilter == "Completed" && !sim.Completed) continue;
                if (_statusFilter == "InProgress" && sim.Completed) continue;

                displayedCount++;
                _achievementsContainer.Add(BuildAchievementCard(item, sim));
            }

            if (_achCountBadge != null)
            {
                _achCountBadge.text = $"{displayedCount} / {entries.Count} items";
            }

            if (displayedCount == 0)
                DebugUi.Label(_achievementsContainer, "No matching achievements found.", 10, DebugUi.Muted);
        }

        private VisualElement BuildAchievementCard(AchievementItemView item, SimProgress sim)
        {
            var card = DebugUi.Card(null);
            DebugUi.Border(card, sim.Completed ? DebugUi.Green : DebugUi.BorderColor);

            // Title & Status Badge
            var titleRow = new VisualElement();
            titleRow.style.flexDirection = FlexDirection.Row;
            titleRow.style.justifyContent = Justify.SpaceBetween;
            titleRow.style.alignItems = Align.Center;

            var titleLbl = DebugUi.Label(titleRow, item.Title, 11, sim.Completed ? DebugUi.Green : Color.white);
            titleLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLbl.style.flexShrink = 1;

            var statusBadge = DebugUi.Label(titleRow, sim.Completed ? "COMPLETED" : $"{sim.Current}/{sim.Total}",
                9.5f, sim.Completed ? DebugUi.Green : DebugUi.Cyan);
            statusBadge.style.unityFontStyleAndWeight = FontStyle.Bold;
            statusBadge.style.marginLeft = 6;
            card.Add(titleRow);

            // Subtitle / IDs
            var metaRow = DebugUi.ButtonRow(card);
            DebugUi.Label(metaRow, $"LocID: {item.LocId}", 9.5f, DebugUi.Muted).style.marginRight = 8;

            if (!string.IsNullOrEmpty(item.AndroidId)) AddIdTag(metaRow, "GPGS", item.AndroidId);
            if (!string.IsNullOrEmpty(item.AppleId))
            {
                AddIdTag(metaRow, "iOS", item.AppleId);
                // Detect UUID format (contains hyphens) and show warning with swap button
                if (item.AppleId.Contains("-"))
                {
                    DebugUi.Label(metaRow, "\u26a0 UUID", 9, DebugUi.Red);
                    DebugUi.Button(metaRow, "Use Identifier", () =>
                    {
                        AddLog($"Swap requested for iOS ID of {item.LocId}.", LogType.Log);
                    }, DebugButtonStyle.Mini);
                }
            }
            if (!string.IsNullOrEmpty(item.SteamStat)) AddIdTag(metaRow, "Steam", item.SteamStat);

            // Progress Bar
            var track = new VisualElement();
            track.style.height = 4;
            track.style.backgroundColor = DebugUi.ButtonColor;
            DebugUi.Round(track, 2);
            track.style.marginBottom = 6;

            var fill = new VisualElement();
            fill.style.height = 4;
            float percent = sim.Total > 0 ? Mathf.Clamp01((float)sim.Current / sim.Total) * 100f : (sim.Completed ? 100f : 0f);
            fill.style.width = new StyleLength(new Length(percent, LengthUnit.Percent));
            fill.style.backgroundColor = sim.Completed ? DebugUi.Green : DebugUi.Cyan;
            track.Add(fill);
            card.Add(track);

            // Quick Actions Row
            var actRow = DebugUi.ButtonRow(card);

            DebugUi.Button(actRow, "+1 Step", () =>
            {
                int next = sim.Current + 1;
                bool done = next >= sim.Total;
                NativeSocial.Report(item.LocId, 1, next, sim.Total, done);
            }, DebugButtonStyle.Mini);

            DebugUi.Button(actRow, "+5 Steps", () =>
            {
                int next = sim.Current + 5;
                bool done = next >= sim.Total;
                NativeSocial.Report(item.LocId, 5, next, sim.Total, done);
            }, DebugButtonStyle.Mini);

            var unlockBtn = DebugUi.Button(actRow, "Unlock", () =>
            {
                NativeSocial.Report(item.LocId, 0, sim.Total, sim.Total, true);
            }, DebugButtonStyle.Mini);
            unlockBtn.style.color = DebugUi.Green;

            DebugUi.Button(actRow, "Reset", () =>
            {
                sim.Current = 0;
                sim.Completed = false;
                AddLog($"[RESET] In-memory progress for {item.LocId} reset to 0.", LogType.Log);
                RefreshAchievementsList();
            }, DebugButtonStyle.Mini);

            return card;
        }

        private static void AddIdTag(VisualElement parent, string platform, string id)
        {
            var tag = DebugUi.Badge(parent, $"{platform}: {id}", DebugUi.ButtonColor);
            tag.style.alignSelf = Align.Center;
            tag.style.marginRight = 4;
        }

        private struct AchievementItemView
        {
            public string LocId;
            public string Title;
            public string AndroidId;
            public string AppleId;
            public string SteamStat;
            public int TotalSteps;
        }

        private List<AchievementItemView> GatherAllAchievementEntries()
        {
            var result = new Dictionary<string, AchievementItemView>();

            // 1. From loaded AchievementTierMap assets in Resources / scene
            var mapAssets = Resources.FindObjectsOfTypeAll<AchievementTierMap>();
            if (mapAssets != null)
            {
                foreach (var map in mapAssets)
                {
                    if (map.Entries == null) continue;
                    foreach (var entry in map.Entries)
                    {
                        var loc = AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier);
                        string title = ResolveAchievementTitle(entry);

                        result[loc] = new AchievementItemView
                        {
                            LocId = loc,
                            Title = title,
                            AndroidId = entry.GooglePlayId,
                            AppleId = entry.AppleId,
                            SteamStat = entry.SteamStat,
                            TotalSteps = entry.StepsToUnlock > 0 ? entry.StepsToUnlock : 100
                        };
                    }
                }
            }

            // 2. From registered NativeSocial Maps (if any were initialized directly without TierMap)
            if (NativeSocial.AndroidMap != null)
            {
                foreach (var kvp in NativeSocial.AndroidMap)
                {
                    if (!result.TryGetValue(kvp.Key, out var item))
                    {
                        item = new AchievementItemView { LocId = kvp.Key, Title = kvp.Key, TotalSteps = 100 };
                    }
                    item.AndroidId = kvp.Value;
                    result[kvp.Key] = item;
                }
            }

            if (NativeSocial.IosMap != null)
            {
                foreach (var kvp in NativeSocial.IosMap)
                {
                    if (!result.TryGetValue(kvp.Key, out var item))
                    {
                        item = new AchievementItemView { LocId = kvp.Key, Title = kvp.Key, TotalSteps = 100 };
                    }
                    item.AppleId = kvp.Value;
                    result[kvp.Key] = item;
                }
            }

            if (NativeSocial.SteamMap != null)
            {
                foreach (var kvp in NativeSocial.SteamMap)
                {
                    if (!result.TryGetValue(kvp.Key, out var item))
                    {
                        item = new AchievementItemView { LocId = kvp.Key, Title = kvp.Key, TotalSteps = 100 };
                    }
                    item.SteamStat = kvp.Value.Stat ?? kvp.Value.Achievement;
                    result[kvp.Key] = item;
                }
            }

            return result.Values.OrderBy(x => x.LocId).ToList();
        }

        private string ResolveAchievementTitle(AchievementTierEntry entry)
        {
            // Attempt I2 Localization translation via reflection
            if (!string.IsNullOrEmpty(entry.NameTerm))
            {
                string trans = TryGetI2Translation(entry.NameTerm);
                if (!string.IsNullOrEmpty(trans))
                {
                    return $"Trophy {entry.TrophyNumber} - Tier {AchievementTierMap.RomanNumeral(entry.Tier)} - {trans}";
                }
            }

            if (!string.IsNullOrEmpty(entry.DisplayName))
            {
                return $"Trophy {entry.TrophyNumber} - Tier {AchievementTierMap.RomanNumeral(entry.Tier)} - {entry.DisplayName}";
            }

            return $"Trophy {entry.TrophyNumber} - Tier {AchievementTierMap.RomanNumeral(entry.Tier)}";
        }

        private static MethodInfo _i2GetTranslationMethod;
        private static bool _i2Resolved;

        private static string TryGetI2Translation(string term)
        {
            if (!_i2Resolved)
            {
                _i2Resolved = true;
                var locType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("I2.Loc.LocalizationManager"))
                    .FirstOrDefault(t => t != null);
                if (locType != null)
                {
                    _i2GetTranslationMethod = locType.GetMethod("GetTranslation", new[] { typeof(string), typeof(bool), typeof(int), typeof(bool), typeof(bool), typeof(GameObject), typeof(string) })
                                              ?? locType.GetMethod("GetTranslation", new[] { typeof(string) });
                }
            }

            if (_i2GetTranslationMethod != null)
            {
                try
                {
                    var pars = _i2GetTranslationMethod.GetParameters();
                    if (pars.Length == 1)
                        return _i2GetTranslationMethod.Invoke(null, new object[] { term }) as string;
                    if (pars.Length == 7)
                        return _i2GetTranslationMethod.Invoke(null, new object[] { term, true, 0, true, false, null, null }) as string;
                }
                catch (Exception)
                {
                    // I2 is optional and reflected: a mismatched signature just means "no translation",
                    // and the caller falls back to the literal name.
                }
            }

            return null;
        }
    }
}
#endif
