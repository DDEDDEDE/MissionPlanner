#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace MissionPlanner.CustomGcs
{
    public sealed partial class SliderTuning
    {
        static readonly HashSet<string> QuadPlaneNames = new HashSet<string>
        {
            "Q_A_RAT_RLL_FLTT", "Q_A_RAT_PIT_FLTT", "Q_A_RAT_YAW_FLTT", "Q_A_RAT_YAW_IMAX",
            "Q_A_RAT_YAW_FLTD", "Q_A_INPUT_TC", "Q_A_ANGLE_BOOST",
            "Q_P_POSXY_P", "Q_P_VELXY_P", "Q_P_VELXY_I", "Q_P_VELXY_D", "Q_P_VELXY_IMAX",
            "Q_P_POSZ_P", "Q_P_VELZ_P", "Q_P_ACCZ_P", "Q_P_ACCZ_I", "Q_P_ACCZ_D", "Q_P_ACCZ_IMAX",
            "Q_P_NE_POS_P", "Q_P_NE_VEL_P", "Q_P_NE_VEL_I", "Q_P_NE_VEL_D", "Q_P_NE_VEL_IMAX",
            "Q_P_D_POS_P", "Q_P_D_VEL_P", "Q_P_D_ACC_P", "Q_P_D_ACC_I", "Q_P_D_ACC_D", "Q_P_D_ACC_IMAX"
        };
        readonly TabPage _quadPage = new TabPage("QP 확장 튜닝");
        readonly DataGridView _quad = CreateGrid();
        readonly CheckBox _axisLock = new CheckBox { Text = "Lock Roll/Pitch", AutoSize = true };
        readonly Button _compare = ButtonFor("변경 사항 비교");

        void AddQuadPlaneTab(FlowLayoutPanel actions)
        {
            _quadPage.Controls.Add(_quad);
            ConfigureGrid(_quad);
            actions.Controls.Add(_axisLock);
            actions.Controls.Add(_compare);
            _compare.Click += (s, e) =>
            {
                using (var dialog = new Form
                {
                    Text = "변경 사항 비교", StartPosition = FormStartPosition.CenterParent,
                    Width = 640, Height = 430, MinimizeBox = false
                })
                {
                    var grid = CreateGrid();
                    grid.Columns.Insert(1, new DataGridViewTextBoxColumn { Name = "Opening", HeaderText = "열었을 때 값" });
                    foreach (var name in _staged.Keys.OrderBy(name => name, StringComparer.Ordinal))
                        if (!Equal(_opening[name], _staged[name]))
                            grid.Rows.Add(name, Format(_opening[name]),
                                _target.Has(name) ? Format(_target.Value(name)) : "—", Format(_staged[name]));
                    dialog.Controls.Add(grid);
                    dialog.ShowDialog(this);
                }
            };
        }

        void RefreshQuadPlaneRows()
        {
            var available = _prefix == "Q_A_" && _staged.Keys.Any(name => name.StartsWith("Q_", StringComparison.Ordinal));
            if (available && !_tabs.TabPages.Contains(_quadPage)) _tabs.TabPages.Add(_quadPage);
            else if (!available) _tabs.TabPages.Remove(_quadPage);
            _axisLock.Visible = available;
            if (available) FillRows(_quad, _staged.Keys.Where(name => name.StartsWith("Q_", StringComparison.Ordinal)), false);
        }

        void ResetQuadPlaneLock() => _axisLock.Checked = false;

        void LinkQuadPlaneAxes(Dictionary<string, double> next, string name, double value)
        {
            if (!_axisLock.Checked || !name.StartsWith("Q_A_", StringComparison.Ordinal)) return;
            var opposite = name.Contains("_RLL_") ? name.Replace("_RLL_", "_PIT_") :
                name.Contains("_PIT_") ? name.Replace("_PIT_", "_RLL_") :
                name.EndsWith("_R_MAX", StringComparison.Ordinal) ? name.Replace("_R_MAX", "_P_MAX") :
                name.EndsWith("_P_MAX", StringComparison.Ordinal) ? name.Replace("_P_MAX", "_R_MAX") : name;
            if (next.ContainsKey(opposite)) next[opposite] = value;
        }
    }
}
#endif
