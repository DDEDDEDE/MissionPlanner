#if !LIB
using System;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using MissionPlanner.ArduPilot;
using MissionPlanner.Comms;
using MissionPlanner.GCSViews;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal sealed class FlightPanelCommands
    {
        internal bool Busy { get; private set; }
        internal static MAVLinkInterface Connected
        {
            get
            {
                var port = MainV2.comPort;
                return port?.BaseStream?.IsOpen == true && !port.logreadmode ? port : null;
            }
        }

        internal sealed class Target : IDisposable
        {
            internal readonly MAVLinkInterface Port;
            internal readonly MAVState Vehicle;
            internal readonly uint SysId;
            internal readonly byte CompId;
            readonly ICommsSerial _stream;
            volatile bool _closed;

            internal Target(MAVLinkInterface port, MAVState vehicle)
            {
                Port = port;
                Vehicle = vehicle;
                SysId = vehicle.sysid;
                CompId = vehicle.compid;
                _stream = port.BaseStream;
                port.CommsClose += OnClose;
            }

            void OnClose(object sender, EventArgs args) => _closed = true;

            internal bool Current => !_closed && ReferenceEquals(Port, Connected) &&
                ReferenceEquals(_stream, Port.BaseStream) && ReferenceEquals(Vehicle, Port.MAV) &&
                SysId == Vehicle.sysid && CompId == Vehicle.compid &&
                (DateTime.UtcNow - Vehicle.lastvalidpacket).TotalSeconds < 5;

            public void Dispose() => Port.CommsClose -= OnClose;
        }

        internal async Task Run(Target target, Func<Task<bool>> send, Action<bool> finished)
        {
            if (Busy) return;
            Busy = true;
            bool ok = false;
            try
            {
                for (int i = 0; i < 30 && target.Current && target.Port.giveComport; i++)
                    await Task.Delay(100);
                if (target.Current && !target.Port.giveComport) ok = await send() && target.Current;
            }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
            finally
            {
                Busy = false;
                finished(ok);
            }
        }

        internal static void Tick(Control owner, Action refresh)
        {
            var timer = new Timer { Interval = 250 };
            timer.Tick += (s, e) => refresh();
            owner.Disposed += (s, e) => timer.Dispose();
            timer.Start();
            refresh();
        }

        internal static void AttachPanel(FlightData screen, FloatingPanel panel, string label, string key)
        {
            bool shown = false;
            CheckBox enabled = null;
            enabled = screen.AddCustomCheck(label, key, false, visible => Apply());
            void Apply()
            {
                if (enabled.Checked && screen.Visible && screen.FindForm() is Form owner && owner.Visible)
                {
                    if (panel.Visible) return;
                    if (!shown && panel.DefaultLocation != null) panel.Location = panel.DefaultLocation();
                    shown = true;
                    panel.Show(owner);
                }
                else if (panel.Visible) panel.Hide();
            }
            void HideOnClose(object unused, FormClosingEventArgs e)
            {
                if (e.CloseReason != CloseReason.UserClosing) return;
                e.Cancel = true;
                enabled.Checked = false;
                panel.Hide();
            }
            panel.FormClosing += HideOnClose;
            screen.VisibleChanged += (s, e) => Apply();
            screen.Disposed += (s, e) =>
            {
                panel.FormClosing -= HideOnClose;
                if (!panel.IsDisposed && shown) panel.Close();
                panel.Dispose();
            };
            Tick(screen, Apply);
        }

        internal static void Paint(Control control, Color color) =>
            StyleLock.Set(control, control.BackColor, color);
    }

    internal sealed class ActionsPanel : FloatingPanel
    {
        static readonly Color Available = Color.FromArgb(0, 200, 255);
        readonly FlightPanelCommands _commands;
        readonly Row _speed, _altitude, _radius;
        readonly Button _fly = new Button { Text = "Fly to Coords", AutoSize = true };
        MAVState _vehicle;

        internal static void Attach(FlightData screen, Control map, Control profile, FlightPanelCommands commands)
        {
            var panel = new ActionsPanel(commands)
            {
                DefaultOpacity = 1,
                DefaultLocation = () => map.PointToScreen(new Point(8,
                    Math.Max(0, (profile.Visible ? profile.Top : map.Height) - 138)))
            };
            FlightPanelCommands.AttachPanel(screen, panel, "Actions", "Custom_Actions_Show");
        }

        ActionsPanel(FlightPanelCommands commands) : base("Actions", "Actions", new Size(310, 155))
        {
            _commands = commands;
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4 };
            Body.Controls.Add(table);
            _speed = new Row(table, 0, "Speed (m/s)", Color.FromArgb(255, 180, 50),
                () => Send(_speed, SpeedAvailable, SetSpeed));
            _altitude = new Row(table, 1, "Alt (m)", Color.FromArgb(100, 230, 140),
                () => Send(_altitude, HasGuidedTarget, SetAltitude));
            _radius = new Row(table, 2, "Loiter R (m)", Color.FromArgb(180, 140, 255),
                () => Send(_radius, v => RadiusParameter(v) != null,
                (target, value) => target.Port.setParamAsync(target.SysId, target.CompId, RadiusParameter(target.Vehicle), value)));
            table.Controls.Add(_fly, 0, 3);
            table.SetColumnSpan(_fly, 4);
            _fly.Click += (s, e) => Fly();
            FlightPanelCommands.Tick(this, RefreshFields);
        }

        static bool IsGuided(MAVState v) => string.Equals(v?.cs.mode, "GUIDED", StringComparison.OrdinalIgnoreCase);
        static bool HasGuidedTarget(MAVState v) => IsGuided(v) &&
            (v.GuidedMode.command != 0 || v.GuidedMode.x != 0 || v.GuidedMode.y != 0);

        internal static bool SpeedAvailable(MAVState v)
        {
            switch (v?.cs.mode?.ToUpperInvariant().Replace(" ", "_"))
            {
                case "GUIDED":
                case "AUTO":
                case "RTL":
                case "SMART_RTL":
                case "SMARTRTL":
                    return true;
                default:
                    return false;
            }
        }

        static string RadiusParameter(MAVState vehicle)
        {
            if (vehicle?.param.ContainsKey("WP_LOITER_RAD") == true) return "WP_LOITER_RAD";
            return vehicle?.param.ContainsKey("LOITER_RAD") == true ? "LOITER_RAD" : null;
        }

        void RefreshFields()
        {
            var vehicle = FlightPanelCommands.Connected?.MAV;
            var radius = RadiusParameter(vehicle);
            bool changed = !ReferenceEquals(_vehicle, vehicle);
            _vehicle = vehicle;
            var speed = (vehicle?.cs.targetairspeed ?? 0) / CurrentState.multiplierspeed;
            bool guidedTarget = HasGuidedTarget(vehicle);
            var altitude = guidedTarget ? vehicle.GuidedMode.z :
                (vehicle?.cs.targetalt ?? 0) / CurrentState.multiplieralt;
            var loiter = radius == null ? 0 : vehicle.param[radius].Value;
            var mode = vehicle?.cs.mode?.ToUpperInvariant();
            bool autoTarget = SpeedAvailable(vehicle) || mode == "CIRCLE" || mode == "LOITER" || mode == "QLOITER";
            double? radiusTarget = mode == "CIRCLE" && vehicle.param.ContainsKey("CIRCLE_RADIUS")
                ? vehicle.param["CIRCLE_RADIUS"].Value : radius == null ? (double?)null : loiter;
            _speed.Refresh(SpeedAvailable(vehicle), _commands.Busy, changed, speed, autoTarget ? (double?)speed : null);
            _altitude.Refresh(guidedTarget, _commands.Busy, changed, altitude, autoTarget ? (double?)altitude : null);
            _radius.Refresh(radius != null, _commands.Busy, changed, loiter, radiusTarget);
            _fly.Enabled = vehicle != null && !_commands.Busy;
        }

        async Task Send(Row row, Func<MAVState, bool> available, Func<FlightPanelCommands.Target, float, Task<bool>> send)
        {
            var port = FlightPanelCommands.Connected;
            var vehicle = port?.MAV;
            if (!ReferenceEquals(vehicle, _vehicle) || !available(vehicle) || !row.Number.TryRead(out var value)) return;
            var guidedAtClick = vehicle.GuidedMode;
            using (var target = new FlightPanelCommands.Target(port, vehicle))
                await _commands.Run(target, () => !IsDisposed && available(vehicle) &&
                    (row != _altitude || vehicle.GuidedMode.Equals(guidedAtClick))
                    ? send(target, (float)value) : Task.FromResult(false), ok =>
            {
                if (!IsDisposed && target.Current)
                    row.Result(ok, row != _altitude || vehicle.cs.firmware == Firmwares.ArduPlane);
            });
        }

        static Task<bool> SetSpeed(FlightPanelCommands.Target target, float speed) =>
            speed > 0 ? target.Port.doCommandAsync(target.SysId, target.CompId, MAVLink.MAV_CMD.DO_CHANGE_SPEED,
                target.Vehicle.cs.firmware == Firmwares.ArduPlane ? 0 : 1, speed, -1, 0, 0, 0, 0) : Task.FromResult(false);

        Task<bool> SetAltitude(FlightPanelCommands.Target selection, float altitude)
        {
            var target = selection.Vehicle.GuidedMode;
            return SetTarget(selection, target.x / 1e7, target.y / 1e7, altitude, (MAVLink.MAV_FRAME)target.frame);
        }

        async void Fly()
        {
            var port = FlightPanelCommands.Connected;
            var vehicle = port?.MAV;
            if (vehicle == null || _commands.Busy) return;
            using (var selection = new FlightPanelCommands.Target(port, vehicle))
                await Fly(selection);
        }

        async Task Fly(FlightPanelCommands.Target selection)
        {
            var vehicle = selection.Vehicle;
            if (!selection.Current) return;
            string location = "";
            if (MissionPlanner.Controls.InputBox.Show("Enter Fly To Coords", "Enter latitude;longitude;altitude",
                ref location) != DialogResult.OK) return;
            var parts = location.Split(';');
            if (!GuidedAssist.TryCoordinates(parts, out var parsed) ||
                !selection.Current || IsDisposed) return;
            parts = parsed.Split(';');
            var latitude = double.Parse(parts[0], CultureInfo.InvariantCulture);
            var longitude = double.Parse(parts[1], CultureInfo.InvariantCulture);
            var frame = HasGuidedTarget(vehicle) ? (MAVLink.MAV_FRAME)vehicle.GuidedMode.frame :
                MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT;
            var altitude = parts.Length == 3 ? float.Parse(parts[2], CultureInfo.InvariantCulture) /
                CurrentState.multiplieralt : HasGuidedTarget(vehicle) ? vehicle.GuidedMode.z :
                vehicle.cs.alt / CurrentState.multiplieralt;
            await _commands.Run(selection, async () =>
            {
                if (IsDisposed) return false;
                if (!IsGuided(vehicle)) selection.Port.setMode(selection.SysId, selection.CompId, "GUIDED");
                for (int i = 0; i < 30 && !IsGuided(vehicle) && selection.Current && !IsDisposed; i++)
                    await Task.Delay(100);
                return await SetTarget(selection, latitude, longitude, altitude, frame);
            }, ok =>
            {
                if (!ok && !IsDisposed) CustomMessageBox.Show("GUIDED 이동 명령을 적용하지 못했습니다.", "Fly to Coords");
            });
        }

        async Task<bool> SetTarget(FlightPanelCommands.Target selection, double lat, double lon,
            float altitude, MAVLink.MAV_FRAME frame)
        {
            if (!(lat >= -90 && lat <= 90 && lon >= -180 && lon <= 180) ||
                float.IsNaN(altitude) || float.IsInfinity(altitude)) return false;
            bool plane = selection.Vehicle.cs.firmware == Firmwares.ArduPlane;
            // The position-target helper ignores coordinates on either zero axis.
            if (!plane && (lat == 0 || lon == 0)) return false;
            bool Ready() => !IsDisposed && selection.Current && !selection.Port.giveComport && IsGuided(selection.Vehicle);
            if (!Ready()) return false;
            GuidedTargetBus.Notify(this);
            if (!Ready()) return false;
            if (plane)
            {
                var target = new Locationwp { lat = lat, lng = lon, alt = altitude, id = (ushort)MAVLink.MAV_CMD.WAYPOINT };
                return await selection.Port.setWPAsync(selection.SysId, selection.CompId, target, 0, frame, current: 2, use_int: true) ==
                    MAVLink.MAV_MISSION_RESULT.MAV_MISSION_ACCEPTED;
            }
            selection.Port.setPositionTargetGlobalInt(selection.SysId, selection.CompId, true, false, false, false,
                frame, lat, lon, altitude, 0, 0, 0, 0, 0);
            return true;
        }

        sealed class Row
        {
            internal readonly DragNumber Number;
            readonly Label _label, _target;
            readonly Button _set = new Button { Text = "Set", AutoSize = true };
            DateTime _feedbackUntil;
            Color _feedback;

            internal Row(TableLayoutPanel table, int row, string name, Color targetColor, Func<Task> send)
            {
                _label = StyleLock.Lock(new Label { Text = name, AutoSize = true }, BodyBack, Color.White);
                Number = StyleLock.Lock(new DragNumber(), BodyBack, Color.White);
                _target = new Label { AutoSize = true, ForeColor = targetColor };
                StyleLock.Lock(_target, BodyBack, _target.ForeColor);
                table.Controls.Add(_label, 0, row);
                table.Controls.Add(Number, 1, row);
                table.Controls.Add(_set, 2, row);
                table.Controls.Add(_target, 3, row);
                _set.Click += async (s, e) => await send();
                Number.Preview += value => FlightPanelCommands.Paint(Number, Color.DodgerBlue);
                Number.EnableDragFrom(_label);
                Number.Display(0);
            }

            internal void Result(bool ok, bool acknowledged)
            {
                _feedback = !ok ? Color.Red : acknowledged ? Color.LimeGreen : Color.DodgerBlue;
                _feedbackUntil = DateTime.UtcNow.AddSeconds(1.5);
            }

            internal void Refresh(bool available, bool busy, bool changed, double initial, double? target)
            {
                Number.Enabled = _set.Enabled = available && !busy;
                if (changed)
                {
                    Number.Display(initial);
                    FlightPanelCommands.Paint(Number, Color.White);
                }
                FlightPanelCommands.Paint(_label, available ? Available : Color.White);
                _target.Text = target?.ToString("0.##") ?? "";
                if (_feedbackUntil == default) return;
                var remaining = (_feedbackUntil - DateTime.UtcNow).TotalMilliseconds;
                FlightPanelCommands.Paint(Number, remaining > 0 && (int)(remaining / 250) % 2 == 0
                    ? _feedback : Color.White);
                if (remaining <= 0) _feedbackUntil = default;
            }
        }
    }
}
#endif
