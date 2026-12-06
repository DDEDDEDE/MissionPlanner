#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;

namespace MissionPlanner.GCSViews
{
    public partial class FlightPlanner
    {
        void InitTerrainAvoidance()
        {
            var toolbar = _planProfile.Toolbar;
            var verify = new CheckBox { Text = "Verify Height", AutoSize = true, Checked = CHK_verifyheight.Checked };
            var amount = new NumericUpDown { Minimum = -10000, Maximum = 10000, Width = 68 };
            var apply = new Button { Text = "Apply", AutoSize = true };
            var status = new Label { AutoSize = true };
            void UpdateEnabled()
            {
                amount.Enabled = apply.Enabled = verify.Checked && IsPlanMission;
            }
            verify.CheckedChanged += (s, e) => CHK_verifyheight.Checked = verify.Checked;
            CHK_verifyheight.CheckedChanged += (s, e) =>
            {
                verify.Checked = CHK_verifyheight.Checked;
                UpdateEnabled();
            };
            cmb_missiontype.SelectedValueChanged += (s, e) => UpdateEnabled();
            apply.Click += (s, e) =>
            {
                var changed = MissionAltitude.MissionAltShift(this, (int)amount.Value);
                status.Text = changed > 0 ? $"{changed} WP · FC Write 필요" :
                    amount.Value == 0 ? "0 m" : "변경할 수 있는 WP 고도를 확인하세요.";
            };
            toolbar.Controls.AddRange(new Control[]
            {
                verify, new Label { Text = "Terrain Avoidance (m)", AutoSize = true }, amount, apply, status
            });
            toolbar.Visible = true;
            UpdateEnabled();
        }

        internal bool HasShiftableMissionAltitude =>
            IsPlanMission && Commands.Rows.Cast<DataGridViewRow>().Any(PlanAltitudeRow);

        internal int ShiftMissionAltitude(int metres)
        {
            if (metres == 0 || !IsPlanMission || quickadd || _planRestoring || !Commands.EndEdit()) return 0;
            var changes = new List<KeyValuePair<DataGridViewCell, double>>();
            foreach (DataGridViewRow row in Commands.Rows)
            {
                if (!PlanAltitudeRow(row)) continue;
                var cell = row.Cells[Alt.Index];
                if (!double.TryParse(cell.Value?.ToString(), out double alt) || !FinitePlanAltitude(alt))
                    return 0;
                changes.Add(new KeyValuePair<DataGridViewCell, double>(cell, alt + metres * PlanAltitudeMultiplier(row)));
            }
            if (changes.Count == 0) return 0;

            RecordPlanEdit();
            foreach (var change in changes)
                change.Key.Value = change.Value.ToString("0.##");
            writeKML();
            QueuePlanProfile();
            return changes.Count;
        }
    }
}
#endif
