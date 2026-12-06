using System;
using System.Collections.Generic;
using System.Linq;
using MissionPlanner.Utilities;

namespace MissionPlanner.CustomGcs.AltProfile
{
    public struct TracePoint
    {
        public double DistKm;
        public float Alt;      // m, relative to home
        public float Volt;
        public float Current;
    }

    public class MissionPoint
    {
        public int WpNo;
        public double DistKm;
        public float Alt;      // m, relative to home
    }

    /// <summary>One Armed→Disarmed cycle, shown as a stats overlay (E3).</summary>
    public class FlightSnapshot
    {
        public double StartKm, EndKm;
        public float PeakAlt;
        // cumulative values at disarm time
        public double DistM;
        public double TimeS;
        public int BatRemaining;
        public double UsedMah;
        public double MahPerKm => DistM > 10 ? UsedMah / (DistM / 1000.0) : 0;
        public double KmLeft(double capacityMah) =>
            MahPerKm > 0 ? Math.Max(0, capacityMah - UsedMah) / MahPerKm : 0;
    }

    /// <summary>
    /// Collects the flight trace and the mission/terrain profile. Not thread safe: call from the UI thread.
    /// </summary>
    public class AltProfileData
    {
        public const int MaxTracePoints = 20000;
        public const int MaxSnapshots = 100;

        public readonly List<TracePoint> Trace = new List<TracePoint>();
        public readonly List<MissionPoint> Mission = new List<MissionPoint>();
        public readonly List<KeyValuePair<double, float>> Terrain = new List<KeyValuePair<double, float>>();
        public readonly List<FlightSnapshot> Snapshots = new List<FlightSnapshot>();

        public double DistTraveledM { get; private set; }
        public double TotalTimeS { get; private set; }
        public double MahBaseline { get; private set; } = double.NaN;
        public float PeakTerrainAlt { get; private set; }
        public double MissionKm => Mission.Count == 0 ? 0 : Mission[Mission.Count - 1].DistKm;
        public double TraceKm => DistTraveledM / 1000.0;

        PointLatLngAlt _lastPos;
        DateTime _lastSample = DateTime.MinValue;
        bool _wasArmed;
        double _segStartKm;
        float _segPeak;
        DateTime _segStartTime;
        float _segStartTimeInAir;
        int _missionHash;

        /// <summary>Raised when an Armed→Disarmed cycle completes.</summary>
        public event Action<FlightSnapshot> SnapshotAdded;

        /// <summary>Raised when the mission profile was rebuilt (new max WP alt).</summary>
        public event Action MissionChanged;

        public void Clear(double currentUsedMah)
        {
            Trace.Clear();
            Snapshots.Clear();
            DistTraveledM = 0;
            TotalTimeS = 0;
            MahBaseline = currentUsedMah;
            _lastPos = null;
            _segPeak = 0;
        }

        /// <summary>Sample the current vehicle state. Call ~5 Hz.</summary>
        public void Sample(CurrentState cs)
        {
            if (cs == null || (cs.lat == 0 && cs.lng == 0))
                return;

            if (double.IsNaN(MahBaseline))
                MahBaseline = cs.battery_usedmah;

            var now = DateTime.Now;
            var pos = new PointLatLngAlt(cs.lat, cs.lng, cs.alt);

            if (cs.armed && !_wasArmed)
            {
                _segStartKm = TraceKm;
                _segPeak = 0;
                _segStartTime = now;
                _segStartTimeInAir = cs.timeInAir;
                _lastPos = pos;
            }

            if (cs.armed)
            {
                if (_lastPos != null)
                {
                    var d = _lastPos.GetDistance(pos);
                    if (d < 500) // ignore GPS jumps / teleports (SITL restart)
                        DistTraveledM += d;
                }
                _lastPos = pos;
                _segPeak = Math.Max(_segPeak, cs.alt);

                if ((now - _lastSample).TotalMilliseconds >= 200)
                {
                    _lastSample = now;
                    Trace.Add(new TracePoint
                    {
                        DistKm = TraceKm, Alt = cs.alt, Volt = (float)cs.battery_voltage, Current = (float)cs.current
                    });
                    if (Trace.Count > MaxTracePoints)
                        Trace.RemoveRange(0, Trace.Count - MaxTracePoints);
                }
            }

            if (!cs.armed && _wasArmed)
            {
                var segTime = cs.timeInAir > _segStartTimeInAir
                    ? cs.timeInAir - _segStartTimeInAir
                    : (now - _segStartTime).TotalSeconds;
                TotalTimeS += segTime;
                var snap = new FlightSnapshot
                {
                    StartKm = _segStartKm,
                    EndKm = TraceKm,
                    PeakAlt = _segPeak,
                    DistM = DistTraveledM,
                    TimeS = TotalTimeS,
                    BatRemaining = cs.battery_remaining,
                    UsedMah = Math.Max(0, cs.battery_usedmah - MahBaseline)
                };
                Snapshots.Add(snap);
                if (Snapshots.Count > MaxSnapshots)
                    Snapshots.RemoveRange(0, Snapshots.Count - MaxSnapshots);
                SnapshotAdded?.Invoke(snap);
            }

            _wasArmed = cs.armed;
        }

