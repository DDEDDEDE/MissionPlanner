using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using log4net;
using MissionPlanner.ArduPilot;
using MissionPlanner.Utilities;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E11 "Land Here": fly to a point in GUIDED, watch for arrival, then switch to QLAND (QuadPlane)
    /// or LAND (Copter etc.). Only one landing target at a time.
    /// </summary>
    public static class LandHere
    {
        static readonly ILog log = LogManager.GetLogger(typeof(LandHere));

        /// <summary>Minimum relative altitude (m) for the menu item to be offered.</summary>
        public const double MinAltM = 2.0;

        /// <summary>Give up waiting for arrival after this long.</summary>
        static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

        static Timer _watch;
        static PointLatLngAlt _target;
        static string _landMode;
        static double _arriveRadius;
        static DateTime _startedAt;
        static bool _subscribed;

        public static bool Active => _target != null;

        static MAVLinkInterface Port => MainV2.comPort;

        static bool Connected => Port?.BaseStream != null && Port.BaseStream.IsOpen;

        static bool IsQuadPlane =>
            Port.MAV.cs.firmware == Firmwares.ArduPlane &&
            Port.MAV.param.ContainsKey("Q_ENABLE") && Port.MAV.param["Q_ENABLE"].Value >= 1;

        /// <summary>Relative altitude in metres (cs.alt is in display units).</summary>
        static double AltM => Port.MAV.cs.alt / CurrentState.multiplieralt;

        /// <summary>
        /// Landing mode for the connected vehicle, or null when "fly there and land" is not possible
        /// (fixed-wing Plane without Q_ENABLE has no LAND mode).
        /// </summary>
        public static string LandModeFor()
        {
            if (Port.MAV.cs.firmware == Firmwares.ArduPlane)
                return IsQuadPlane ? "QLAND" : null;
            return "LAND";
        }

        /// <summary>Menu visibility rule: connected + armed + alt &gt;= 2 m + a landing mode exists.</summary>
        public static bool Available()
        {
            try
            {
                return Connected && Port.MAV.cs.armed && AltM >= MinAltM && LandModeFor() != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Start: GUIDED to (lat,lng) at the current altitude, then land on arrival.</summary>
        public static async Task<bool> StartAsync(double lat, double lng)
        {
            if (!Available())
                return false;

            var landMode = LandModeFor();
            var altM = AltM;
            var wp = new Locationwp
            {
                id = (ushort)MAVLink.MAV_CMD.WAYPOINT,
                lat = lat,
                lng = lng,
                alt = (float)altM,
                frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT
            };

            log.InfoFormat("Land Here: {0:0.0000000},{1:0.0000000} alt {2:0.0} m -> {3}", lat, lng, altM, landMode);

            await Task.Run(() => Port.setGuidedModeWP(wp));

            // setGuidedModeWP swallows its own errors, so confirm the mode actually changed
            for (int i = 0; i < 20 && !IsGuided; i++)
                await Task.Delay(100);
            if (!IsGuided)
            {
                log.Warn("Land Here: vehicle did not enter GUIDED");
                return false;
            }

            Cancel(false);
            _target = new PointLatLngAlt(lat, lng, altM);
            _landMode = landMode;
            _arriveRadius = ArriveRadius();
            _startedAt = DateTime.Now;
            LandingMarker.Set(lat, lng);
            EnsureTimer();
            _watch.Start();
            return true;
        }

        static bool IsGuided => string.Equals(Port.MAV.cs.mode, "Guided", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Copter / QuadPlane with Q_GUIDED_MODE=1 hover over the point, a fixed-wing GUIDED approach
        /// circles it at WP_LOITER_RAD, so the arrival radius must cover the loiter circle.
        /// </summary>
        static double ArriveRadius()
        {
            if (Port.MAV.cs.firmware != Firmwares.ArduPlane)
                return 3;
            var p = Port.MAV.param;
            if (p.ContainsKey("Q_GUIDED_MODE") && p["Q_GUIDED_MODE"].Value >= 1)
                return 5;
            var loiter = p.ContainsKey("WP_LOITER_RAD") ? Math.Abs(p["WP_LOITER_RAD"].Value) : 60;
            return loiter + 20;
        }

        static void EnsureTimer()
        {
            if (_watch == null)
            {
                _watch = new Timer { Interval = 250 };
                _watch.Tick += Tick;
            }
            if (!_subscribed)
            {
                _subscribed = true;
                SitlRestart.Restarted += () => Cancel(true);
            }
        }

        static void Tick(object sender, EventArgs e)
        {
            if (_target == null)
            {
                _watch.Stop();
                return;
            }

            try
            {
                var cs = Port.MAV.cs;
                // pilot/GCS took over, link lost or landed elsewhere: stop watching, keep the marker
                if (!Connected || !cs.armed || !IsGuided || DateTime.Now - _startedAt > Timeout)
                {
                    log.Info("Land Here: watch stopped (mode " + cs.mode + ", armed " + cs.armed + ")");
                    Cancel(false);
                    return;
                }

                var dist = new PointLatLngAlt(cs.lat, cs.lng).GetDistance(_target);
                if (dist > _arriveRadius)
                    return;

                var mode = _landMode;
                log.InfoFormat("Land Here: arrived ({0:0.0} m), switching to {1}", dist, mode);
                Cancel(false);
                Task.Run(() =>
                {
                    try { Port.setMode(mode); }
                    catch (Exception ex) { log.Error("Land Here: setMode " + mode, ex); }
                });
            }
            catch (Exception ex)
            {
                log.Error("Land Here tick", ex);
            }
        }

        /// <summary>Stop watching for arrival. <paramref name="clearMarker"/> also removes the map marker.</summary>
        public static void Cancel(bool clearMarker)
        {
            _target = null;
            _watch?.Stop();
            if (clearMarker)
                LandingMarker.Clear();
        }
    }
}
