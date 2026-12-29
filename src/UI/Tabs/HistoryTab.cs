using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using StudyLock.Shared;

namespace StudyLock.UI.Tabs
{
    public class HistoryTab : UserControl
    {
        private readonly bool _zh;
        private ListView _lvHistory;

        public HistoryTab(List<StudyHistoryEntry> history, bool zh)
        {
            _zh = zh;
            BackColor = Theme.BgPrimary;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontBody;
            Dock = DockStyle.Fill;

            BuildUi();
            BindHistory(history);
        }

        private void BuildUi()
        {
            Panel card = new Panel();
            card.BackColor = Theme.BgCard;
            card.Location = new Point(24, 22);
            card.Size = new Size(776, 492);
            Controls.Add(card);

            Label lblTitle = new Label();
            lblTitle.Text = Strings.T(_zh, "過往溫書鎖定紀錄", "Study Session History");
            lblTitle.Font = Theme.FontSection;
            lblTitle.Location = new Point(20, 18);
            lblTitle.AutoSize = true;
            card.Controls.Add(lblTitle);

            _lvHistory = new ListView();
            _lvHistory.Location = new Point(20, 54);
            _lvHistory.Size = new Size(736, 412);
            _lvHistory.View = View.Details;
            _lvHistory.FullRowSelect = true;
            _lvHistory.GridLines = false;
            _lvHistory.BackColor = Theme.BgInput;
            _lvHistory.ForeColor = Theme.TextPrimary;
            _lvHistory.BorderStyle = BorderStyle.FixedSingle;

            _lvHistory.Columns.Add(Strings.T(_zh, "開始時間", "Started"), 148);
            _lvHistory.Columns.Add(Strings.T(_zh, "目標時長", "Target"), 102);
            _lvHistory.Columns.Add(Strings.T(_zh, "實際專注", "Focused"), 102);
            _lvHistory.Columns.Add(Strings.T(_zh, "運作模式", "Mode"), 136);
            _lvHistory.Columns.Add(Strings.T(_zh, "番茄數", "Rounds"), 70);
            _lvHistory.Columns.Add(Strings.T(_zh, "結果", "Outcome"), 154);
            card.Controls.Add(_lvHistory);
        }

        public void BindHistory(List<StudyHistoryEntry> history)
        {
            _lvHistory.Items.Clear();
            if (history == null) return;

            for (int i = 0; i < history.Count; i++)
            {
                StudyHistoryEntry h = history[i];
                DateTime started;
                string startText = IsoTime.TryParse(h.StartedAtIso, out started)
                    ? started.ToString("yyyy-MM-dd HH:mm")
                    : h.StartedAtIso;

                ListViewItem item = new ListViewItem(startText);
                item.SubItems.Add(Strings.FormatDuration(h.TargetSeconds, _zh));
                item.SubItems.Add(Strings.FormatDuration(h.AccumulatedSeconds, _zh));
                item.SubItems.Add(Strings.FormatClockMode(h.ClockMode, 0, 0, _zh));
                item.SubItems.Add(h.CompletedPomodoros.ToString());
                item.SubItems.Add(Strings.FormatEndReason(h.EndReason, _zh));
                _lvHistory.Items.Add(item);
            }
        }
    }
}
