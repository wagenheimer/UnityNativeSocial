#if WAGENHEIMER_DEBUGKIT
using UnityEngine;
using UnityEngine.UIElements;
using Wagenheimer.DebugKit;

namespace Wagenheimer.NativeSocial.UI
{
    public partial class NativeSocialDebugOverlay
    {
        // Custom tester fields
        private TextField _locIdInput;
        private IntegerField _deltaInput;
        private IntegerField _currentInput;
        private IntegerField _totalInput;
        private Toggle _completedToggle;

        private TextField _lbIdInput;
        private LongField _scoreInput;

        private void BuildManualDispatcherSection(VisualElement content)
        {
            var card = DebugUi.Card(content, "Manual Command Dispatcher");

            var achTitle = DebugUi.Label(card, "Custom Achievement Report", 10.5f, DebugUi.Cyan);
            achTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            achTitle.style.marginBottom = 4;

            _locIdInput = new TextField("LocID Key") { value = "Trophy1_1" };
            card.Add(_locIdInput);

            // One per line: three labelled fields do not fit side by side on a phone-wide window.
            _deltaInput = new IntegerField("Delta (+)") { value = 1 };
            card.Add(_deltaInput);
            _currentInput = new IntegerField("Current") { value = 1 };
            card.Add(_currentInput);
            _totalInput = new IntegerField("Total") { value = 10 };
            card.Add(_totalInput);

            _completedToggle = new Toggle("Complete Outright") { value = false };
            card.Add(_completedToggle);

            var sendReportBtn = DebugUi.Button(DebugUi.ButtonRow(card), "Dispatch Report()", () =>
            {
                var loc = _locIdInput.value;
                var delta = _deltaInput.value;
                var cur = _currentInput.value;
                var tot = _totalInput.value;
                var comp = _completedToggle.value;

                AddLog($"Manual Report('{loc}', delta={delta}, {cur}/{tot}, comp={comp})", LogType.Log);
                NativeSocial.Report(loc, delta, cur, tot, comp);
            }, DebugButtonStyle.Primary);
            sendReportBtn.style.marginBottom = 10;

            // Leaderboard sub-section
            var lbTitle = DebugUi.Label(card, "Custom Leaderboard Submission", 10.5f, DebugUi.Orange);
            lbTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            lbTitle.style.marginBottom = 4;

            _lbIdInput = new TextField("Leaderboard LocID") { value = "lb_high_score" };
            card.Add(_lbIdInput);

            _scoreInput = new LongField("Score Value") { value = 1000 };
            card.Add(_scoreInput);

            var lbBtnRow = DebugUi.ButtonRow(card);
            DebugUi.Button(lbBtnRow, "Submit Score", () =>
            {
                var loc = _lbIdInput.value;
                var sc = _scoreInput.value;
                NativeSocial.SubmitScore(loc, sc);
            });
            DebugUi.Button(lbBtnRow, "Open UI", () =>
            {
                var loc = _lbIdInput.value;
                NativeSocial.ShowLeaderboardUI(loc);
            });

            // The default theme's field captions are dark, unreadable on the kit's cards.
            card.Query<Label>(className: "unity-base-field__label").ForEach(label => label.style.color = DebugUi.Text);
        }
    }
}
#endif
