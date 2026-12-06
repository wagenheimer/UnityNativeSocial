using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using UnityEditor;
using UnityEditor.UIElements;

using UnityEngine;
using UnityEngine.UIElements;

namespace Wagenheimer.NativeSocial.Editor.UI
{
    /// <summary>
    /// The achievement editor: replaces Unity's raw "Entries" list (one flat wall of fields per tier) with a
    /// card per trophy, a compact row per tier showing the resolved name / earned / not-earned texts and
    /// per-platform + I2 status at a glance, filters and search, and a collapsible edit panel per tier bound
    /// straight to the asset's SerializedProperty. Used by both the AchievementTierMap Inspector and the
    /// Dashboard's Achievements tab, so they can never drift apart.
    ///
    /// Texts come from I2 Localization terms when configured (with literal fallbacks), previewed in the chosen
    /// I2 language — the same resolution the AppDeployHub exporter uses.
    /// </summary>
    internal sealed class AchievementMapEditorView
    {
        private enum Filter { All, MissingSteam, MissingGoogle, MissingApple, MissingI2, Hidden }

        private static readonly HashSet<(int trophy, int tier)> Expanded = new HashSet<(int, int)>();

        public VisualElement Root { get; }

        private readonly AchievementTierMap _map;
        private readonly SerializedObject _so;
        private readonly List<Action> _rowUpdaters = new List<Action>();

        private VisualElement _summary;
        private VisualElement _list;
        private VisualElement _filterChips;
        private Label _dirtyLabel;
        private string _language = I2Bridge.DefaultLanguage;
        private string _search = string.Empty;
        private Filter _filter = Filter.All;

        private void SetFilter(Filter filter)
        {
            _filter = filter;
            RebuildList();
            if (_filterChips != null) UpdateChipStyles(_filterChips);
        }

        public AchievementMapEditorView(AchievementTierMap map)
        {
            _map = map;
            _so = new SerializedObject(map);

            Root = new VisualElement();
            NativeSocialUIStyle.Apply(Root);

            if (I2Bridge.IsAvailable)
            {
                var languages = I2Bridge.GetLanguages();
                if (languages.Count > 0 && !languages.Contains(_language)) _language = languages[0];
            }

            Root.Add(BuildToolbar());
            Root.Add(BuildPlatformsCard());
            Root.Add(BuildSteamModelCard());
            _hubContainer = new VisualElement();
            Root.Add(_hubContainer);
            RebuildHubCard();
            _summary = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, marginBottom = 8 } };
            Root.Add(_summary);
            Root.Add(BuildPointsCard());
            _list = new VisualElement();
            Root.Add(_list);

            Root.TrackSerializedObjectValue(_so, _ => { RefreshSummary(); RefreshPointsStatus(); RefreshSteamHelp(); foreach (var update in _rowUpdaters) update(); });
            Root.schedule.Execute(() => { if (_dirtyLabel != null) _dirtyLabel.style.display = EditorUtility.IsDirty(_map) ? DisplayStyle.Flex : DisplayStyle.None; }).Every(400);

