using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using log4net;
using MissionPlanner.ArduPilot;
using MissionPlanner.Comms;
using MissionPlanner.Utilities;
using Timer = System.Windows.Forms.Timer;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E11 "Land Here" (precision landing, manual V1.6.3 p.7-8/p.43, CHANGELOG): fly to a point in GUIDED,
    /// then switch to QLAND (VTOL, regardless of Q_GUIDED_MODE) or LAND once within 3 m. No timeout; the job
    /// ends on arrival, disarm, a LAND/QLAND mode, leaving GUIDED, or a lost link.
    /// <para>The job is pinned to the link and vehicle it was started for (<see cref="Context"/>): it is
    /// re-validated after the confirmation, before every send, after every await and on every tick, and every
    /// command goes to the captured sysid/compid. It is dropped when another GUIDED target appears
    /// (<see cref="GuidedTargetBus"/>, a new MP guided target, or the vehicle's own target telemetry).</para>
    /// </summary>
    public static class LandHere
    {
        static readonly ILog log = LogManager.GetLogger(typeof(LandHere));

        /// <summary>Minimum relative altitude (m) for the menu item to be offered.</summary>
        public const double MinAltM = 2.0;

        /// <summary>Arrival radius (manual V1.6.3 p.43 / CHANGELOG: "3m 이내 도달 시 QLAND/Land").</summary>
        public const double ArriveRadiusM = 3.0;

        /// <summary>A link with no valid packet for this long counts as lost.</summary>
        static readonly TimeSpan StaleLink = TimeSpan.FromSeconds(3);

        static readonly TimeSpan ConfirmTimeout = TimeSpan.FromSeconds(3);

        /// <summary>Our identity on <see cref="GuidedTargetBus"/>.</summary>
        static readonly object Token = new object();

        /// <summary>Link + vehicle a Land Here request belongs to.</summary>
        public sealed class Context
        {
            internal MAVLinkInterface Port;
            internal ICommsSerial Stream;
            internal MAVState Mav;
            internal byte SysId, CompId;
            public string LandMode { get; internal set; }
            /// <summary>QuadPlane with Q_GUIDED_MODE=0: ArduPlane loiters around a guided point instead of
            /// hovering over it, so it may never come within <see cref="ArriveRadiusM"/>.</summary>
            public bool LoiterApproach { get; internal set; }
        }

        sealed class Job
        {
            public Context Ctx;
            public PointLatLngAlt Target;
            public int TargetSub = -1;
            public volatile bool ForeignTarget;
            public bool Landing;
        }

        static Job _job;
        static int _busy;
        static Timer _watch;
        static bool _hooked;

        public static bool Active => _job != null;

        /// <summary>Captures the current link/vehicle, or returns null with the reason it is not possible.</summary>
        public static Context Capture(out string reason)
        {
            reason = null;
            try
            {
                var port = MainV2.comPort;
                var stream = port?.BaseStream;
                if (stream == null || !stream.IsOpen) { reason = "연결 안 됨"; return null; }
                var mav = port.MAV;
                if (DateTime.UtcNow - mav.lastvalidpacket > StaleLink) { reason = "텔레메트리 끊김"; return null; }
                var cs = mav.cs;
                if (!cs.armed) { reason = "Disarmed"; return null; }
                if (cs.alt / CurrentState.multiplieralt < MinAltM) { reason = "지상 (고도 < 2 m)"; return null; }

                var landMode = LandModeFor(mav);
                if (landMode == null) { reason = "착륙 모드 없음 (고정익 Plane)"; return null; }
                var modes = MissionPlanner.ArduPilot.Common.getModesList(cs.firmware).Select(m => m.Value).ToList();
                if (!modes.Any(m => m.Equals("GUIDED", StringComparison.OrdinalIgnoreCase)) ||
                    !modes.Any(m => m.Equals(landMode, StringComparison.OrdinalIgnoreCase)))
                {
                    reason = cs.firmware + " 에 GUIDED/" + landMode + " 모드 없음";
                    return null;
                }

                return new Context
                {
                    Port = port, Stream = stream, Mav = mav, SysId = (byte)mav.sysid, CompId = mav.compid,
                    LandMode = landMode,
                    LoiterApproach = landMode == "QLAND" && mav.param.ContainsKey("Q_GUIDED_MODE") &&
                                     mav.param["Q_GUIDED_MODE"].Value < 1
                };
            }
            catch (Exception ex)
            {
                reason = ex.Message;
                return null;
            }
        }

        /// <summary>Menu visibility rule (manual p.7): connected + armed + alt &gt;= 2 m (+ a landing mode).</summary>
        public static bool Available() => Capture(out _) != null;

        /// <summary>QLAND for a QuadPlane, LAND otherwise; null for a fixed-wing Plane.</summary>
        static string LandModeFor(MAVState mav)
        {
            if (mav.cs.firmware != Firmwares.ArduPlane)
                return "LAND";
            return mav.param.ContainsKey("Q_ENABLE") && mav.param["Q_ENABLE"].Value >= 1 ? "QLAND" : null;
        }

        /// <summary>True while <paramref name="c"/> is still the active link and vehicle with fresh telemetry.</summary>
        public static bool StillValid(Context c, out string reason)
        {
            reason = null;
            if (c == null) { reason = "no context"; return false; }
            if (!ReferenceEquals(MainV2.comPort, c.Port) || !ReferenceEquals(c.Port.BaseStream, c.Stream))
            { reason = "연결 변경"; return false; }
            if (!c.Stream.IsOpen) { reason = "연결 끊김"; return false; }
            if (!ReferenceEquals(c.Port.MAV, c.Mav)) { reason = "기체 변경"; return false; }
            if (DateTime.UtcNow - c.Mav.lastvalidpacket > StaleLink) { reason = "텔레메트리 끊김"; return false; }
            return true;
        }

        static bool IsMode(Context c, string mode) =>
            string.Equals(c.Mav.cs.mode, mode, StringComparison.OrdinalIgnoreCase);

        static bool ValidPoint(double lat, double lng) =>
            !double.IsNaN(lat) && !double.IsNaN(lng) && !double.IsInfinity(lat) && !double.IsInfinity(lng) &&
            Math.Abs(lat) <= 90 && Math.Abs(lng) <= 180 && !(lat == 0 && lng == 0);

        /// <summary>
        /// GUIDED to (lat,lng) at the current altitude with the target acceptance confirmed, then watch for
        /// arrival. Returns null on success, otherwise the reason.
        /// </summary>
        public static async Task<string> StartAsync(Context c, double lat, double lng)
        {
            if (!ValidPoint(lat, lng)) return "좌표 오류";
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return "이전 Land Here 요청 처리 중";
            try
            {
                if (!StillValid(c, out var why)) return why;
                Hook();
                Cancel(false, null);

                var altM = c.Mav.cs.alt / CurrentState.multiplieralt;
                var target = new PointLatLngAlt(lat, lng, altM);
                log.InfoFormat("Land Here: {0}:{1} {2:0.0000000},{3:0.0000000} alt {4:0.0} m -> {5}", c.SysId, c.CompId,
                    lat, lng, altM, c.LandMode);

                // other owners of a guided target (E8 Fly to ...) drop theirs
                GuidedTargetBus.Notify(Token);

                var job = new Job { Ctx = c, Target = target };
                var err = await Task.Run(() => SendTarget(job)).ConfigureAwait(true);
                if (err == null && !StillValid(c, out why)) err = why;
                if (err == null && !IsMode(c, "GUIDED")) err = "GUIDED 아님 (" + c.Mav.cs.mode + ")";
                if (err != null)
                {
                    Unsubscribe(job);
                    log.Warn("Land Here: start failed: " + err);
                    return err;
                }

                _job = job;
                LandingMarker.Set(lat, lng);
                _watch.Start();
                return null;
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        /// <summary>Worker thread: GUIDED + target to the captured ids, confirmed by MISSION_ACK (Plane) or the
        /// vehicle's POSITION_TARGET_GLOBAL_INT (others).</summary>
        static string SendTarget(Job job)
        {
            var c = job.Ctx;
            var t = job.Target;
            try
            {
                if (!IsMode(c, "GUIDED"))
                {
                    c.Port.setMode(c.SysId, c.CompId, "GUIDED");
                    var until = DateTime.Now + ConfirmTimeout;
                    while (!IsMode(c, "GUIDED") && DateTime.Now < until) Thread.Sleep(100);
                    if (!IsMode(c, "GUIDED")) return "GUIDED 전환 실패";
                }
                if (!StillValid(c, out var why)) return why;

                var confirmed = new ManualResetEventSlim(false);
                var reportedOurs = false;
                job.TargetSub = c.Port.SubscribeToPacketType(MAVLink.MAVLINK_MSG_ID.POSITION_TARGET_GLOBAL_INT, m =>
                {
                    try
                    {
                        var p = m.ToStructure<MAVLink.mavlink_position_target_global_int_t>();
                        var near = new PointLatLngAlt(p.lat_int / 1e7, p.lon_int / 1e7).GetDistance(job.Target) < 2.0;
                        if (near)
                        {
                            reportedOurs = true;
                            confirmed.Set();
                        }
                        else if (reportedOurs)
                            job.ForeignTarget = true; // the vehicle reported our target, now a different one
                    }
                    catch { }
                    return true;
                }, c.SysId, c.CompId);

                var wp = new Locationwp
                {
                    id = (ushort)MAVLink.MAV_CMD.WAYPOINT, lat = t.Lat, lng = t.Lng, alt = (float)t.Alt,
                    frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT
                };
                if (c.Mav.cs.firmware == Firmwares.ArduPlane)
                {
                    var ans = c.Port.setWP(c.SysId, c.CompId, wp, 0, MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, 2);
                    if (ans != MAVLink.MAV_MISSION_RESULT.MAV_MISSION_ACCEPTED) return "목표 거부 (" + ans + ")";
                    confirmed.Set();
                }
                else
                {
                    c.Port.setPositionTargetGlobalInt(c.SysId, c.CompId, true, false, false, false,
                        MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, t.Lat, t.Lng, t.Alt, 0, 0, 0, 0, 0);
                    if (!confirmed.Wait(ConfirmTimeout)) return "목표 수락 확인 안 됨 (POSITION_TARGET_GLOBAL_INT)";
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            _watch = new Timer { Interval = 250 };
            _watch.Tick += Tick;
            SitlRestart.Restarted += OnSitlRestarted;
            GuidedTargetBus.TargetChanged += OnTargetChanged;
        }

        /// <summary>Releases the timer and subscriptions (DATA screen disposed).</summary>
        public static void Shutdown()
        {
            Cancel(false, null);
            if (!_hooked) return;
            _hooked = false;
            SitlRestart.Restarted -= OnSitlRestarted;
            GuidedTargetBus.TargetChanged -= OnTargetChanged;
            _watch.Dispose();
            _watch = null;
        }

        static void OnSitlRestarted() => Cancel(true, null);

        static void OnTargetChanged(object source)
        {
            if (ReferenceEquals(source, Token)) return;
            if (_job == null) return;
            var main = MainV2.instance;
            if (main != null && main.IsHandleCreated && main.InvokeRequired)
                main.BeginInvoke((Action)(() => Cancel(false, "다른 GUIDED 목표")));
            else
                Cancel(false, "다른 GUIDED 목표");
        }

        static void Tick(object sender, EventArgs e)
        {
            var job = _job;
            if (job == null)
            {
                _watch.Stop();
                return;
            }
            if (job.Landing) return;

            try
            {
                var c = job.Ctx;
                if (!StillValid(c, out var why)) { Cancel(false, why); return; }

                var cs = c.Mav.cs;
                if (!cs.armed) { Cancel(false, null); return; }
                if (IsMode(c, "LAND") || IsMode(c, "QLAND")) { Cancel(false, null); return; } // already landing
                if (!IsMode(c, "GUIDED")) { Cancel(false, "모드 변경 (" + cs.mode + ")"); return; }

                // a new guided target from MP itself (upstream Fly To Here etc.) or seen in telemetry
                var g = c.Mav.GuidedMode;
                if (job.ForeignTarget || ((g.x != 0 || g.y != 0) &&
                    new PointLatLngAlt(g.x / 1e7, g.y / 1e7).GetDistance(job.Target) > 2.0))
                {
                    Cancel(false, "다른 GUIDED 목표");
                    return;
                }

                if (cs.gpsstatus < 3 || !ValidPoint(cs.lat, cs.lng)) return; // no usable position: wait
                var dist = new PointLatLngAlt(cs.lat, cs.lng).GetDistance(job.Target);
                if (double.IsNaN(dist) || double.IsInfinity(dist) || dist > ArriveRadiusM) return;

                log.InfoFormat("Land Here: arrived ({0:0.0} m), switching to {1}", dist, c.LandMode);
                job.Landing = true;
                _ = SwitchToLand(job);
            }
            catch (Exception ex)
            {
                log.Error("Land Here tick", ex);
                Cancel(false, ex.Message);
            }
        }

        static async Task SwitchToLand(Job job)
        {
            var c = job.Ctx;
            string err = null;
            try
            {
                if (!StillValid(c, out var why)) err = why;
                else
                    err = await Task.Run(() =>
                    {
                        c.Port.setMode(c.SysId, c.CompId, c.LandMode);
                        var until = DateTime.Now + ConfirmTimeout;
                        while (!IsMode(c, c.LandMode) && DateTime.Now < until) Thread.Sleep(100);
                        return IsMode(c, c.LandMode) ? null : c.LandMode + " 전환 확인 안 됨 (" + c.Mav.cs.mode + ")";
                    }).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }
            if (ReferenceEquals(_job, job))
                Cancel(false, err);
        }

        /// <summary>Stop watching. <paramref name="clearMarker"/> also removes the map marker;
        /// <paramref name="reason"/> (if any) is shown on the HUD.</summary>
        public static void Cancel(bool clearMarker, string reason)
        {
            var job = _job;
            _job = null;
            _watch?.Stop();
            if (job != null)
            {
                Unsubscribe(job);
                if (reason != null)
                {
                    log.Info("Land Here cancelled: " + reason);
                    try { job.Ctx.Mav.cs.messageHigh = "Land Here 취소: " + reason; } catch { }
                }
            }
            if (clearMarker)
                LandingMarker.Clear();
        }

        static void Unsubscribe(Job job)
        {
            if (job.TargetSub == -1) return;
            try { job.Ctx.Port.UnSubscribeToPacketType(job.TargetSub); } catch { }
            job.TargetSub = -1;
        }
    }
}
