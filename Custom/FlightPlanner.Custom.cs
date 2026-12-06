#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace MissionPlanner.GCSViews
{
    public partial class FlightPlanner
    {
        const int PlanUndoLimit = 50;
        readonly List<DataGridViewRow[]> _planHistory = new List<DataGridViewRow[]>();
        Timer _planHistoryTimer;
        int _planHistoryPosition;
        bool _planRestoring;

        void CustomInit()
        {
            _planHistory.Add(CapturePlanRows());
            _planHistoryTimer = new Timer { Interval = 300 };
            _planHistoryTimer.Tick += (s, e) => RecordPlanEdit();
            Commands.CellValueChanged += (s, e) => QueuePlanEdit();
            Commands.CellEndEdit += (s, e) => QueuePlanEdit();
            Commands.RowsAdded += (s, e) => QueuePlanEdit();
            Commands.RowsRemoved += (s, e) => QueuePlanEdit();
            MainMap.MouseUp += (s, e) => QueuePlanEdit();

            var keys = new PlanHistoryKeys(this);
            Application.AddMessageFilter(keys);
            Disposed += (s, e) =>
            {
                Application.RemoveMessageFilter(keys);
                _planHistoryTimer.Dispose();
            };
            InitPlanProfile();
        }

        void QueuePlanEdit()
        {
            if (_planRestoring || IsDisposed) return;
            QueuePlanProfile();
            _planHistoryTimer.Stop();
            _planHistoryTimer.Start();
        }

        DataGridViewRow[] CapturePlanRows() => Commands.Rows.Cast<DataGridViewRow>()
            .Where(row => !row.IsNewRow).Select(ClonePlanRow).ToArray();

        static DataGridViewRow ClonePlanRow(DataGridViewRow source)
        {
            var clone = (DataGridViewRow)source.Clone();
            for (int i = 0; i < source.Cells.Count; i++)
            {
                clone.Cells[i].Value = source.Cells[i].Value;
                clone.Cells[i].Tag = source.Cells[i].Tag;
            }
            return clone;
        }

        static bool SamePlanRows(DataGridViewRow[] first, DataGridViewRow[] second) => first.Length == second.Length &&
            first.Zip(second, (a, b) => a.Cells.Cast<DataGridViewCell>().Zip(b.Cells.Cast<DataGridViewCell>(),
                (left, right) => Equals(left.Value, right.Value) && Equals(left.Tag, right.Tag)).All(equal => equal))
            .All(equal => equal);

        void RecordPlanEdit()
        {
            if (quickadd || _planRestoring || isMouseDown) return;
            _planHistoryTimer.Stop();
            var snapshot = CapturePlanRows();
            if (SamePlanRows(snapshot, _planHistory[_planHistoryPosition])) return;
            _planHistory.RemoveRange(_planHistoryPosition + 1, _planHistory.Count - _planHistoryPosition - 1);
            _planHistory.Add(snapshot);
            if (_planHistory.Count > PlanUndoLimit + 1) _planHistory.RemoveAt(0);
            _planHistoryPosition = _planHistory.Count - 1;
        }

        void MovePlanHistory(int delta)
        {
            if (quickadd || _planRestoring || !Commands.EndEdit()) return;
            RecordPlanEdit();
            var next = _planHistoryPosition + delta;
            if (next < 0 || next >= _planHistory.Count) return;

            int row = Commands.CurrentCell?.RowIndex ?? -1;
            int column = Commands.CurrentCell?.ColumnIndex ?? -1;
            _planRestoring = quickadd = true;
            Commands.SuspendLayout();
            try
            {
                Commands.Rows.Clear();
                foreach (var value in _planHistory[next])
                    Commands.Rows.Add(ClonePlanRow(value));
                _planHistoryPosition = next;
                if (row >= 0 && column >= 0 && Commands.Columns[column].Visible && Commands.Rows.Count > 0)
                    Commands.CurrentCell = Commands.Rows[Math.Min(row, Commands.Rows.Count - 1)].Cells[column];
            }
            finally
            {
                quickadd = false;
                Commands.ResumeLayout();
                _planRestoring = false;
            }
            SyncCheckHeader();
            writeKML();
            QueuePlanProfile();
        }

        // Ctrl+Z is consumed by the inherited PLAN ProcessCmdKey before KeyDown can see it.
        sealed class PlanHistoryKeys : IMessageFilter
        {
            readonly FlightPlanner _planner;
            internal PlanHistoryKeys(FlightPlanner planner) { _planner = planner; }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x0100 || !_planner.Visible || !_planner.ContainsFocus || ModifierKeys != Keys.Control)
                    return false;
                var key = (Keys)m.WParam.ToInt32();
                if (key != Keys.Z && key != Keys.Y) return false;
                _planner.MovePlanHistory(key == Keys.Z ? -1 : 1);
                return true;
            }
        }
    }
}
#endif