        /// <summary>Rebuild mission + terrain profile when the FC mission or home changed.</summary>
        public void UpdateMission(IDictionary<int, MAVLink.mavlink_mission_item_int_t> wps, PointLatLngAlt home)
        {
            var hash = 17;
            foreach (var kv in wps.OrderBy(a => a.Key))
                hash = hash * 31 + kv.Value.x ^ kv.Value.y ^ (int)(kv.Value.z * 100) ^ kv.Value.command;
            if (home != null)
                hash = hash * 31 + (int)(home.Lat * 1e6) ^ (int)(home.Lng * 1e6);
            if (hash == _missionHash)
                return;
            _missionHash = hash;

            Mission.Clear();
            Terrain.Clear();
            PeakTerrainAlt = 0;

            if (home == null || (home.Lat == 0 && home.Lng == 0) || wps.Count < 2)
            {
                MissionChanged?.Invoke();
                return;
            }

            var homeAsl = home.Alt;
            var path = new List<KeyValuePair<PointLatLngAlt, int>>();
            path.Add(new KeyValuePair<PointLatLngAlt, int>(new PointLatLngAlt(home.Lat, home.Lng, 0), 0));
            var last = path[0].Key;

            foreach (var kv in wps.OrderBy(a => a.Key).Where(a => a.Key > 0))
            {
                var wp = kv.Value;
                if (!IsNavCommand(wp.command))
                    continue;
                double lat = wp.x / 1e7, lng = wp.y / 1e7;
                if (lat == 0 && lng == 0)
                {
                    lat = last.Lat;
                    lng = last.Lng;
                }
                double alt = wp.z;
                switch ((MAVLink.MAV_FRAME)wp.frame)
                {
                    case MAVLink.MAV_FRAME.GLOBAL:
                    case MAVLink.MAV_FRAME.GLOBAL_INT:
                        alt = wp.z - homeAsl;
                        break;
                    case MAVLink.MAV_FRAME.GLOBAL_TERRAIN_ALT:
                    case MAVLink.MAV_FRAME.GLOBAL_TERRAIN_ALT_INT:
                        alt = wp.z + srtm.getAltitude(lat, lng).alt - homeAsl;
                        break;
                }
                var p = new PointLatLngAlt(lat, lng, alt);
                path.Add(new KeyValuePair<PointLatLngAlt, int>(p, kv.Key));
                last = p;
            }

            double dist = 0;
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0)
                    dist += path[i - 1].Key.GetDistance(path[i].Key) / 1000.0;
                Mission.Add(new MissionPoint { WpNo = path[i].Value, DistKm = dist, Alt = (float)path[i].Key.Alt });
            }

            // terrain samples along the path (~200 samples)
            if (dist > 0)
            {
                var step = Math.Max(dist / 200.0, 0.005);
                double cum = 0;
                for (int i = 1; i < path.Count; i++)
                {
                    var a = path[i - 1].Key;
                    var b = path[i].Key;
                    var legKm = a.GetDistance(b) / 1000.0;
                    var n = Math.Max(1, (int)Math.Ceiling(legKm / step));
                    for (int s = 0; s <= n; s++)
                    {
                        var f = (double)s / n;
                        var la = a.Lat + (b.Lat - a.Lat) * f;
                        var ln = a.Lng + (b.Lng - a.Lng) * f;
                        var t = srtm.getAltitude(la, ln);
                        if (t.currenttype == srtm.tiletype.invalid)
                            continue;
                        var rel = (float)(t.alt - homeAsl);
                        Terrain.Add(new KeyValuePair<double, float>(cum + legKm * f, rel));
                        PeakTerrainAlt = Math.Max(PeakTerrainAlt, rel);
                    }
                    cum += legKm;
                }
            }

            MissionChanged?.Invoke();
        }

        static bool IsNavCommand(ushort cmd)
        {
            // MAV_CMD 16..95 are NAV commands (waypoint, loiter, land, takeoff, VTOL...)
            return cmd >= 16 && cmd < 100;
        }
    }
}
