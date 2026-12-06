using System;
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
    /// Remembers how the last single-vehicle SITL was started and can restart it with the same
    /// arguments (E4 "SITL Rst").
    /// </summary>
    public static class SitlRestart
    {
        static readonly ILog log = LogManager.GetLogger(typeof(SitlRestart));

        static ProcessStartInfo _last;

        /// <summary>Raised on the UI thread after a restart has reconnected (charts reset etc.).</summary>
        public static event Action Restarted;

        public static void Remember(ProcessStartInfo psi)
        {
            _last = new ProcessStartInfo(psi.FileName, psi.Arguments)
            {
                WorkingDirectory = psi.WorkingDirectory,
                WindowStyle = psi.WindowStyle,
                UseShellExecute = true
            };
        }

        public static bool HasStartInfo => _last != null;

        /// <summary>True when a SITL process we started is still alive.</summary>
        public static bool IsRunning
        {
            get
            {
                try
                {
                    return SITL.simulator.Any(p =>
                    {
                        try { return !p.HasExited; } catch { return false; }
                    });
                }
                catch { return false; }
            }
        }

        public static async Task<bool> RestartAsync()
        {
            if (_last == null)
                throw new InvalidOperationException("SITL 실행 정보가 없습니다. SIMULATION 화면에서 먼저 SITL 을 시작하세요.");

            log.Info("SITL restart: " + _last.FileName + " " + _last.Arguments);

            // must be read before the disconnect below closes the socket
            var target = ResolveReconnectTarget(_last.Arguments);
            log.Info("SITL restart: reconnect target " + target.host + ":" + target.port + " (" + target.source + ")");

            MainV2.instance.InvokeIfRequired(() =>
            {
                try { MainV2.instance.doDisconnect(MainV2.comPort); } catch (Exception ex) { log.Warn(ex); }
            });

            foreach (var p in SITL.simulator.ToList())
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
            }
            SITL.simulator.Clear();

            await Task.Delay(1500);

            SITL.simulator.Add(Process.Start(_last));

            await Task.Delay(2000);

            var connected = false;
            for (int attempt = 0; attempt < 5 && !connected; attempt++)
            {
                try
                {
                    var client = new Comms.TcpSerial { client = new TcpClient(target.host, target.port) };
                    MainV2.instance.InvokeIfRequired(() =>
                    {
                        MainV2.comPort.BaseStream = client;
                        MainV2.instance.doConnect(MainV2.comPort, "preset",
                            target.port.ToString(CultureInfo.InvariantCulture), false, false);
                    });
                    connected = true;
                }
                catch (Exception ex)
                {
                    log.Warn("SITL reconnect attempt " + attempt, ex);
                    await Task.Delay(1000);
                }
            }

            if (connected)
                MainV2.instance.InvokeIfRequired(() => Restarted?.Invoke());

            return connected;
        }

        /// <summary>
        /// Where to reconnect after the restart.
        /// 1. The TCP endpoint of the current link: it is the address that demonstrably reached this
        ///    SITL, including port forwards/portproxy and a manual connect to another instance.
        /// 2. Otherwise the SITL's own listen port from its arguments (<see cref="PortFromArgs"/>).
        /// </summary>
        public static (string host, int port, string source) ResolveReconnectTarget(string sitlArgs)
        {
            var fromArgs = PortFromArgs(sitlArgs);
            try
            {
                if (MainV2.comPort?.BaseStream is Comms.TcpSerial tcp &&
                    tcp.client?.Client?.RemoteEndPoint is IPEndPoint ep)
                {
                    var host = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4().ToString() : ep.Address.ToString();
                    if (ep.Port != fromArgs)
                        log.Warn("SITL restart: link port " + ep.Port + " differs from SITL args port " + fromArgs + "; using the link");
                    return (host, ep.Port, "current link");
                }
            }
            catch (Exception ex)
            {
                log.Warn("SITL restart: reading current endpoint", ex);
            }
            return ("127.0.0.1", fromArgs, "SITL args");
        }

        /// <summary>
        /// SERIAL0 TCP port the SITL listens on: base port (default 5760, <c>--base-port N</c>)
        /// + 10 * instance (<c>-I N</c> / <c>--instance N</c>) + the <c>--serial0 tcp:N</c> offset.
        /// </summary>
        public static int PortFromArgs(string args)
        {
            args = " " + (args ?? "") + " ";
            int Get(string pattern, int def)
            {
                var m = Regex.Match(args, pattern);
                return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : def;
            }
            var basePort = Get(@"\s--base-port[=\s]+(\d+)", 5760);
            var instance = Get(@"\s(?:-I\s*|--instance[=\s]+)(\d+)\s", 0);
            var offset = Get(@"\s--serial0[=\s]+tcp:(\d+)", 0);
            // tcp:N is an offset from the instance base; a full port number is taken as-is
            return offset >= 1024 ? offset : basePort + 10 * instance + offset;
        }
    }
}
