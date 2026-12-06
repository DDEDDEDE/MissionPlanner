using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using log4net;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E16: replay a telemetry log (.tlog) and write one CSV row every 100 ms of log time.
    /// Columns: time, lat, lng, alt, roll, pitch, yaw, groundspeed, airspeed, volt, current, mode.
    /// Units are SI regardless of the MP display units: alt = m relative to home, speeds = m/s,
    /// angles = deg, volt = V, current = A, time = log timestamp (local, ms).
    /// </summary>
    public static class TlogExport
    {
        static readonly ILog log = LogManager.GetLogger(typeof(TlogExport));

        public const string Header = "time,lat,lng,alt,roll,pitch,yaw,groundspeed,airspeed,volt,current,mode";

        /// <summary>Default output file: next to the tlog, "&lt;name&gt;_10Hz.csv".</summary>
        public static string DefaultOutput(string tlog) =>
            Path.Combine(Path.GetDirectoryName(tlog) ?? "", Path.GetFileNameWithoutExtension(tlog) + "_10Hz.csv");

        /// <summary>Converts <paramref name="tlog"/>; returns the number of rows written.</summary>
        /// <param name="progress">0..100, called from the worker thread.</param>
        public static int Export(string tlog, string csv, Action<int> progress = null, CancellationToken cancel = default)
        {
            var ci = CultureInfo.InvariantCulture;
            var period = TimeSpan.FromMilliseconds(100);
            int rows = 0;

            using (var mine = new MAVLinkInterface())
            using (var fs = File.Open(tlog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) // the live tlog is still being written
            using (var w = new StreamWriter(csv, false, new UTF8Encoding(false)))
            {
                mine.logplaybackfile = new BinaryReader(new BufferedStream(fs, 1024 * 1024));
                mine.logreadmode = true;
                mine.speechenabled = false;

                w.WriteLine(Header);

                // like LogIndex: lock onto the vehicle first so MAV.cs is the aircraft, not the GCS
                try { mine.getHeartBeat(); } catch (Exception ex) { log.Warn("TlogExport heartbeat", ex); }

                var length = fs.Length;
                var next = DateTime.MinValue;
                var lastPct = -1;
                var cs = mine.MAV.cs;

                while (mine.logplaybackfile.BaseStream.Position < length)
                {
                    cancel.ThrowIfCancellationRequested();

                    MAVLink.MAVLinkMessage packet;
                    try
                    {
                        packet = mine.readPacket();
                    }
                    catch (EndOfStreamException)
                    {
                        break;
                    }
                    if (packet == null || packet.Length == 0 || packet.sysid == 255) continue;

                    var t = mine.lastlogread;
                    if (t == DateTime.MinValue) continue;

                    if (next == DateTime.MinValue)
                        next = t;
                    else if (t - next > TimeSpan.FromSeconds(2))
                        next = t; // gap in the log: don't emit seconds of duplicate rows

                    if (t < next) continue;

                    cs.UpdateCurrentSettings(null, true, mine);
                    while (t >= next)
                    {
                        w.Write(next.ToString("yyyy-MM-dd HH:mm:ss.fff", ci)); w.Write(',');
                        w.Write(cs.lat.ToString("0.0000000", ci)); w.Write(',');
                        w.Write(cs.lng.ToString("0.0000000", ci)); w.Write(',');
                        w.Write((cs.alt / CurrentState.multiplieralt).ToString("0.00", ci)); w.Write(',');
                        w.Write(cs.roll.ToString("0.00", ci)); w.Write(',');
                        w.Write(cs.pitch.ToString("0.00", ci)); w.Write(',');
                        w.Write(cs.yaw.ToString("0.00", ci)); w.Write(',');
                        w.Write((cs.groundspeed / CurrentState.multiplierspeed).ToString("0.00", ci)); w.Write(',');
                        w.Write((cs.airspeed / CurrentState.multiplierspeed).ToString("0.00", ci)); w.Write(',');
                        w.Write(cs.battery_voltage.ToString("0.00", ci)); w.Write(',');
                        w.Write(cs.current.ToString("0.00", ci)); w.Write(',');
                        w.WriteLine(Csv(cs.mode));
                        rows++;
                        next += period;
                    }

                    var pct = (int)(mine.logplaybackfile.BaseStream.Position * 100 / Math.Max(1, length));
                    if (pct != lastPct)
                    {
                        lastPct = pct;
                        progress?.Invoke(pct);
                    }
                }
            }

            log.InfoFormat("TlogExport {0} -> {1}: {2} rows", tlog, csv, rows);
            return rows;
        }

        static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
