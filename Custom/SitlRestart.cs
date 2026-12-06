using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using log4net;
using MissionPlanner.Controls;
using MissionPlanner.GCSViews;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E4 "SITL Rst": remembers how the last single-vehicle SITL was started (hook in SITL.StartSITL) and
    /// restarts exactly that process with the same arguments.
    /// <para>Only offered while the current link is that SITL's own link: a process started from the
    /// remembered start info is alive and the link is a loopback TCP connection to its SERIAL0 port.
    /// Any other SITL, port forward, UDP/serial link or real vehicle disables it.</para>
    /// </summary>
    public static class SitlRestart
    {
        static readonly ILog log = LogManager.GetLogger(typeof(SitlRestart));

        static ProcessStartInfo _last;
        static int _port = -1;
        static bool _busy;

        /// <summary>Raised on the UI thread after a restart has reconnected and a heartbeat was received.</summary>
        public static event Action Restarted;

        public static void Remember(ProcessStartInfo psi)
        {
            _last = new ProcessStartInfo(psi.FileName, psi.Arguments)
            {
                WorkingDirectory = psi.WorkingDirectory,
                WindowStyle = psi.WindowStyle,
                UseShellExecute = true
            };
            _port = PortFromArgs(psi.Arguments);
            log.Info("SITL restart: remembered " + psi.FileName + " " + psi.Arguments + " (SERIAL0 tcp " + _port + ")");
        }

        public static bool HasStartInfo => _last != null && _port > 0;

        /// <summary>SERIAL0 address of the remembered SITL, e.g. "127.0.0.1:5770".</summary>
        public static string Address => "127.0.0.1:" + _port.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// True when the SITL we started is alive and the current link is its link (used by the Alt Profile
        /// header to enable "SITL Rst").
        /// </summary>
        public static bool IsRunning
        {
            get
            {
                try
                {
                    return !_busy && HasStartInfo && OurProcesses().Any(p => !p.HasExited) && OwnsCurrentLink();
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>Processes started from the remembered start info (Process.StartInfo keeps it).</summary>
        static List<Process> OurProcesses()
        {
            var res = new List<Process>();
            if (_last == null) return res;
            foreach (var p in SITL.simulator.ToList())
            {
                try
                {
                    if (string.Equals(p.StartInfo.FileName, _last.FileName, StringComparison.OrdinalIgnoreCase) &&
                        p.StartInfo.Arguments == _last.Arguments)
                        res.Add(p);
                }
                catch
                {
                    // process objects not started by us have no StartInfo
                }
            }
            return res;
        }

        /// <summary>Current link = loopback TCP to the remembered SITL's SERIAL0 port.</summary>
        static bool OwnsCurrentLink()
        {
            if (!(MainV2.comPort?.BaseStream is Comms.TcpSerial tcp) || !tcp.IsOpen) return false;
            if (!(tcp.client?.Client?.RemoteEndPoint is IPEndPoint ep)) return false;
            var addr = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4() : ep.Address;
            return IPAddress.IsLoopback(addr) && ep.Port == _port;
        }

        /// <summary>Restarts the SITL. Returns true once reconnected; every failure throws with the reason and
        /// the real address (so callers never need a fixed "5760" text).</summary>
        public static async Task<bool> RestartAsync()
        {
            if (_busy) throw new InvalidOperationException("SITL 재시작 진행 중입니다.");
            if (!HasStartInfo)
                throw new InvalidOperationException("SITL 실행 정보가 없습니다. SIMULATION 화면에서 먼저 SITL 을 시작하세요.");
            if (!OwnsCurrentLink())
                throw new InvalidOperationException("현재 연결이 이 SITL(" + Address + ") 의 연결이 아닙니다.");

            _busy = true;
            try
            {
                log.Info("SITL restart: " + _last.FileName + " " + _last.Arguments + " -> " + Address);

                MainV2.instance.InvokeIfRequired(() =>
                {
                    try { MainV2.instance.doDisconnect(MainV2.comPort); } catch (Exception ex) { log.Warn(ex); }
                });

                // only the process(es) of this SITL, not every simulator MP started
                foreach (var p in OurProcesses())
                {
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    SITL.simulator.Remove(p);
                }

                await Task.Delay(1500);
                SITL.simulator.Add(Process.Start(_last));
                await Task.Delay(2000);

                for (int attempt = 0; attempt < 8; attempt++)
                {
                    // the user connected to something else meanwhile: leave it alone
                    if (MainV2.comPort?.BaseStream != null && MainV2.comPort.BaseStream.IsOpen)
                        throw new InvalidOperationException("재시작 대기 중 다른 연결이 열려 자동 연결을 중단했습니다.");

                    Comms.TcpSerial client = null;
                    try
                    {
                        client = new Comms.TcpSerial { client = new TcpClient("127.0.0.1", _port) };
                        var ok = false;
                        MainV2.instance.InvokeIfRequired(() =>
                        {
                            MainV2.comPort.BaseStream = client;
                            MainV2.instance.doConnect(MainV2.comPort, "preset",
                                _port.ToString(CultureInfo.InvariantCulture), false, false);
                            // doConnect also returns when the handshake failed: require a live MAVLink link
                            ok = ReferenceEquals(MainV2.comPort.BaseStream, client) && client.IsOpen &&
                                 DateTime.UtcNow - MainV2.comPort.MAV.lastvalidpacket < TimeSpan.FromSeconds(5);
                        });
                        if (ok)
                        {
                            log.Info("SITL restart: reconnected to " + Address);
                            MainV2.instance.InvokeIfRequired(() => Restarted?.Invoke());
                            return true;
                        }
                        log.Warn("SITL reconnect attempt " + attempt + ": no heartbeat");
                    }
                    catch (InvalidOperationException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        log.Warn("SITL reconnect attempt " + attempt, ex);
                    }

                    // close a failed client unless doConnect already did / it is now the active stream
                    try
                    {
                        if (client != null && !(ReferenceEquals(MainV2.comPort.BaseStream, client) && client.IsOpen))
                            client.Close();
                    }
                    catch { }
                    await Task.Delay(1000);
                }

                throw new InvalidOperationException("SITL 재시작 후 " + Address + " 재연결(heartbeat) 실패");
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>
        /// SERIAL0 TCP port the SITL listens on: base port (default 5760, <c>--base-port N</c>)
        /// + 10 * instance (<c>-I N</c> / <c>--instance N</c>) + the <c>--serial0 tcp:N</c> offset.
        /// Returns -1 when SERIAL0 is not TCP (<c>--serial0 udp:/uart:...</c>) or a number is out of range.
        /// </summary>
        public static int PortFromArgs(string args)
        {
            args = " " + (args ?? "") + " ";
            bool Get(string pattern, int def, out int value)
            {
                value = def;
                var m = Regex.Match(args, pattern);
                return !m.Success || int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out value);
            }

            if (!Get(@"\s--base-port[=\s]+(\d+)", 5760, out var basePort) ||
                !Get(@"\s(?:-I\s*|--instance[=\s]+)(\d+)\s", 0, out var instance))
                return -1;

            var offset = 0;
            var serial0 = Regex.Match(args, @"\s--serial0[=\s]+""?([^\s""]+)");
            if (serial0.Success)
            {
                var m = Regex.Match(serial0.Groups[1].Value, @"^tcp:(\d+)(?::wait)?$", RegexOptions.IgnoreCase);
                if (!m.Success || !int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out offset))
                    return -1; // udp:, uart:, sim:, tcpclient: ... are not a local TCP listener
            }

            // tcp:N is an offset from the instance base; a full port number is taken as-is
            var port = offset >= 1024 ? offset : (long)basePort + 10L * instance + offset;
            return port > 0 && port <= 65535 ? (int)port : -1;
        }
    }
}
