using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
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
                    var client = new Comms.TcpSerial { client = new TcpClient("127.0.0.1", 5760) };
                    MainV2.instance.InvokeIfRequired(() =>
                    {
                        MainV2.comPort.BaseStream = client;
                        MainV2.instance.doConnect(MainV2.comPort, "preset", "5760", false, false);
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
    }
}
