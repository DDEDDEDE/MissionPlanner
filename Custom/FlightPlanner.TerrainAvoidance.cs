#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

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
            IsPlanMission && Commands.Rows.Cast<DataGridViewRow>().Any(ShiftableAltitudeRow);

        bool ShiftableAltitudeRow(DataGridViewRow row)
        {
            if (!PlanAltitudeRow(row) || !Enum.TryParse(row.Cells[Command.Index].Value?.ToString(), out MAVLink.MAV_CMD id))
                return false;
            switch (id)
            {
                case MAVLink.MAV_CMD.WAYPOINT:
                case MAVLink.MAV_CMD.LOITER_UNLIM:
                case MAVLink.MAV_CMD.LOITER_TURNS:
                case MAVLink.MAV_CMD.LOITER_TIME:
                case MAVLink.MAV_CMD.LOITER_TO_ALT:
                case MAVLink.MAV_CMD.SPLINE_WAYPOINT:
                case MAVLink.MAV_CMD.TAKEOFF:
                case MAVLink.MAV_CMD.VTOL_TAKEOFF:
                    return true;
                default:
                    return false;
            }
        }

        internal int ShiftMissionAltitude(int metres)
        {
            if (metres == 0 || !IsPlanMission || quickadd || _planRestoring || !Commands.EndEdit()) return 0;
            var changes = new List<(DataGridViewCell cell, string original, double after, double beforeMetres,
                double afterMetres, object command, altmode? frame)>();
            foreach (DataGridViewRow row in Commands.Rows)
            {
                if (!ShiftableAltitudeRow(row)) continue;
                var cell = row.Cells[Alt.Index];
                var original = cell.Value?.ToString();
                var frame = RowAltMode(row);
                var multiplier = PlanAltitudeMultiplier(row);
                if (!double.TryParse(original, out double alt) || !FinitePlanAltitude(alt) || !(multiplier > 0))
                    return 0;
                var after = Math.Round(alt + metres * multiplier, 2);
                if (!FinitePlanAltitude(after)) return 0;
                if (frame != altmode.Absolute && after <= 0)
                {
                    CustomMessageBox.Show($"WP {row.Index + 1}: 상대/지형 고도가 0 m 이하여서 적용하지 않았습니다.", "Terrain Avoidance");
                    return 0;
                }
                changes.Add((cell, original, after, alt / multiplier, after / multiplier, row.Cells[Command.Index].Value, frame));
            }
            if (changes.Count == 0) return 0;
            if (CustomMessageBox.Show($"{changes.Count}개 WP, 최소 고도(각 WP 기준) " +
                $"{changes.Min(change => change.beforeMetres):0.##} → {changes.Min(change => change.afterMetres):0.##} m\n" +
                "PLAN에 적용하시겠습니까? FC Write 필요", "Terrain Avoidance", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes) return 0;
            if (!IsPlanMission || !CHK_verifyheight.Checked || quickadd || _planRestoring ||
                changes.Any(change => change.cell.DataGridView != Commands || change.cell.Value?.ToString() != change.original ||
                    !Equals(change.cell.OwningRow.Cells[Command.Index].Value, change.command) ||
                    RowAltMode(change.cell.OwningRow) != change.frame)) return 0;

            RecordPlanEdit();
            foreach (var change in changes)
                change.cell.Value = change.after.ToString("0.##");
            writeKML();
            QueuePlanProfile();
            return changes.Count;
        }
    }
}
#endif
