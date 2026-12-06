#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.CustomGcs.AltProfile;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    public partial class FlightPlanner
    {
        PlanAltProfile _planProfile;
        Timer _planProfileTimer;
        int _planTerrainRetries;
        int _planGridRightMargin;
        bool IsPlanMission => cmb_missiontype.SelectedValue is MAVLink.MAV_MISSION_TYPE missionType &&
            missionType == MAVLink.MAV_MISSION_TYPE.MISSION;

        void InitPlanProfile()
        {
            _planProfile = new PlanAltProfile(() => MovePlanHistory(-1), () => MovePlanHistory(1));
            _planProfile.WaypointShifted += ShiftProfilePoint;
            _planProfile.WarningShifted += ShiftPlanWarning;
            _planGridRightMargin = Math.Max(0, panelWaypoints.ClientSize.Width - Commands.Right);
            panelWaypoints.Controls.Add(_planProfile);
            _planProfile.BringToFront();
            panelWaypoints.Resize += (s, e) => PlacePlanProfile();
            PlacePlanProfile();

            _planProfileTimer = new Timer { Interval = 350 };
            _planProfileTimer.Tick += (s, e) => UpdatePlanProfile();
            TXT_homelat.TextChanged += (s, e) => QueuePlanProfile();
            TXT_homelng.TextChanged += (s, e) => QueuePlanProfile();
            TXT_homealt.TextChanged += (s, e) => QueuePlanProfile();
            TXT_altwarn.TextChanged += (s, e) => UpdatePlanWarning();
            CMB_altmode.SelectedValueChanged += (s, e) => UpdatePlanWarning();
            cmb_missiontype.SelectedValueChanged += (s, e) =>
            {
                // Mission, fence and rally each use the same rows for different data.
                _planHistory.Clear();
                _planHistory.Add(CapturePlanRows());
                _planHistoryPosition = 0;
                PlacePlanProfile();
                QueuePlanProfile();
            };
            VisibleChanged += (s, e) =>
            {
                if (Visible) QueuePlanProfile();
                else _planProfileTimer.Stop();
            };
            Disposed += (s, e) => _planProfileTimer.Dispose();
            InitTerrainAvoidance();
            QueuePlanProfile();
        }

        void PlacePlanProfile()
        {
            int available = Math.Max(0, panelWaypoints.ClientSize.Width - Commands.Left - _planGridRightMargin);
            bool show = IsPlanMission && panelWaypoints.ClientSize.Height > Commands.Top + 32 && available > 200;
            int chartWidth = show ? (int)(available * .45) : 0;
            Commands.Width = available - (show ? chartWidth + 4 : 0);
            if (show)
                _planProfile.Bounds = new Rectangle(Commands.Right + 4, Commands.Top, chartWidth, Commands.Height);
            _planProfile.Visible = show;
        }

        void QueuePlanProfile()
        {
            if (_planProfileTimer == null || !Visible || !IsPlanMission) return;
            _planTerrainRetries = 3;
            _planProfileTimer.Stop();
            _planProfileTimer.Interval = 350;
            _planProfileTimer.Start();
        }

        void UpdatePlanProfile()
        {
            if (_planRestoring || quickadd || isMouseDown || _planProfile.Interacting) return;
            _planProfileTimer.Stop();
            if (!IsPlanMission) return;
            var labels = new Dictionary<int, string>();
            var points = new Dictionary<int, MAVLink.mavlink_mission_item_int_t>();
            var data = new AltProfileData();
            var home = HomeAltitude();
            if (home.HasValue && FinitePlanAltitude(home.Value) && double.TryParse(TXT_homelat.Text, out var lat) &&
                double.TryParse(TXT_homelng.Text, out var lon) && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180)
            {
                var origin = new PointLatLngAlt(lat, lon, home.Value / CurrentState.multiplieralt);
                points[0] = new Locationwp().Set(lat, lon, origin.Alt, (ushort)MAVLink.MAV_CMD.WAYPOINT);
                bool waitingForTerrain = false;
                double previousLat = lat, previousLon = lon;
                for (int i = 0; i < Commands.Rows.Count; i++)
                {
                    var row = Commands.Rows[i];
                    if (!PlanAltitudeRow(row)) continue;
                    Locationwp wp;
                    try { wp = DataViewtoLocationwp(i); }
                    catch (FormatException) { continue; }
                    if (!FinitePlanAltitude(wp.alt) || !(Math.Abs(wp.lat) <= 90 && Math.Abs(wp.lng) <= 180))
                        continue;
                    if (wp.lat == 0 && wp.lng == 0)
                    {
                        wp.lat = previousLat;
                        wp.lng = previousLon;
                    }
                    previousLat = wp.lat;
                    previousLon = wp.lng;
                    if (RowAltMode(row) == altmode.Terrain)
                    {
                        var terrain = srtm.getAltitude(wp.lat, wp.lng);
                        if (terrain.currenttype == srtm.tiletype.invalid)
                        {
                            waitingForTerrain = true;
                            continue;
                        }
                    }
                    points[i + 1] = new MAVLink.mavlink_mission_item_int_t
                    {
                        command = wp.id, frame = wp.frame, z = wp.alt,
                        x = (int)Math.Round(wp.lat * 1e7), y = (int)Math.Round(wp.lng * 1e7)
                    };
                    var name = row.Cells[Command.Index].Value.ToString();
                    labels[i + 1] = name == "WAYPOINT" || name == "SPLINE_WAYPOINT" ? "WP#" + (i + 1) : name + " #" + (i + 1);
                }
                data.UpdateMission(points, origin);
                if (_planTerrainRetries > 0 && (waitingForTerrain || points.Count > 1 && data.Terrain.Count == 0))
                {
                    _planTerrainRetries--;
                    _planProfileTimer.Interval = 2000;
                    _planProfileTimer.Start();
                }
            }
            _planProfile.SetProfile(data, labels);
            UpdatePlanWarning();
        }

        bool PlanAltitudeRow(DataGridViewRow row)
        {
            var name = row.Cells[Command.Index].Value?.ToString();
            return !row.IsNewRow && name != null && cmdParamNames.TryGetValue(name, out var fields) && fields.Length >= 7 &&
                fields[6].StartsWith("Alt", StringComparison.Ordinal) &&
                Enum.TryParse(name, out MAVLink.MAV_CMD id) && id >= MAVLink.MAV_CMD.WAYPOINT &&
                id < MAVLink.MAV_CMD.LAST && RowAltMode(row).HasValue;
        }

        static bool FinitePlanAltitude(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        double PlanAltitudeMultiplier(DataGridViewRow row)
        {
            string name = row.Cells[Command.Index].Value.ToString();
            return cmdParamMultipliers.TryGetValue(name, out var factors) ? factors[6] : 1;
        }

        void ShiftProfilePoint(int number, float delta)
        {
            var index = number - 1;
            if (!IsPlanMission || index < 0 || index >= Commands.Rows.Count || !Commands.EndEdit()) return;
            var row = Commands.Rows[index];
            if (!PlanAltitudeRow(row) || !double.TryParse(row.Cells[Alt.Index].Value?.ToString(), out var value)) return;
            row.Cells[Alt.Index].Value = (value + delta * PlanAltitudeMultiplier(row)).ToString("0.##");
            writeKML();
            QueuePlanProfile();
        }

        void UpdatePlanWarning()
        {
            if (_planProfile == null) return;
            var frame = CMB_altmode.SelectedValue is altmode mode ? mode : altmode.Relative;
            var home = HomeAltitude();
            float? warning = null;
            if (float.TryParse(TXT_altwarn.Text, out var value) && FinitePlanAltitude(value) &&
                (frame != altmode.Absolute || home.HasValue))
                warning = (value - (frame == altmode.Absolute ? (float)home.GetValueOrDefault() : 0)) /
                    CurrentState.multiplieralt;
            _planProfile.SetWarning(warning, frame == altmode.Terrain);
        }

        void ShiftPlanWarning(float delta)
        {
            if (float.TryParse(TXT_altwarn.Text, out var warning))
                TXT_altwarn.Text = (warning + delta * CurrentState.multiplieralt).ToString("0.##");
        }
    }
}
#endif
