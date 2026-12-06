using System;
using System.Drawing;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;

namespace MissionPlanner.GCSViews
{
    /// <summary>
    /// E7: compass FloatingPanel. Shown while the "Compass" checkbox is on, a vehicle is connected
    /// and the DATA screen is visible.
    /// </summary>
    public partial class FlightData
    {
        FloatingPanel _compassPanel;
        CompassView _compass;
        CheckBox _chkCompass;
        Timer _compassTimer;

        void InitCompass()
        {
            _chkCompass = AddCustomCheck("Compass", "Custom_Compass_Show", true, on => SyncCompassVisible(),
                "나침반 창 표시 (FC 연결 중일 때)");

            _compassTimer = new Timer { Interval = 200 };
            _compassTimer.Tick += (s, e) => CompassTick();
            _compassTimer.Start();
        }

        /// <summary>Port open and a vehicle heard recently (not just "Connecting...").</summary>
        static bool LinkOpen => MainV2.comPort?.BaseStream != null && MainV2.comPort.BaseStream.IsOpen &&
                                (DateTime.UtcNow - MainV2.comPort.MAV.lastvalidpacket).TotalSeconds < 5;

        void SyncCompassVisible()
        {
            if (_chkCompass == null) return;
            var want = _chkCompass.Checked && LinkOpen && Visible;
            if (want)
            {
                if (_compassPanel == null || _compassPanel.IsDisposed)
                    CreateCompassPanel();
                if (!_compassPanel.Visible)
                {
                    var owner = FindForm();
                    if (_compassPanel.IsHandleCreated || owner == null) _compassPanel.Show();
                    else _compassPanel.Show(owner);
                }
            }
            else if (_compassPanel != null && !_compassPanel.IsDisposed && _compassPanel.Visible)
            {
                _compassPanel.Hide();
            }
        }

        void CreateCompassPanel()
        {
            _compass = new CompassView { Dock = DockStyle.Fill };
            var panel = new FloatingPanel("Compass", "Compass", new Size(190, 260))
            {
                DefaultOpacity = 0.9,
                ShowInactive = true // auto-shown on connect: don't steal focus
            };
            // a size saved before E14 moved in here may be too small for the extra line: the Form
            // clamps saved bounds to this when they are restored
            panel.MinimumSize = new Size(CompassView.MinimumContent.Width + panel.Body.Padding.Horizontal,
                CompassView.MinimumContent.Height + panel.Body.Padding.Vertical + 22);
            panel.DefaultLocation = () =>
            {
                var map = gMapControl1.RectangleToScreen(gMapControl1.ClientRectangle);
                return new Point(map.Right - panel.Width - 8, map.Top + 40);
            };
            panel.Body.Controls.Add(_compass);
            panel.FormClosing += (s, e) =>
            {
                // ✕ by the user turns the feature off; owner/app shutdown must not change the setting.
                // DisposeCustom's Close() also reports UserClosing, but it clears _compassPanel first.
                if (e.CloseReason == CloseReason.UserClosing && _compassPanel == panel && _chkCompass.Checked)
                    _chkCompass.Checked = false;
            };
            panel.FormClosed += (s, e) =>
            {
                if (_compassPanel == panel) { _compassPanel = null; _compass = null; }
            };
            _compassPanel = panel;
        }

        void CompassTick()
        {
            try
            {
                SyncCompassVisible();
                // E14 keeps its baseline even while the window is hidden
                var remaining = _remainingFlight?.Sample(LinkOpen ? MainV2.comPort.MAV : null);
                if (_compass == null || _compassPanel == null || !_compassPanel.Visible) return;

                var cs = MainV2.comPort.MAV.cs;
                var hasPos = cs.lat != 0 || cs.lng != 0;
                var home = cs.HomeLocation;
                float? bearing = null, dist = null;
                if (hasPos && home != null && (home.Lat != 0 || home.Lng != 0))
                {
                    var here = new Utilities.PointLatLngAlt(cs.lat, cs.lng);
                    dist = (float)here.GetDistance(home);
                    if (dist > 1) bearing = (float)here.GetBearing(home);
                }
                _compass.SetState(LinkOpen, cs.yaw, bearing, dist,
                    remaining.HasValue ? RemainingFlight.Text(remaining.Value) : null);
            }
            catch (Exception ex)
            {
                log.Error("CompassTick", ex);
            }
        }
    }
}