            Refresh();
        }

        // ── Toolbar ──────────────────────────────────────────────────────────────

        private VisualElement BuildToolbar()
        {
            var card = NativeSocialUIStyle.CreateCard($"🏆 {_map.name}",
                "Each trophy tier becomes one achievement on Steam / Google Play / Apple. Names and descriptions come from your I2 Localization terms; the literal fields are only a fallback.");

            var top = Row();
            _dirtyLabel = new Label("● unsaved changes") { style = { color = NativeSocialUIStyle.ColorWarning, fontSize = 10, marginRight = 8, display = DisplayStyle.None } };
            top.Add(new VisualElement { style = { flexGrow = 1 } });
            top.Add(_dirtyLabel);
            top.Add(NativeSocialUIStyle.CreateButton("💾 Save", () => { EditorUtility.SetDirty(_map); AssetDatabase.SaveAssetIfDirty(_map); }, primary: true));
            top.Add(NativeSocialUIStyle.CreateButton("📍 Select asset", () => { Selection.activeObject = _map; EditorGUIUtility.PingObject(_map); }));
            card.Add(top);

            var filters = Row();
            var search = new TextField("Search") { value = _search, style = { flexGrow = 1, minWidth = 160, marginRight = 8 } };
            search.RegisterValueChangedCallback(e => { _search = e.newValue ?? string.Empty; RebuildList(); });
            filters.Add(search);

            if (I2Bridge.IsAvailable)
            {
                var languages = I2Bridge.GetLanguages();
                if (languages.Count > 0)
                {
                    var popup = new PopupField<string>("Preview language", languages, Mathf.Max(0, languages.IndexOf(_language)));
                    popup.RegisterValueChangedCallback(e => { _language = e.newValue; foreach (var update in _rowUpdaters) update(); });
                    filters.Add(popup);
                }
            }
            card.Add(filters);

            if (I2Bridge.IsAvailable)
            {
                var sourceRow = Row();
                var refreshI2 = NativeSocialUIStyle.CreateButton("↻ Refresh from I2", () => { _language = I2Bridge.GetLanguages().Contains(_language) ? _language : I2Bridge.DefaultLanguage; Refresh(); });
                refreshI2.tooltip = "Texts are read live from I2 Localization every time this list is drawn. Press this after editing terms in the I2 window to redraw the list with the current values.";
                sourceRow.Add(refreshI2);
                sourceRow.Add(new Label($"Texts come from I2 Localization ({I2Bridge.GetLanguages().Count} languages), showing \"{_language}\". Each line ends with the term it was read from; [literal] means the typed fallback was used.")
                {
                    style = { flexShrink = 1, flexGrow = 1, whiteSpace = WhiteSpace.Normal, marginLeft = 8, fontSize = 10, color = NativeSocialUIStyle.ColorTextMuted }
                });
                card.Add(sourceRow);
            }

            _filterChips = Row();
            void AddChip(string label, Filter filter)
            {
                var chip = NativeSocialUIStyle.CreateButton(label, () => SetFilter(filter));
                chip.userData = filter;
                _filterChips.Add(chip);
            }
            AddChip("All", Filter.All);
            AddChip("Missing Steam", Filter.MissingSteam);
            AddChip("Missing Google Play", Filter.MissingGoogle);
            AddChip("Missing Apple", Filter.MissingApple);
            AddChip("Missing I2 terms", Filter.MissingI2);
            AddChip("Hidden", Filter.Hidden);
            UpdateChipStyles(_filterChips);
            card.Add(_filterChips);

            var actions = Row();
            var fillBtn = NativeSocialUIStyle.CreateButton("🔗 Fill default term keys", () =>
            {
                var changed = AchievementI2Tools.FillDefaultTermKeys(_map);
                _so.Update();
                Refresh();
                EditorUtility.DisplayDialog("Term keys", changed == 0 ? "Every entry already has its I2 term keys." : $"Set {changed} empty term key(s) to the default convention (trophy{{N}}, Achievements/Trophy{{N}}_{{tier}}/Earned, .../NotEarned).", "OK");
            });
            fillBtn.tooltip = "Fills empty term-key fields: name = trophy{N} (your existing term), earned/not-earned = Achievements/Trophy{N}_{tier}/Earned | NotEarned.";
            actions.Add(fillBtn);

            var genBtn = NativeSocialUIStyle.CreateButton("🛠 Generate missing I2 terms", GenerateMissingTerms, primary: true);
            genBtn.SetEnabled(I2Bridge.IsAvailable);
            genBtn.tooltip = I2Bridge.IsAvailable
                ? "Creates, in your I2 language source, every configured term that doesn't exist yet — English text only, never overwriting an existing translation."
                : "I2 Localization was not found in this project.";
            actions.Add(genBtn);

            _exportHubButton = NativeSocialUIStyle.CreateButton("⬆ Export for AppDeployHub", () =>
                AchievementExchangeExporter.ExportToFile(_map, PlayerSettings.productName, _language));
            actions.Add(_exportHubButton);
            _exportSteamButton = NativeSocialUIStyle.CreateButton("🎮 Export Steam pack", () => SteamPackExporter.ExportWithDialog(_map));
            _exportSteamButton.tooltip = "Writes the CSV files and icons for the Steamworks Bulk Import/Export tab, plus the list of stats to create by hand.";
            actions.Add(_exportSteamButton);
            RefreshPlatformButtons();
            actions.Add(NativeSocialUIStyle.CreateButton("➕ Add trophy", AddTrophy));
            card.Add(actions);

            if (!I2Bridge.IsAvailable)
                card.Add(NativeSocialUIStyle.CreateCallout("I2 Localization not found in this project — only the literal text fields are used. Install I2 to drive names/descriptions from localization terms.", AuditSeverity.Warning));

            return card;

            VisualElement Row() => new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center, marginTop = 6 } };
        }

        private void UpdateChipStyles(VisualElement chips)
        {
            foreach (var child in chips.Children())
            {
                if (child is not Button b || b.userData is not Filter f) continue;
                b.RemoveFromClassList("ns-btn-primary");
                b.RemoveFromClassList("ns-btn-secondary");
                b.AddToClassList(f == _filter ? "ns-btn-primary" : "ns-btn-secondary");
            }
        }

        // Platforms
        private Button _exportHubButton;
        private Button _exportSteamButton;

        private VisualElement BuildPlatformsCard()
        {
            var card = NativeSocialUIStyle.CreateCard("🌐 Platforms and services",
                "Choose the stores this game ships achievements on. A disabled store receives nothing and the audit stops asking for its IDs. AppDeployHub only publishes to Google Play and Game Center; Steam uses the Steam pack export.");

            var platforms = new EnumFlagsField("Stores", _map.Platforms);
            platforms.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(_map, "Change achievement stores");
                _map.Platforms = (AchievementPlatforms)evt.newValue;
                EditorUtility.SetDirty(_map);
                OnPlatformsChanged();
            });
            card.Add(platforms);

            var hub = new Toggle("Use AppDeployHub") { value = _map.UseAppDeployHub };
            hub.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(_map, "Toggle AppDeployHub");
                _map.UseAppDeployHub = evt.newValue;
                EditorUtility.SetDirty(_map);
                OnPlatformsChanged();
            });
            card.Add(hub);

            var appId = new TextField("Steam App ID") { value = _map.SteamAppId, tooltip = "Prefix of the CSV file names in the Steam pack." };
            appId.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(_map, "Change Steam App ID");
                _map.SteamAppId = evt.newValue;
                EditorUtility.SetDirty(_map);
            });
            card.Add(appId);

            var icons = new TextField("Steam icon folder") { value = _map.IconFolder, tooltip = "Project folder with one <SteamAchievement>.png per achievement." };
            icons.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(_map, "Change icon folder");
                _map.IconFolder = evt.newValue;
                EditorUtility.SetDirty(_map);
            });
            card.Add(icons);

            return card;
        }

        private void OnPlatformsChanged()
        {
            RefreshPlatformButtons();
            RebuildHubCard();
        }

        private void RefreshPlatformButtons()
        {
            if (_exportHubButton != null)
                _exportHubButton.style.display = _map.ShowsAppDeployHub ? DisplayStyle.Flex : DisplayStyle.None;
            if (_exportSteamButton != null)
                _exportSteamButton.style.display = _map.Targets(AchievementPlatforms.Steam) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ── Steam unlock model ───────────────────────────────────────────────────

        private Label _steamModelHelp;

        private VisualElement BuildSteamModelCard()
        {
            var card = NativeSocialUIStyle.CreateCard("🎮 Steam unlock model",
                "Steam can unlock a tier two ways. \"Stat threshold\" keeps the legacy Storm Tale 2 behavior: the game only writes the Steam stat (e.g. Trophy1_1_Status) and you configure each achievement on the Steamworks partner site to unlock when that stat reaches the tier value - the game never calls SetAchievement. \"Explicit achievement\" unlocks it from the game when the tier is completed.");

            card.Add(new PropertyField(_so.FindProperty("SteamDefaultUnlockMode"), "Unlock model"));
            var absField = new PropertyField(_so.FindProperty("SteamSetStatAbsolute"), "Write stat as absolute counter");
            absField.tooltip = "When enabled, NativeSocial writes the exact cumulative total from save data (current) to Steam (SetStat(stat, current)). When disabled, it increments by delta.";
            card.Add(absField);

            _steamModelHelp = new Label { style = { whiteSpace = WhiteSpace.Normal, marginTop = 6, fontSize = 10, color = NativeSocialUIStyle.ColorTextMuted } };
            card.Add(_steamModelHelp);
            RefreshSteamHelp();

            return card;
        }

        private void RefreshSteamHelp()
        {
            if (_steamModelHelp == null) return;

            var modeProp = _so.FindProperty("SteamDefaultUnlockMode");
            var absoluteProp = _so.FindProperty("SteamSetStatAbsolute");
            var mode = (SteamUnlockMode)(modeProp != null ? modeProp.enumValueIndex : (int)SteamUnlockMode.ExplicitAchievement);
            var absolute = absoluteProp != null && absoluteProp.boolValue;

            var sb = new StringBuilder();
            if (mode == SteamUnlockMode.StatThreshold)
            {
                sb.AppendLine("⚠️ Stat Threshold: game writes stats only (no SetAchievement). On Steamworks, each achievement must have an unlock rule on its stat threshold.");
            }
            else
            {
                sb.AppendLine("✓ Explicit Achievement (Recommended): on completion the game calls SetAchievement directly. Stats are also updated for Steam overlay progress.");
            }

            if (absolute)
            {
                sb.Append("• Stat value: writes absolute counter (current). Best for games tracking cumulative save totals (idempotent & safe).");
            }
            else
            {
                sb.Append("• Stat value: adds delta to Steam's cached counter. Use only if game does not store cumulative totals.");
            }

            _steamModelHelp.text = sb.ToString();
        }

        // ── AppDeployHub (online) ────────────────────────────────────────────────

        private VisualElement _hubContainer;
        private AppDeployHubClient.AppSummary[] _hubApps = Array.Empty<AppDeployHubClient.AppSummary>();
        private bool _hubAppsRequested;
        private bool _hubBusy;
        private bool _pushGooglePlay;
        private bool _pushGameCenter;

        private void RebuildHubCard()
        {
            _hubContainer.Clear();
            if (_map.ShowsAppDeployHub) _hubContainer.Add(BuildAppDeployHubCard());
        }

        private VisualElement BuildAppDeployHubCard()
        {
            var card = NativeSocialUIStyle.CreateCard("☁ AppDeployHub",
                "Send these achievements straight to AppDeployHub: sign in with your AppDeployHub e-mail and password, pick the app, send. No file to upload and no key to copy. Texts go in English plus every other I2 language that has a real translation.");

            var url = new TextField("Server URL") { value = AppDeployHubSettings.BaseUrl, tooltip = "e.g. https://your-appdeployhub.example.com (https required; plain http only for localhost)" };
            url.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (url.value == AppDeployHubSettings.BaseUrl) return;
                AppDeployHubSettings.BaseUrl = url.value;
                _hubApps = Array.Empty<AppDeployHubClient.AppSummary>();
                _hubAppsRequested = false;
                RebuildHubCard(); // a session belongs to one server, so the signed-in state may change
            });
            card.Add(url);

            if (AppDeployHubSettings.IsSignedIn) AddSignedInRow(card);
            else AddSignInForm(card, url);

            if (AppDeployHubSettings.IsSignedIn)
            {
                if (_hubApps.Length == 0 && !_hubAppsRequested)
                {
                    _hubAppsRequested = true;
                    LoadHubApps();
                }
                AddAppAndSendControls(card);
            }

            return card;
        }

        private void AddSignInForm(VisualElement card, TextField url)
        {
            var email = new TextField("E-mail") { value = AppDeployHubSettings.Email };
            var password = new TextField("Password") { isPasswordField = true, tooltip = "Used once to sign in. It is never stored or logged." };
            card.Add(email);
            card.Add(password);

            var signIn = NativeSocialUIStyle.CreateButton("🔑 Sign in", null, primary: true);
            signIn.style.marginTop = 6;
            void DoSignIn()
            {
                if (_hubBusy) return;
                AppDeployHubSettings.BaseUrl = url.value;
                var urlError = AppDeployHubClient.ValidateBaseUrl(url.value);
                if (urlError != null) { EditorUtility.DisplayDialog("AppDeployHub", urlError, "OK"); return; }
                if (string.IsNullOrWhiteSpace(email.value) || string.IsNullOrEmpty(password.value))
                {
                    EditorUtility.DisplayDialog("AppDeployHub", "Enter your AppDeployHub e-mail and password.", "OK");
                    return;
                }

                AppDeployHubSettings.Email = email.value;
                var typedPassword = password.value;
                password.value = string.Empty; // never keep the password around

                _hubBusy = true;
                signIn.SetEnabled(false);
                NativeSocialUIStyle.ApplyIconText(signIn, "Signing in…");
                AppDeployHubClient.RunThen(AppDeployHubClient.LoginAsync(email.value, typedPassword), response =>
                {
                    _hubBusy = false;
                    if (!response.Ok)
                    {
                        signIn.SetEnabled(true);
                        NativeSocialUIStyle.ApplyIconText(signIn, "🔑 Sign in");
                        EditorUtility.DisplayDialog("Sign in failed", response.Error ?? "Unknown error.", "OK");
                        return;
                    }

                    var login = AppDeployHubClient.ParseLogin(response.Body);
                    AppDeployHubSettings.StoreToken(login.token);
                    if (!string.IsNullOrEmpty(login.email)) AppDeployHubSettings.Email = login.email;
                    _hubApps = Array.Empty<AppDeployHubClient.AppSummary>();
                    _hubAppsRequested = false;
                    RebuildHubCard();
                });
            }
            signIn.clicked += DoSignIn;
            password.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) DoSignIn();
            });
            card.Add(signIn);

            // CI or an account that can't sign in with a password: paste a studio API key instead.
            var advanced = new Foldout { text = "Advanced: use an API key instead (CI, or an account that can't sign in by password)", value = false, style = { marginTop = 6 } };
            var key = new TextField("API key") { isPasswordField = true, tooltip = "Created in AppDeployHub: Studio > API keys. Stored only in your Editor preferences (or read from the " + AppDeployHubSettings.TokenEnvVar + " environment variable)." };
            advanced.Add(key);
            advanced.Add(NativeSocialUIStyle.CreateButton("Use this key", () =>
            {
                if (string.IsNullOrWhiteSpace(key.value)) return;
                AppDeployHubSettings.BaseUrl = url.value;
                AppDeployHubSettings.StoreToken(key.value);
                _hubApps = Array.Empty<AppDeployHubClient.AppSummary>();
                _hubAppsRequested = false;
                RebuildHubCard();
            }));
            card.Add(advanced);
        }

        private void AddSignedInRow(VisualElement card)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 6 } };
            var who = AppDeployHubSettings.TokenFromEnvironment
                ? $"✔ Using the key from the {AppDeployHubSettings.TokenEnvVar} environment variable"
                : $"✔ Signed in{(string.IsNullOrEmpty(AppDeployHubSettings.Email) ? string.Empty : " as " + AppDeployHubSettings.Email)}";
            row.Add(new Label(who) { style = { flexGrow = 1, color = NativeSocialUIStyle.ColorSuccess } });

            if (!AppDeployHubSettings.TokenFromEnvironment)
            {
                row.Add(NativeSocialUIStyle.CreateButton("Sign out", () =>
                {
                    // Tell the server to drop this machine's key (best effort), then forget it locally either way.
                    AppDeployHubClient.RunThen(AppDeployHubClient.LogoutAsync(), _ => { });
                    AppDeployHubSettings.ClearSession();
                    _hubApps = Array.Empty<AppDeployHubClient.AppSummary>();
                    _hubAppsRequested = false;
                    RebuildHubCard();
                }));
            }
            card.Add(row);
        }

        private void LoadHubApps()
        {
            AppDeployHubClient.RunThen(AppDeployHubClient.GetAppsAsync(), response =>
            {
                if (!response.Ok) { HandleHubError(response); return; }

                _hubApps = AppDeployHubClient.ParseApps(response.Body);
                if (_hubApps.Length == 0)
                {
                    RebuildHubCard();
                    EditorUtility.DisplayDialog("AppDeployHub", "Signed in, but your account has no apps yet. Add the app in AppDeployHub first.", "OK");
                    return;
                }

                // Prefer the saved selection, then the records matching this project's Android/iOS identifiers
                // (plus their sibling store record), then the first game.
                var saved = _hubApps.Where(a => AppDeployHubSettings.AppIds.Contains(a.id)).Select(a => a.id).ToList();
                if (saved.Count == 0)
                {
                    var androidId = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android);
                    var iosId = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS);
                    saved = _hubApps.Where(a => AppDeployHubAppPicker.Identifier(a) is { Length: > 0 } id && (id == androidId || id == iosId)).Select(a => a.id).ToList();
                    if (saved.Count == 0) saved.Add(_hubApps[0].id);
                }
                AppDeployHubSettings.SetApps(AppDeployHubAppPicker.WithSiblings(_hubApps, saved));
                RebuildHubCard();
            });
        }

        /// <summary>Shows a failed call; a 401 means the stored session is dead, so drop it and show the sign-in form again.</summary>
        private void HandleHubError(AppDeployHubClient.Response response)
        {
            if (response.Status == 401 && !AppDeployHubSettings.TokenFromEnvironment)
            {
                AppDeployHubSettings.ClearSession();
                _hubApps = Array.Empty<AppDeployHubClient.AppSummary>();
                _hubAppsRequested = false;
                RebuildHubCard();
            }
            EditorUtility.DisplayDialog("AppDeployHub", response.Error ?? "Unknown error.", "OK");
        }

        private void AddAppAndSendControls(VisualElement card)
        {
            var appRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center, marginTop = 6 } };

            if (_hubApps.Length == 0)
                appRow.Add(new Label(_hubAppsRequested ? "Loading your apps…" : "No apps loaded.") { style = { flexGrow = 1, color = NativeSocialUIStyle.ColorTextMuted } });
            else
                appRow.Add(new Label("Send to (tick every store record of this game — Android receives Google Play achievements, iOS receives Game Center):") { style = { flexGrow = 1, flexShrink = 1, whiteSpace = WhiteSpace.Normal, color = NativeSocialUIStyle.ColorTextMuted } });

            appRow.Add(NativeSocialUIStyle.CreateButton("↻ Refresh apps", () =>
            {
                _hubAppsRequested = true;
                LoadHubApps();
            }));
            card.Add(appRow);

            if (_hubApps.Length > 0)
            {
                var chosen = _hubApps.Where(a => AppDeployHubSettings.AppIds.Contains(a.id)).ToList();
                if (chosen.Count > 0 && !_pickerOpen)
                    card.Add(BuildSelectionSummary(chosen));
                else
                    card.Add(BuildPickerWithDone(chosen.Count > 0));
            }

            card.Add(BuildStoreIconFolders());

            var pushGp = new Toggle("Also queue the Google Play push (creates the achievements on the store)") { value = _pushGooglePlay };
            pushGp.RegisterValueChangedCallback(e => _pushGooglePlay = e.newValue);
            var pushGc = new Toggle("Also queue the Apple Game Center push (creates the achievements on the store)") { value = _pushGameCenter };
            pushGc.RegisterValueChangedCallback(e => _pushGameCenter = e.newValue);
            pushGp.style.marginTop = 6;
            card.Add(pushGp);
            card.Add(pushGc);

            var btnRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center, marginTop = 8 } };
            var sendBtn = NativeSocialUIStyle.CreateButton("☁ Send to AppDeployHub", null, primary: true);
            sendBtn.clicked += () => SendToAppDeployHub(sendBtn);
            btnRow.Add(sendBtn);

            var pullBtn = NativeSocialUIStyle.CreateButton("⬇ Pull from AppDeployHub", null);
            pullBtn.tooltip = "Pulls achievement definitions from AppDeployHub and updates this map with store-generated IDs (Google Play ID and Apple ID).";
            pullBtn.clicked += () => PullFromAppDeployHub(pullBtn);
            btnRow.Add(pullBtn);

            var iconsBtn = NativeSocialUIStyle.CreateButton("🖼 Upload icons", null);
            iconsBtn.tooltip = "Uploads only the icons from the Google Play / Game Center icon folders to the selected apps (the achievements must already be in AppDeployHub).";
            iconsBtn.clicked += () => UploadIconsOnly(iconsBtn);
            btnRow.Add(iconsBtn);

            card.Add(btnRow);
        }

        private VisualElement BuildStoreIconFolders()
        {
            var box = new VisualElement { style = { marginTop = 6 } };
            box.Add(StoreIconFolderField("Google Play icon folder", () => _map.GooglePlayIconFolder, v => _map.GooglePlayIconFolder = v,
                "Project folder with the 512x512 Google Play icons, named by Steam API name, name term or key. Uploaded on every Send."));
            box.Add(StoreIconFolderField("Game Center icon folder", () => _map.GameCenterIconFolder, v => _map.GameCenterIconFolder = v,
                "Project folder with the 1024x1024 opaque Game Center icons, named by Steam API name, name term or key. Uploaded on every Send."));
            return box;
        }

        private TextField StoreIconFolderField(string label, Func<string> get, Action<string> set, string tooltip)
        {
            var field = new TextField(label) { value = get(), tooltip = tooltip };
            field.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(_map, "Change " + label);
                set(evt.newValue);
                EditorUtility.SetDirty(_map);
            });
            return field;
        }

        private bool _pickerOpen;

        /// <summary>The apps already chosen, compact; one button reopens the full list to change them.</summary>
        private VisualElement BuildSelectionSummary(List<AppDeployHubClient.AppSummary> chosen)
        {
            var box = new VisualElement { style = { marginTop = 6 } };
            box.Add(new Label("Sending to:") { style = { color = NativeSocialUIStyle.ColorTextMuted } });
            foreach (var app in chosen)
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 3, flexShrink = 0 } };
                row.Add(AppDeployHubAppPicker.CreateBadge(app));
                row.Add(new Label($"{app.name}  ·  {AppDeployHubAppPicker.Identifier(app)}  ·  {AppDeployHubAppPicker.StoreLabel(app)}") { style = { flexShrink = 1, color = NativeSocialUIStyle.ColorText } });
                box.Add(row);
            }
            foreach (var line in DescribeStoreRoles(chosen))
                box.Add(new Label(line.Text) { style = { marginTop = 4, whiteSpace = WhiteSpace.Normal, color = line.Warning ? NativeSocialUIStyle.ColorWarning : NativeSocialUIStyle.ColorTextMuted } });

            var change = NativeSocialUIStyle.CreateButton("Change…", () => { _pickerOpen = true; RebuildHubCard(); });
            change.style.marginTop = 4;
            change.style.alignSelf = Align.FlexStart;
            box.Add(change);
            return box;
        }

        /// <summary>What each chosen app is the source of, and where two selected records overlap, so the outcome of a pull is visible before it runs.</summary>
        private static IEnumerable<(string Text, bool Warning)> DescribeStoreRoles(List<AppDeployHubClient.AppSummary> chosen)
        {
            var google = chosen.Where(a => StoreRoles.GoogleRank(a.platform) > 0).OrderByDescending(a => StoreRoles.GoogleRank(a.platform)).ToList();
            var apple = chosen.Where(a => StoreRoles.AppleRank(a.platform) > 0).OrderByDescending(a => StoreRoles.AppleRank(a.platform)).ToList();

            yield return ("Google Play IDs are read from: " + (google.Count == 0 ? "none selected" : google[0].name + " (" + AppDeployHubAppPicker.PlatformLabel(google[0]) + ")"), google.Count == 0);
            yield return ("Game Center IDs are read from: " + (apple.Count == 0 ? "none selected" : apple[0].name + " (" + AppDeployHubAppPicker.PlatformLabel(apple[0]) + ")"), apple.Count == 0);

            var shared = chosen.Where(a => StoreRoles.GoogleRank(a.platform) == StoreRoles.SharedSource && StoreRoles.AppleRank(a.platform) == StoreRoles.SharedSource).ToList();
            if (shared.Count > 0 && chosen.Count > shared.Count)
                yield return (string.Join(", ", shared.Select(a => a.name)) + " is a Cross-platform record: AppDeployHub keeps rows for BOTH stores on it. On a pull the Android / iOS record always wins over it; on a Send it also receives rows for the other store.", false);

            var dedicatedGoogle = chosen.Count(a => StoreRoles.GoogleRank(a.platform) == StoreRoles.DedicatedSource);
            var dedicatedApple = chosen.Count(a => StoreRoles.AppleRank(a.platform) == StoreRoles.DedicatedSource);
            if (dedicatedGoogle > 1 || dedicatedApple > 1)
                yield return ("Two records of the same store are selected: if they disagree on an ID the first one is kept. Select one per store.", true);
        }

        private VisualElement BuildPickerWithDone(bool hasSelection)
        {
            var box = new VisualElement();
            box.Add(new AppDeployHubAppPicker(_hubApps, AppDeployHubSettings.AppIds, ids => AppDeployHubSettings.SetApps(ids)).Build());
            var done = NativeSocialUIStyle.CreateButton("Done", () => { _pickerOpen = false; RebuildHubCard(); }, primary: true);
            done.style.marginTop = 4;
            done.style.alignSelf = Align.FlexStart;
            box.Add(done);
            return box;
        }

        private void SendToAppDeployHub(Button sendBtn)
        {
            if (_hubBusy) return;

            var targets = _hubApps.Where(a => AppDeployHubSettings.AppIds.Contains(a.id)).ToList();
            if (targets.Count == 0)
            {
                EditorUtility.DisplayDialog("AppDeployHub", "Tick at least one app first (use \"Refresh apps\" if the list is empty).", "OK");
                return;
            }
            if (_map.Entries.Count == 0)
            {
                EditorUtility.DisplayDialog("AppDeployHub", "This map has no achievements to send.", "OK");
                return;
            }

            if (!OfferToCreateMissingTerms()) return;

            var language = I2Bridge.DefaultLanguage;
            var extraLocales = I2Bridge.IsAvailable
                ? _map.Entries.SelectMany(e => AchievementExchangeExporter.BuildLocalizations(_map, e, language)).Select(l => l.locale).Distinct().ToList()
                : new List<string>();

            var targetLines = string.Join("\n", targets.Select(t => $"• {t.name} — {AppDeployHubAppPicker.PlatformLabel(t)} ({AppDeployHubAppPicker.StoreLabel(t)})"));
            var message = $"Send {_map.Entries.Count} tier(s) to:\n{targetLines}\n\n" +
                          $"Texts: {language}" + (extraLocales.Count > 0 ? $" + {extraLocales.Count} other language(s) ({string.Join(", ", extraLocales)})" : " only") + ".\n" +
                          "This creates or updates the achievement rows in AppDeployHub (matched by key). Nothing is deleted.";
            var sharedTargets = targets.Where(t => StoreRoles.GoogleRank(t.platform) == StoreRoles.SharedSource && StoreRoles.AppleRank(t.platform) == StoreRoles.SharedSource).ToList();
            if (sharedTargets.Count > 0 && targets.Count > sharedTargets.Count)
                message += "\n\n" + string.Join(", ", sharedTargets.Select(t => t.name)) + " is a Cross-platform record, so it receives BOTH Google Play and Game Center rows, " +
                           "not only the store of its own platform.";
            if (_pushGooglePlay || _pushGameCenter)
                message += "\n\n⚠ You also chose to QUEUE A STORE PUSH: " +
                           string.Join(" and ", new[] { _pushGooglePlay ? "Google Play" : null, _pushGameCenter ? "Apple Game Center" : null }.Where(x => x != null)) +
                           " — that creates the achievements for real on the store console.";
            if (!EditorUtility.DisplayDialog("Send to AppDeployHub", message, "Send", "Cancel")) return;

            var json = AchievementExchangeExporter.BuildJson(_map, PlayerSettings.productName, AchievementExchangeExporter.LocaleFor(language), language);
            var plans = targets.ToDictionary(t => t.id, t => AchievementIconUploader.Plan(_map, t.platform, ProjectRoot));

            RunHubFlow(sendBtn, "☁ Send to AppDeployHub", "Sending…", SendFlowAsync(targets, json, plans, _pushGooglePlay, _pushGameCenter),
                "Nothing is pushed to a store unless you ticked the push boxes: open the app's Achievements page in AppDeployHub to review and push.");
        }

        private static string ProjectRoot => System.IO.Path.GetDirectoryName(Application.dataPath);

        private void UploadIconsOnly(Button iconsBtn)
        {
            if (_hubBusy) return;

            var targets = _hubApps.Where(a => AppDeployHubSettings.AppIds.Contains(a.id)).ToList();
            if (targets.Count == 0 || !AchievementIconUploader.HasFolders(_map))
            {
                EditorUtility.DisplayDialog("AppDeployHub", "Tick at least one app and set the Google Play and/or Game Center icon folder first.", "OK");
                return;
            }

            var plans = targets.ToDictionary(t => t.id, t => AchievementIconUploader.Plan(_map, t.platform, ProjectRoot));
            var total = plans.Values.Sum(p => p.Uploads.Count);
            if (!EditorUtility.DisplayDialog("Upload icons", $"Upload {total} icon(s) to {targets.Count} app(s)? They replace the current images and go to the store with the next push.", "Upload", "Cancel")) return;

            RunHubFlow(iconsBtn, "🖼 Upload icons", "Uploading…", UploadIconsFlowAsync(targets, plans), "Push the achievements to send the new icons to the stores.");
        }

        /// <summary>Runs one AppDeployHub flow with the button disabled and shows its report in one dialog; a dead session (401) shows the sign-in form.</summary>
        private void RunHubFlow(Button button, string idleText, string busyText, System.Threading.Tasks.Task<HubFlowResult> flow, string footer)
        {
            _hubBusy = true;
            button.SetEnabled(false);
            NativeSocialUIStyle.ApplyIconText(button, busyText);
            AppDeployHubClient.RunThen(flow, result =>
            {
                _hubBusy = false;
                button.SetEnabled(true);
                NativeSocialUIStyle.ApplyIconText(button, idleText);
                if (result == null)
                {
                    EditorUtility.DisplayDialog("AppDeployHub", "The request failed unexpectedly; see the Console.", "OK");
                    return;
                }
                if (result.Unauthorized.HasValue)
                {
                    HandleHubError(result.Unauthorized.Value);
                    return;
                }
                EditorUtility.DisplayDialog("AppDeployHub", string.Join("\n\n", result.Report) + "\n\n" + footer, "OK");
            });
        }

        private sealed class HubFlowResult
        {
            public readonly List<string> Report = new List<string>();
            public AppDeployHubClient.Response? Unauthorized;
        }

        private static bool IsDeadSession(AppDeployHubClient.Response response) => response.Status == 401 && !AppDeployHubSettings.TokenFromEnvironment;

        /// <summary>
        /// Imports into every selected app, then uploads the icons, then queues the store push. The push goes last on purpose: queued with the
        /// import it could leave before the icons arrive. The second import changes nothing; it only queues the push.
        /// </summary>
        private static async System.Threading.Tasks.Task<HubFlowResult> SendFlowAsync(List<AppDeployHubClient.AppSummary> targets, string json,
            Dictionary<string, (List<AchievementIconUploader.Upload> Uploads, List<string> Missing)> plans, bool pushGooglePlay, bool pushGameCenter)
        {
            var result = new HubFlowResult();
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

            var icons = await UploadIconsFlowAsync(imported, plans);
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

        private static async System.Threading.Tasks.Task<HubFlowResult> UploadIconsFlowAsync(List<AppDeployHubClient.AppSummary> targets,
            Dictionary<string, (List<AchievementIconUploader.Upload> Uploads, List<string> Missing)> plans)
        {
            var result = new HubFlowResult();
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

        private void PullFromAppDeployHub(Button pullBtn)
        {
            if (_hubBusy) return;

            var targets = _hubApps.Where(a => AppDeployHubSettings.AppIds.Contains(a.id)).ToList();
            if (targets.Count == 0)
            {
                EditorUtility.DisplayDialog("AppDeployHub", "Tick at least one app first (use \"Refresh apps\" if the list is empty).", "OK");
                return;
            }

            _hubBusy = true;
            pullBtn.SetEnabled(false);
            NativeSocialUIStyle.ApplyIconText(pullBtn, "Pulling…");
            PullNext(targets, 0, pullBtn, new AchievementPull(_map.Entries.Select(e => (AchievementTierMap.LocId(e.TrophyNumber, e.Tier), e.GooglePlayId, e.AppleId))));
        }

        private void PullNext(List<AppDeployHubClient.AppSummary> targets, int index, Button pullBtn, AchievementPull state)
        {
            if (index >= targets.Count)
            {
                var currentIds = _map.Entries.Select(e => (AchievementTierMap.LocId(e.TrophyNumber, e.Tier), e.GooglePlayId, e.AppleId)).ToList();
                var gpUpdated = state.CountGoogleChanges(currentIds);
                var gcUpdated = state.CountAppleChanges(currentIds);

                _hubBusy = false;
                pullBtn.SetEnabled(true);
                NativeSocialUIStyle.ApplyIconText(pullBtn, "⬇ Pull from AppDeployHub");

                if (gpUpdated > 0 || gcUpdated > 0)
                {
                    EditorUtility.SetDirty(_map);
                    AssetDatabase.SaveAssetIfDirty(_map);
                    Refresh();
                }

                int missingGp = _map.Entries.Count(e => string.IsNullOrEmpty(e.GooglePlayId));
                int missingGc = _map.Entries.Count(e => string.IsNullOrEmpty(e.AppleId));
                int totalEntries = _map.Entries.Count;

                Debug.Log($"<color=#4CAF50><b>[NativeSocial]</b></color> <b>Pull Concluído</b> de {targets.Count} app(s):\n" +
                          $" • Google Play IDs (Android): {totalEntries - missingGp}/{totalEntries} preenchidos (+{gpUpdated} atualizados)\n" +
                          $" • Apple Game Center IDs (iOS/macOS): {totalEntries - missingGc}/{totalEntries} preenchidos (+{gcUpdated} atualizados)");

                if (missingGp > 0)
                {
                    var missingNames = _map.Entries.Where(e => string.IsNullOrEmpty(e.GooglePlayId))
                        .Select(e => $"{AchievementTierMap.LocId(e.TrophyNumber, e.Tier)} ({e.DisplayName})");
                    Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> ⚠ <b>{missingGp} conquista(s) sem GooglePlayId:</b>\n" +
                                     string.Join(", ", missingNames) +
                                     "\n\n<i>Dica: Se você importou o CSV/ZIP no Google Play Console, clique em 'Sincronizar Google Play' na página do jogo no AppDeployHub web para que ele importe os IDs gerados pelo Google e possa enviá-los ao Unity.</i>");
                }

                if (missingGc > 0)
                {
                    var missingNames = _map.Entries.Where(e => string.IsNullOrEmpty(e.AppleId))
                        .Select(e => $"{AchievementTierMap.LocId(e.TrophyNumber, e.Tier)} ({e.DisplayName})");
                    Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> ⚠ <b>{missingGc} conquista(s) sem Apple Game Center ID:</b>\n" +
                                     string.Join(", ", missingNames) +
                                     "\n\n<i>Dica: Assegure-se de que o ID do Game Center está cadastrado no App Store Connect e no AppDeployHub.</i>");
                }

                string summaryMsg = $"Sincronização concluída com sucesso de {targets.Count} app(s)!\n\n" +
                                   $"• Google Play IDs (Android): {totalEntries - missingGp}/{totalEntries} (novos: +{gpUpdated})\n" +
                                   $"• Apple IDs (iOS/macOS): {totalEntries - missingGc}/{totalEntries} (novos: +{gcUpdated})";

                if (state.Conflicts.Count > 0)
                {
                    var conflictText = string.Join("\n", state.Conflicts.Take(5));
                    Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> ⚠ {state.Conflicts.Count} conflito(s): apps do MESMO tipo devolveram IDs diferentes (o primeiro foi mantido):\n{conflictText}");
                    summaryMsg += $"\n\n⚠ {state.Conflicts.Count} conflito(s): dois apps do mesmo tipo devolveram IDs diferentes para a mesma conquista (o primeiro foi mantido). " +
                                  "Selecione só UM app por loja (o mapa guarda um ID por conquista).";
                }

                if (state.IgnoredResourceIds > 0)
                {
                    Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> ⚠ O AppDeployHub devolveu {state.IgnoredResourceIds} id(s) da Apple em formato UUID (id interno do App Store Connect). Foram IGNORADOS: o Game Center usa o Achievement ID (a chave, ex.: Trophy1_1).");
                    summaryMsg += $"\n\nℹ {state.IgnoredResourceIds} id(s) da Apple vieram como UUID (id interno do App Store Connect) e foram ignorados: o Game Center usa o Achievement ID (a chave do mapa).";
                }

                if (missingGp > 0)
                {
                    summaryMsg += $"\n\n⚠ Atenção: {missingGp} conquista(s) continuam sem ID do Google Play (Android).";
                }
                if (missingGc > 0)
                {
                    summaryMsg += $"\n\n⚠ Atenção: {missingGc} conquista(s) continuam sem ID da Apple (Game Center).";
                }

                EditorUtility.DisplayDialog("AppDeployHub - Pull", summaryMsg, "OK");
                return;
            }

            var target = targets[index];
            Debug.Log($"<color=#2196F3><b>[NativeSocial]</b></color> Baixando achievements do app: <b>{target.name}</b> ({target.id}) [Plataforma: {target.platform}]...");

            AppDeployHubClient.RunThen(
                AppDeployHubClient.GetAchievementsAsync(target.id),
                response =>
                {
                    if (response.Ok)
                    {
                        var file = AppDeployHubClient.ParseExchangeFile(response.Body);
                        if (file?.entries != null)
                        {
                            bool isAndroid = string.Equals(target.platform, "Android", StringComparison.OrdinalIgnoreCase);
                            bool isApple = string.Equals(target.platform, "iOS", StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(target.platform, "MacOS", StringComparison.OrdinalIgnoreCase) ||
                                           string.Equals(target.platform, "Universal", StringComparison.OrdinalIgnoreCase);

                            int hubTotal = file.entries.Length;
                            int hubWithGp = file.entries.Count(e => !string.IsNullOrEmpty(e.googlePlayId));
                            int hubWithGc = file.entries.Count(e => !string.IsNullOrEmpty(e.appleId));

                            string platformDetail = isAndroid ? $" • Google Play IDs (Android): {hubWithGp}/{hubTotal}" :
                                                    isApple ? $" • Apple Game Center IDs (iOS/macOS): {hubWithGc}/{hubTotal}" :
                                                    $" • Google Play IDs (Android): {hubWithGp}/{hubTotal}\n • Apple Game Center IDs (iOS/macOS): {hubWithGc}/{hubTotal}";

                            Debug.Log($"<color=#2196F3><b>[NativeSocial]</b></color> AppDeployHub retornou {hubTotal} achievements para <b>{target.name}</b> [{target.platform}]:\n{platformDetail}");

                            if (!isApple && hubWithGp < hubTotal)
                            {
                                var missingOnHub = file.entries.Where(e => string.IsNullOrEmpty(e.googlePlayId)).Select(e => e.key);
                                Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> No AppDeployHub (app '{target.name}'), {hubTotal - hubWithGp} achievements estão sem ExternalId do Google Play no servidor:\n" +
                                                 string.Join(", ", missingOnHub));
                            }
                            if (!isAndroid && hubWithGc < hubTotal)
                            {
                                var missingOnHub = file.entries.Where(e => string.IsNullOrEmpty(e.appleId)).Select(e => e.key);
                                Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> No AppDeployHub (app '{target.name}'), {hubTotal - hubWithGc} achievements estão sem ExternalId da Apple (Game Center) no servidor:\n" +
                                                 string.Join(", ", missingOnHub));
                            }

                            Undo.RecordObject(_map, "Pull Achievements from AppDeployHub");
                            for (int i = 0; i < _map.Entries.Count; i++)
                            {
                                var entry = _map.Entries[i];
                                var key = AchievementTierMap.LocId(entry.TrophyNumber, entry.Tier);
                                var match = file.entries.FirstOrDefault(e =>
                                    string.Equals(e.key, key, StringComparison.OrdinalIgnoreCase));

                                if (match != null)
                                {
                                    bool changed = false;

                                    // Each store reads only the records that really are a source for it (StoreRoles), and a dedicated
                                    // record (Android / iOS / Universal) always beats a shared one (Cross-platform), whatever the order of the selection.
                                    if (state.OwnsGoogle(key, target.name, match.googlePlayId, StoreRoles.GoogleRank(target.platform)) &&
                                        entry.GooglePlayId != match.googlePlayId)
                                    {
                                        Debug.Log($"<color=#4CAF50><b>[NativeSocial]</b></color> Atualizado GooglePlayId de [{key}] '{entry.DisplayName}' ({target.name}): {entry.GooglePlayId ?? "(vazio)"} ➔ <b>{match.googlePlayId}</b>");
                                        entry.GooglePlayId = match.googlePlayId;
                                        changed = true;
                                    }

                                    // The hub may answer with App Store Connect's internal UUID instead of the Achievement ID the game reports
                                    // with; such a value is never written (the in-game id is the key).
                                    var appleId = match.appleId;
                                    if (StoreRoles.LooksLikeStoreResourceId(appleId))
                                    {
                                        state.NoteIgnoredResourceId();
                                        appleId = null;
                                    }

                                    if (state.OwnsApple(key, target.name, appleId, StoreRoles.AppleRank(target.platform)) && entry.AppleId != appleId)
                                    {
                                        Debug.Log($"<color=#4CAF50><b>[NativeSocial]</b></color> Atualizado AppleId de [{key}] '{entry.DisplayName}' ({target.name}): {entry.AppleId ?? "(vazio)"} ➔ <b>{appleId}</b>");
                                        entry.AppleId = appleId;
                                        changed = true;
                                    }

                                    if (match.isIncremental && (!entry.IsIncremental || entry.StepsToUnlock != match.stepsToUnlock))
                                    {
                                        entry.IsIncremental = true;
                                        entry.StepsToUnlock = match.stepsToUnlock;
                                        changed = true;
                                    }
                                    if (changed)
                                    {
                                        _map.Entries[i] = entry;
                                    }
                                }
                                else
                                {
                                    Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> A conquista local [{key}] '{entry.DisplayName}' não foi encontrada no AppDeployHub (app '{target.name}').");
                                }
                            }
                        }
                        else
                        {
                            Debug.LogWarning($"<color=#FFA726><b>[NativeSocial]</b></color> Nenhum achievement retornado pelo AppDeployHub para '{target.name}'.");
                        }

                        PullNext(targets, index + 1, pullBtn, state);
                        return;
                    }

                    Debug.LogError($"<color=#F44336><b>[NativeSocial]</b></color> Falha ao buscar achievements de '{target.name}': {response.Status} - {response.Error}");

                    if (response.Status == 401 && !AppDeployHubSettings.TokenFromEnvironment)
                    {
                        HandleHubError(response);
                        _hubBusy = false;
                        pullBtn.SetEnabled(true);
                        NativeSocialUIStyle.ApplyIconText(pullBtn, "⬇ Pull from AppDeployHub");
                        return;
                    }

                    PullNext(targets, index + 1, pullBtn, state);
                });
        }

        // ── Points ───────────────────────────────────────────────────────────────

        private VisualElement _pointsStatus;
        private int _pointsTarget = AchievementPointsRules.StoreTotalLimit;

        private VisualElement BuildPointsCard()
        {
            var card = NativeSocialUIStyle.CreateCard("⭐ Points",
                "Google Play and Apple Game Center both cap the SUM of all achievements' points at 1000. Apple also wants 1-100 per achievement and Google Play a multiple of 5. Steam has no points.");
            _pointsStatus = new VisualElement();
            card.Add(_pointsStatus);

            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center, marginTop = 6 } };
            var target = new IntegerField("Total to distribute") { value = _pointsTarget, style = { minWidth = 220 } };
            target.tooltip = "The budget split across every tier. Both stores accept at most 1000.";
            target.RegisterValueChangedCallback(e => _pointsTarget = Mathf.Clamp(e.newValue, 5, AchievementPointsRules.StoreTotalLimit));
            target.RegisterCallback<FocusOutEvent>(_ => target.SetValueWithoutNotify(_pointsTarget));
            row.Add(target);
            var distribute = NativeSocialUIStyle.CreateButton("⚖ Auto-distribute points…", DistributePoints, primary: true);
            distribute.tooltip = "Computes new points for every tier so the total fits the budget (multiples of 5, 5-100 each). You see a preview first and can undo with Ctrl+Z.";
            row.Add(distribute);
            card.Add(row);

            RefreshPointsStatus();
            return card;
        }

        private void RefreshPointsStatus()
        {
            if (_pointsStatus == null) return;
            _pointsStatus.Clear();
            var points = _map.Entries.Select(e => e.Points).ToList();
            if (points.Count == 0) return;

            var total = points.Sum();
            var byTier = _map.Entries.GroupBy(e => e.Tier).OrderBy(g => g.Key)
                .Select(g => $"{AchievementTierMap.RomanNumeral(g.Key)}: {g.Count()} × {(g.Min(e => e.Points) == g.Max(e => e.Points) ? g.First().Points.ToString() : $"{g.Min(e => e.Points)}-{g.Max(e => e.Points)}")} = {g.Sum(e => e.Points)}");
            var problem = AchievementPointsRules.Validate(points);

            _pointsStatus.Add(new Label($"Total {total} / {AchievementPointsRules.StoreTotalLimit} points over {points.Count} tiers   ·   per tier  {string.Join("   |   ", byTier)}")
            {
                style = { whiteSpace = WhiteSpace.Normal, color = problem == null ? NativeSocialUIStyle.ColorSuccess : NativeSocialUIStyle.ColorWarning }
            });
            if (problem != null)
                _pointsStatus.Add(NativeSocialUIStyle.CreateCallout("The stores would reject this: " + problem + ". Use \"Auto-distribute points\" to fix it.", AuditSeverity.Warning));
        }

        private void DistributePoints()
        {
            if (_map.Entries.Count == 0) return;

            var choice = EditorUtility.DisplayDialogComplex("Auto-distribute points",
                $"Split {_pointsTarget} points over {_map.Entries.Count} tiers.\n\n" +
                "• Scale current: keeps today's proportions between tiers.\n" +
                "• By tier: higher tiers are worth more (I : II : III = 1 : 2 : 3), all trophies equal.\n\n" +
                "Every value becomes a multiple of 5 between 5 and 100. You'll see a preview before anything changes.",
                "Scale current", "Cancel", "By tier");
            if (choice == 1) return;

            var weights = _map.Entries.Select(e => choice == 0 ? (double)Mathf.Max(1, e.Points) : Mathf.Max(1, e.Tier)).ToList();
            var result = AchievementPointsDistributor.Distribute(weights, _pointsTarget);

            var changed = Enumerable.Range(0, result.Length).Where(i => result[i] != _map.Entries[i].Points).ToList();
            if (changed.Count == 0)
            {
                EditorUtility.DisplayDialog("Auto-distribute points", "Nothing to change: the points already match this distribution.", "OK");
                return;
            }

            var preview = string.Join("\n", changed.Take(8).Select(i => $"• Trophy {_map.Entries[i].TrophyNumber} {AchievementTierMap.RomanNumeral(_map.Entries[i].Tier)}: {_map.Entries[i].Points} → {result[i]}"));
            if (changed.Count > 8) preview += $"\n… and {changed.Count - 8} more";
            if (!EditorUtility.DisplayDialog("Apply new points?",
                    $"Total {_map.Entries.Sum(e => e.Points)} → {result.Sum()} ({changed.Count} tier(s) change).\n\n{preview}", "Apply", "Cancel")) return;

            Undo.RecordObject(_map, "Auto-distribute achievement points");
            for (int i = 0; i < result.Length; i++)
            {
                var entry = _map.Entries[i];
                entry.Points = result[i];
                _map.Entries[i] = entry;
            }
            EditorUtility.SetDirty(_map);
            Refresh();
        }

        // ── Summary ──────────────────────────────────────────────────────────────

        private const string SteamHelp = "Steam: the stat API name for this tier (e.g. Trophy1_1_Status). In \"Stat threshold\" mode Steamworks unlocks the achievement from this stat; in \"Explicit achievement\" mode the game also calls SetAchievement (using \"Steam achievement\", falling back to the stat name when empty).";
        private const string GoogleHelp = "Google Play: the achievement ID Google assigns (looks like CgkI...). Amber just means this tier has none yet - Google creates the ID when the achievement is published in Play Console (push it from AppDeployHub), then it can be filled in here.";
        private const string AppleHelp = "Apple Game Center: the achievement ID of this tier in App Store Connect. Amber just means none is linked yet - it is created when you push from AppDeployHub.";

        private void RefreshSummary()
        {
            _summary.Clear();
            int total = _map.Entries.Count;
            int trophies = _map.Entries.Select(e => e.TrophyNumber).Distinct().Count();

            void Add(string label, int count, string tooltip, Filter? targetFilter = null)
            {
                var severity = total > 0 && count == total ? AuditSeverity.Pass : AuditSeverity.Warning;
                var badge = NativeSocialUIStyle.CreateBadge($"{label} {count}/{total}", severity);
                string filterHint = targetFilter.HasValue && count < total ? "\n\n👉 Clique para filtrar as conquistas pendentes." : "";
                badge.tooltip = tooltip + (count == total ? "\n\nGreen: every tier is done." : "\n\nAmber: still to do for some tiers - not an error, nothing is broken.") + filterHint;
                badge.style.marginRight = 6;
                badge.style.marginBottom = 4;
                if (targetFilter.HasValue)
                {
                    badge.AddToClassList("ns-clickable");
                    badge.RegisterCallback<ClickEvent>(_ => SetFilter(targetFilter.Value));
                }
                _summary.Add(badge);
            }

            var info = NativeSocialUIStyle.CreateBadge($"🏆 {trophies} trophies · {total} tiers", AuditSeverity.Info);
            info.style.marginRight = 6;
            info.style.marginBottom = 4;
            info.AddToClassList("ns-clickable");
            info.RegisterCallback<ClickEvent>(_ => SetFilter(Filter.All));
            info.tooltip = "Clique para mostrar todas as conquistas.";
            _summary.Add(info);

            Add("Steam", _map.Entries.Count(e => !string.IsNullOrEmpty(e.SteamStat)), SteamHelp, Filter.MissingSteam);
            Add("Google Play", _map.Entries.Count(e => !string.IsNullOrEmpty(e.GooglePlayId)), GoogleHelp, Filter.MissingGoogle);
            Add("Apple", _map.Entries.Count(e => !string.IsNullOrEmpty(e.AppleId)), AppleHelp, Filter.MissingApple);

            if (I2Bridge.IsAvailable)
            {
                Add("I2 names", _map.Entries.Count(e => I2Bridge.TermExists(e.NameTerm)), "Tiers whose NAME term exists in I2 Localization.", Filter.MissingI2);
                Add("I2 earned", _map.Entries.Count(e => I2Bridge.TermExists(e.EarnedDescriptionTerm)), "Tiers whose EARNED description term exists in I2 Localization.", Filter.MissingI2);
                Add("I2 not earned", _map.Entries.Count(e => I2Bridge.TermExists(e.NotEarnedDescriptionTerm)), "Tiers whose NOT-EARNED description term exists in I2 Localization.", Filter.MissingI2);
            }

            _summary.Add(new Label("green = done  ·  amber = still to do (not an error). Hover any badge to see what it means.")
            {
                style = { flexBasis = new Length(100, LengthUnit.Percent), fontSize = 10, color = NativeSocialUIStyle.ColorTextMuted }
            });
        }

        // ── List ─────────────────────────────────────────────────────────────────

        private void Refresh()
        {
            _so.Update();
            RefreshSummary();
            RefreshPointsStatus();
            RebuildList();
        }

        private void RebuildList()
        {
            _rowUpdaters.Clear();
            _list.Clear();

            if (_map.Entries.Count == 0)
            {
                _list.Add(NativeSocialUIStyle.CreateCallout("No trophies yet. Use \"➕ Add trophy\" to create the first one.", AuditSeverity.Info));
                return;
            }

            var groups = Enumerable.Range(0, _map.Entries.Count)
                .GroupBy(i => _map.Entries[i].TrophyNumber)
                .OrderBy(g => g.Key);

            int shown = 0;
            foreach (var group in groups)
            {
                var indices = group.Where(i => Matches(_map.Entries[i])).OrderBy(i => _map.Entries[i].Tier).ToList();
                if (indices.Count == 0) continue;
                _list.Add(BuildTrophyCard(group.Key, indices));
                shown++;
            }

            if (shown == 0)
                _list.Add(NativeSocialUIStyle.CreateCallout("No tiers match the current filter/search.", AuditSeverity.Info));

            Root.Bind(_so);
        }

        private bool Matches(AchievementTierEntry e)
        {
            switch (_filter)
            {
                case Filter.MissingSteam when !string.IsNullOrEmpty(e.SteamStat): return false;
                case Filter.MissingGoogle when !string.IsNullOrEmpty(e.GooglePlayId): return false;
                case Filter.MissingApple when !string.IsNullOrEmpty(e.AppleId): return false;
                case Filter.MissingI2 when I2Status(e) == 3: return false;
                case Filter.Hidden when !e.IsHidden: return false;
            }

            if (string.IsNullOrWhiteSpace(_search)) return true;
            var haystack = string.Join(" ", e.TrophyNumber, AchievementTextResolver.Name(_map, e, _language).Text,
                e.SteamStat, e.SteamAchievement, e.GooglePlayId, e.AppleId, e.NameTerm, e.EarnedDescriptionTerm, e.NotEarnedDescriptionTerm);
            return haystack.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>How many of the 3 text fields (name/earned/not earned) resolve from a real I2 term: 0..3.</summary>
        private static int I2Status(AchievementTierEntry e) =>
            (I2Bridge.TermExists(e.NameTerm) ? 1 : 0) + (I2Bridge.TermExists(e.EarnedDescriptionTerm) ? 1 : 0) + (I2Bridge.TermExists(e.NotEarnedDescriptionTerm) ? 1 : 0);

        private VisualElement BuildTrophyCard(int trophyNumber, List<int> indices)
        {
            var first = _map.Entries[indices[0]];

            var card = new VisualElement();
            card.AddToClassList("ns-card");
            card.style.marginBottom = 8;

            var header = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 4 } };
            header.Add(NativeSocialUIStyle.CreateBadge($"#{trophyNumber}", AuditSeverity.Info));
            var title = new Label { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 14, marginLeft = 8, flexGrow = 1 } };
            header.Add(title);
            card.Add(header);

            void UpdateTitle()
            {
                var baseName = AchievementTextResolver.Resolve(first.NameTerm, first.DisplayName, _language);
                title.text = string.IsNullOrEmpty(baseName.Text) ? "(no name yet)" : Regex.Replace(baseName.Text, @"\s+[IVXLCDM]+$", string.Empty);
            }
            UpdateTitle();
            _rowUpdaters.Add(UpdateTitle);

            foreach (var index in indices)
                card.Add(BuildTierRow(index));

            return card;
        }

        private VisualElement BuildTierRow(int index)
        {
            var entryProp = _so.FindProperty("Entries").GetArrayElementAtIndex(index);

            var container = new VisualElement { style = { marginTop = 4 } };
            var row = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row, alignItems = Align.FlexStart, paddingTop = 6, paddingBottom = 6, paddingLeft = 8, paddingRight = 8,
                    backgroundColor = new Color(1f, 1f, 1f, 0.03f), borderLeftWidth = 3
                }
            };
            row.SetRadius(4);

            var tierLabel = new Label { style = { width = 34, unityFontStyleAndWeight = FontStyle.Bold, fontSize = 14, color = NativeSocialUIStyle.ColorPrimary, unityTextAlign = TextAnchor.MiddleLeft } };
            row.Add(tierLabel);

            var textCol = new VisualElement { style = { flexGrow = 1, flexShrink = 1, marginRight = 8 } };
            var nameLabel = new Label { style = { unityFontStyleAndWeight = FontStyle.Bold, whiteSpace = WhiteSpace.Normal } };
            var earnedLabel = new Label { style = { fontSize = 10, whiteSpace = WhiteSpace.Normal, marginTop = 2 } };
            var notEarnedLabel = new Label { style = { fontSize = 10, whiteSpace = WhiteSpace.Normal, marginTop = 1 } };
            textCol.Add(nameLabel);
            textCol.Add(earnedLabel);
            textCol.Add(notEarnedLabel);
            row.Add(textCol);

            var chipCol = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, justifyContent = Justify.FlexEnd, flexShrink = 0, maxWidth = 330 } };
            row.Add(chipCol);

            var editBtn = NativeSocialUIStyle.CreateButton("✎", null);
            editBtn.tooltip = "Edit this tier";
            editBtn.style.marginLeft = 6;
            row.Add(editBtn);
            container.Add(row);

            var key = (_map.Entries[index].TrophyNumber, _map.Entries[index].Tier);
            var panel = BuildEditPanel(index, entryProp);
            panel.style.display = Expanded.Contains(key) ? DisplayStyle.Flex : DisplayStyle.None;
            container.Add(panel);
            editBtn.clicked += () =>
            {
                var open = panel.style.display == DisplayStyle.None;
                panel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                if (open) Expanded.Add(key); else Expanded.Remove(key);
            };

            void Update()
            {
                if (index >= _map.Entries.Count) return;
                var e = _map.Entries[index];
                var name = AchievementTextResolver.Name(_map, e, _language);
                var earned = AchievementTextResolver.Earned(e, _language);
                var notEarned = AchievementTextResolver.NotEarned(e, _language);

                tierLabel.text = AchievementTierMap.RomanNumeral(e.Tier);
                nameLabel.text = $"{(string.IsNullOrEmpty(name.Text) ? "(no name)" : name.Text)}   ·   {e.Points} pts{(e.IsHidden ? "   ·   hidden" : string.Empty)}";
                StyleText(earnedLabel, "✔ Earned: ", earned, _language);
                StyleText(notEarnedLabel, "○ Not earned: ", notEarned, _language);
                nameLabel.tooltip = SourceTooltip(name, _language);

                chipCol.Clear();
                chipCol.Add(Chip("Steam", e.SteamStat, SteamHelp));
                chipCol.Add(Chip("Google", e.GooglePlayId, GoogleHelp));
                chipCol.Add(Chip("Apple", e.AppleId, AppleHelp));
                if (I2Bridge.IsAvailable)
                {
                    int i2 = I2Status(e);
                    var badge = NativeSocialUIStyle.CreateBadge($"I2 {i2}/3", i2 == 3 ? AuditSeverity.Pass : AuditSeverity.Warning);
                    badge.tooltip = $"How many of name / earned / not-earned resolve from a real I2 term (this tier uses: {Describe(e.NameTerm)}, {Describe(e.EarnedDescriptionTerm)}, {Describe(e.NotEarnedDescriptionTerm)}).\nAmber = some text still comes from the literal fallback fields or is missing. Use \"Generate missing I2 terms\".";
                    badge.style.marginLeft = 4;
                    chipCol.Add(badge);
                }

                var complete = !string.IsNullOrEmpty(e.SteamStat) && !string.IsNullOrEmpty(e.GooglePlayId) && !string.IsNullOrEmpty(e.AppleId);
                row.style.borderLeftColor = complete ? NativeSocialUIStyle.ColorSuccess : NativeSocialUIStyle.ColorWarning;
                row.tooltip = complete
                    ? "Linked on Steam, Google Play and Apple."
                    : "Still to link: " + string.Join(", ", new[] { string.IsNullOrEmpty(e.SteamStat) ? "Steam" : null, string.IsNullOrEmpty(e.GooglePlayId) ? "Google Play" : null, string.IsNullOrEmpty(e.AppleId) ? "Apple" : null }.Where(x => x != null)) + ". (Orange bar = not an error, just not finished.)";
            }

            Update();
            _rowUpdaters.Add(Update);
            return container;
        }

        /// <summary>Where a shown text came from, spelled out for the hover tooltip.</summary>
        private static string SourceTooltip(ResolvedText text, string language) => text.Source switch
        {
            TextSource.I2 => $"Read live from I2 Localization: term \"{text.Term}\", language {language}. Edit it in I2 and press \"Refresh from I2\".",
            TextSource.Literal when text.TermUnresolved => $"Literal fallback text typed on this tier: I2 term \"{text.Term}\" has no {language} translation (or doesn't exist). Use \"Generate missing I2 terms\".",
            TextSource.Literal => "Literal fallback text typed on this tier (no I2 term set, or I2 not installed).",
            _ => string.IsNullOrEmpty(text.Term) ? "No text: no I2 term and no literal fallback." : $"No text: I2 term \"{text.Term}\" has no {language} translation and there is no literal fallback."
        };

        private static void StyleText(Label label, string prefix, ResolvedText text, string language)
        {
            label.tooltip = SourceTooltip(text, language);
            if (text.Source == TextSource.Missing)
            {
                label.text = prefix + "(missing)";
                label.style.color = NativeSocialUIStyle.ColorError;
                return;
            }

            label.text = prefix + text.Text + (text.Source == TextSource.Literal && text.TermUnresolved ? "   [literal — term has no translation]" : text.Source == TextSource.Literal ? "   [literal]" : $"   [I2: {text.Term}]");
            label.style.color = text.Source == TextSource.I2 ? NativeSocialUIStyle.ColorTextMuted : NativeSocialUIStyle.ColorWarning;
        }

        private static string Describe(string term) => string.IsNullOrEmpty(term) ? "(no term)" : I2Bridge.TermExists(term) ? term : term + " (not in I2)";

        private static Label Chip(string name, string id, string help)
        {
            var ok = !string.IsNullOrEmpty(id);
            var badge = NativeSocialUIStyle.CreateBadge($"{name} {(ok ? "✔" : "✘")}", ok ? AuditSeverity.Pass : AuditSeverity.Warning);
            badge.tooltip = ok ? $"{name} ID: {id}" : help;
            badge.style.marginLeft = 4;
            badge.style.marginBottom = 2;
            return badge;
        }

        private VisualElement BuildEditPanel(int index, SerializedProperty entryProp)
        {
            var panel = new VisualElement { style = { marginTop = 2, marginLeft = 12, paddingTop = 8, paddingBottom = 8, paddingLeft = 10, paddingRight = 10, backgroundColor = new Color(0f, 0f, 0f, 0.18f) } };
            panel.SetRadius(4);

            void Section(string title, params string[] fields)
            {
                panel.Add(new Label(title) { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 10, color = NativeSocialUIStyle.ColorTextMuted, marginTop = 6 } });
                foreach (var field in fields)
                {
                    var prop = entryProp.FindPropertyRelative(field);
                    if (prop != null) panel.Add(new PropertyField(prop));
                }
            }

            Section("IDENTITY", "TrophyNumber", "Tier", "Points", "IsHidden");
            Section("PLATFORM IDS", "SteamStat", "SteamAchievement", "GooglePlayId", "AppleId");
            Section("I2 LOCALIZATION TERMS (preferred)", "NameTerm", "EarnedDescriptionTerm", "NotEarnedDescriptionTerm");
            Section("LITERAL FALLBACKS (used only when a term is empty or has no translation)", "DisplayName", "EarnedDescription", "NotEarnedDescription");

            var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 8 } };
            buttons.Add(NativeSocialUIStyle.CreateButton("⧉ Duplicate as next tier", () => DuplicateTier(index)));
            buttons.Add(NativeSocialUIStyle.CreateButton("🗑 Remove tier", () => RemoveTier(index)));
            panel.Add(buttons);
            return panel;
        }

        // ── Structural edits ─────────────────────────────────────────────────────

        private void AddTrophy()
        {
            Undo.RecordObject(_map, "Add trophy");
            int next = _map.Entries.Count == 0 ? 1 : _map.Entries.Max(e => e.TrophyNumber) + 1;
            for (int tier = 1; tier <= 3; tier++)
            {
                _map.Entries.Add(new AchievementTierEntry
                {
                    TrophyNumber = next,
                    Tier = tier,
                    Points = tier * 10,
                    NameTerm = AchievementTierMap.DefaultNameTerm(next),
                    EarnedDescriptionTerm = AchievementTierMap.DefaultEarnedTerm(next, tier),
                    NotEarnedDescriptionTerm = AchievementTierMap.DefaultNotEarnedTerm(next, tier)
                });
            }
            EditorUtility.SetDirty(_map);
            Expanded.Add((next, 1));
            Refresh();
        }

        private void DuplicateTier(int index)
        {
            Undo.RecordObject(_map, "Duplicate tier");
            var source = _map.Entries[index];
            int nextTier = _map.Entries.Where(e => e.TrophyNumber == source.TrophyNumber).Max(e => e.Tier) + 1;
            var copy = source;
            copy.Tier = nextTier;
            copy.SteamStat = copy.GooglePlayId = copy.AppleId = string.Empty;
            copy.EarnedDescriptionTerm = AchievementTierMap.DefaultEarnedTerm(copy.TrophyNumber, nextTier);
            copy.NotEarnedDescriptionTerm = AchievementTierMap.DefaultNotEarnedTerm(copy.TrophyNumber, nextTier);
            _map.Entries.Insert(index + 1, copy);
            EditorUtility.SetDirty(_map);
            Expanded.Add((copy.TrophyNumber, nextTier));
            Refresh();
        }

        private void RemoveTier(int index)
        {
            var e = _map.Entries[index];
            if (!EditorUtility.DisplayDialog("Remove tier", $"Remove trophy #{e.TrophyNumber} tier {e.Tier}?", "Remove", "Cancel")) return;
            Undo.RecordObject(_map, "Remove tier");
            _map.Entries.RemoveAt(index);
            EditorUtility.SetDirty(_map);
            Refresh();
        }

        /// <summary>
        /// Before sending, offers to fill empty term keys and create the I2 terms that don't exist yet, so nothing goes
        /// out without text. Returns false when the user cancels the send.
        /// </summary>
        private bool OfferToCreateMissingTerms()
        {
            if (!I2Bridge.IsAvailable) return true;

            var hasEmptyKeys = _map.Entries.Any(e => string.IsNullOrEmpty(e.NameTerm) || string.IsNullOrEmpty(e.EarnedDescriptionTerm) || string.IsNullOrEmpty(e.NotEarnedDescriptionTerm));
            var missing = AchievementI2Tools.FindMissingTerms(_map);
            if (!hasEmptyKeys && missing.Count == 0) return true;

            var choice = EditorUtility.DisplayDialogComplex("Missing I2 terms",
                (hasEmptyKeys ? "Some achievements have no term key set. " : string.Empty) +
                $"{missing.Count} term(s) don't exist in I2 yet, so those achievements would be sent without text.\n\n" +
                "Create them now? Missing keys get the conventional names, terms are created with English text only, and existing translations are never overwritten.",
                "Create and continue", "Cancel", "Send anyway");

            if (choice == 1) return false;
            if (choice == 2) return true;

            AchievementI2Tools.FillDefaultTermKeys(_map);
            AchievementI2Tools.GenerateMissingTerms(_map);
            Refresh();
            return true;
        }

        private void GenerateMissingTerms()
        {
            var missing = AchievementI2Tools.FindMissingTerms(_map);
            if (missing.Count == 0)
            {
                EditorUtility.DisplayDialog("Generate I2 terms", "Every configured term already exists in I2 (or no term keys are set — use \"Fill default term keys\" first).", "OK");
                return;
            }

            var preview = string.Join("\n", missing.Take(8).Select(m => $"• {m.Key}  =  \"{m.Value}\""));
            if (missing.Count > 8) preview += $"\n… and {missing.Count - 8} more";
            if (!EditorUtility.DisplayDialog("Generate missing I2 terms",
                    $"{missing.Count} term(s) don't exist in I2 yet and will be created with ENGLISH text only (other languages stay empty — use I2's translate tools). Existing translations are never overwritten.\n\n{preview}",
                    "Create terms", "Cancel")) return;

            int created = AchievementI2Tools.GenerateMissingTerms(_map);
            Refresh();
            EditorUtility.DisplayDialog("Generate I2 terms", $"Created {created} term(s) in the I2 language source.", "OK");
        }
    }
}
