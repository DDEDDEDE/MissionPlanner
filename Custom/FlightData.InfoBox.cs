using System;
using System.Globalization;
using System.Windows.Forms;
using GMap.NET;
using GMap.NET.WindowsForms;
using MissionPlanner.CustomGcs;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    /// <summary>E10: vehicle info box on the DATA map (overlay "custom_info", 200 ms refresh, checkbox "Info Box").</summary>
    public partial class FlightData
    {
        GMapOverlay _infoOverlay;
        GMapMarkerInfoBox _infoBox;
        Timer _infoTimer;
        CheckBox _chkInfoBox;

        // take-off protection: keep the box green until the climb out is over (CHANGELOG 1.5.4)
        bool _infoSeen, _infoWasArmed, _infoTakeoff;
        string _infoTakeoffMode;
        int _infoTakeoffWp;

        // right-edge drag to resize (manual §16)
        bool _infoResizing, _infoEdgeHover;
        int _infoResizeStartX, _infoResizeStartW;

        void InitInfoBox()
        {
            _infoOverlay = new GMapOverlay("custom_info");
            gMapControl1.Overlays.Add(_infoOverlay);
            _infoBox = new GMapMarkerInfoBox(new PointLatLng(0, 0))
            {
                BoxWidth = Settings.Instance.GetInt32("Custom_InfoBox_Width", 160)
            };

            _chkInfoBox = AddCustomCheck("Info Box", "Custom_InfoBox_Show", true, on => UpdateInfoBox(true),
                "지도 기체 옆 정보 박스 (오른쪽 경계 드래그로 폭 조절)");

            _infoTimer = new Timer { Interval = 200 };
            _infoTimer.Tick += (s, e) => UpdateInfoBox(false);
            _infoTimer.Start();

            gMapControl1.MouseDown += InfoBoxMouseDown;
            gMapControl1.MouseMove += InfoBoxMouseMove;
            gMapControl1.MouseUp += InfoBoxMouseUp;
        }

        void UpdateInfoBox(bool force)
        {
            try
            {
                var cs = MainV2.comPort.MAV.cs;
                var show = _chkInfoBox.Checked && LinkOpen && (cs.lat != 0 || cs.lng != 0);
                if (!show)
                {
                    _infoSeen = false; // next link: don't mistake "already armed" for a fresh arm
                    if (_infoOverlay.Markers.Count > 0)
                    {
                        _infoOverlay.Markers.Clear();
                        gMapControl1.Invalidate();
                    }
                    return;
                }
                if (_infoOverlay.Markers.Count == 0)
                {
                    _infoOverlay.Markers.Add(_infoBox);
                    force = true;
                }

                // colours are decided in SI (m, m/s); only the text follows the CONFIG > Planner units
                var altM = cs.alt / CurrentState.multiplieralt;
                var changed = _infoBox.Update(new PointLatLng(cs.lat, cs.lng), InfoLines(cs),
                    cs.climbrate / CurrentState.multiplierspeed, cs.climbrate, DisplayUnits.Speed,
                    InfoWarn(cs, altM));
                if ((changed || force) && Visible)
                    gMapControl1.Invalidate();
            }
            catch (Exception ex)
            {
                log.Error("UpdateInfoBox", ex);
            }
        }

        /// <summary>cs.wp_dist, cs.groundspeed and cs.alt are already in the display units.</summary>
        static string[] InfoLines(CurrentState cs)
        {
            var ci = CultureInfo.InvariantCulture;
            var dist = DisplayUnits.Distance;
            var gs = cs.groundspeed.ToString("0.0", ci) + DisplayUnits.Speed;
            var mode = ModeText.For(cs.mode) ?? "";
            string nav;
            if (string.Equals(cs.mode, "Guided", StringComparison.OrdinalIgnoreCase))
            {
                // distance to the guided target (manual p.42)
                nav = mode + "(" + DisplayUnits.DistanceFromMetres(GuidedTargetDistance(cs)).ToString("0", ci) + dist + ")";
            }
            else
            {
                nav = mode + "/Wp" + (int)cs.wpno + "(" + cs.wp_dist.ToString("0", ci) + dist + ")";
            }
            return new[]
            {
                "#" + MainV2.comPort.MAV.sysid.ToString("000", ci),
                "GCS" + MAVLinkInterface.gcssysid.ToString(ci), // real GCS sysid (CHANGELOG: GCS255 / GCS254)
                nav + " & " + gs,
                cs.alt.ToString("0.0", ci) + DisplayUnits.Altitude
            };
        }

        /// <summary>Metres to the current GUIDED target.</summary>
        static double GuidedTargetDistance(CurrentState cs)
        {
            var g = MainV2.comPort.MAV.GuidedMode;
            if (g.x != 0 || g.y != 0)
                return new PointLatLngAlt(cs.lat, cs.lng).GetDistance(new PointLatLngAlt(g.x / 1e7, g.y / 1e7));
            return cs.wp_dist / CurrentState.multiplierdist;
        }

        /// <summary>Red while armed and outside the Alt Profile min/max band, except during take-off.</summary>
        bool InfoWarn(CurrentState cs, double altM)
        {
            var s = Settings.Instance;
            if (!s.ContainsKey("Custom_AltProfile_Min") || !s.ContainsKey("Custom_AltProfile_Max"))
                return false;
            if (!double.TryParse(s["Custom_AltProfile_Min"], NumberStyles.Float, CultureInfo.InvariantCulture, out var min) ||
                !double.TryParse(s["Custom_AltProfile_Max"], NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
                return false;

            // a fresh arm seen by this GCS starts the protection; connecting to a vehicle that is
            // already flying does not
            if (cs.armed && _infoSeen && !_infoWasArmed)
            {
                _infoTakeoff = true;
                _infoTakeoffMode = cs.mode;
                _infoTakeoffWp = (int)cs.wpno;
            }
            _infoWasArmed = cs.armed;
            _infoSeen = true;
            if (!cs.armed) return false;

            if (_infoTakeoff && (altM >= min || cs.mode != _infoTakeoffMode || (int)cs.wpno != _infoTakeoffWp))
                _infoTakeoff = false;
            if (_infoTakeoff) return false;

            return altM < min || altM > max;
        }

        bool OnInfoBoxEdge(System.Drawing.Point p)
        {
            if (_infoOverlay == null || _infoOverlay.Markers.Count == 0) return false;
            // GMap draws markers with its render offset applied, so LocalPosition is not in control
            // coordinates; FromLatLngToLocal is.
            var v = gMapControl1.FromLatLngToLocal(_infoBox.Position);
            var r = new System.Drawing.Rectangle((int)v.X + _infoBox.Offset.X, (int)v.Y + _infoBox.Offset.Y,
                _infoBox.DrawWidth, _infoBox.BoxRect.Height);
            return Math.Abs(p.X - r.Right) <= 4 && p.Y >= r.Top && p.Y <= r.Bottom;
        }

        void InfoBoxMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !OnInfoBoxEdge(e.Location)) return;
            _infoResizing = true;
            _infoResizeStartX = e.X;
            _infoResizeStartW = _infoBox.DrawWidth;
            gMapControl1.CanDragMap = false;
        }

        void InfoBoxMouseMove(object sender, MouseEventArgs e)
        {
            if (_infoResizing)
            {
                _infoBox.BoxWidth = _infoResizeStartW + (e.X - _infoResizeStartX);
                gMapControl1.Invalidate();
                return;
            }
            if (e.Button != MouseButtons.None) return;
            // GMap decides on a map drag before MouseDown handlers run, so stop map dragging while the
            // pointer is over the edge, and restore it when the pointer leaves
            var edge = OnInfoBoxEdge(e.Location);
            if (edge == _infoEdgeHover) return;
            _infoEdgeHover = edge;
            gMapControl1.CanDragMap = !edge;
            gMapControl1.Cursor = edge ? Cursors.SizeWE : Cursors.Default;
        }

        void InfoBoxMouseUp(object sender, MouseEventArgs e)
        {
            if (!_infoResizing) return;
            _infoResizing = false;
            _infoEdgeHover = OnInfoBoxEdge(e.Location);
            gMapControl1.CanDragMap = !_infoEdgeHover;
            Settings.Instance["Custom_InfoBox_Width"] = _infoBox.BoxWidth.ToString(CultureInfo.InvariantCulture);
        }
    }
}
