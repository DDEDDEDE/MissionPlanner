#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal sealed class QuickCommands
    {
        readonly Form _owner;
        readonly ToolStrip _menu;
        readonly Timer _timer = new Timer { Interval = 300 };
        readonly List<ToolStripButton> _buttons = new List<ToolStripButton>();
        readonly ToolStripButton _arm, _checks, _takeoff;
        readonly Bitmap _takeoffIcon, _landIcon;
        bool _busy;

        internal static void Attach(MainV2 owner) => new QuickCommands(owner, owner.MainMenu,
            () => MainV2.View?.ShowScreen("Simulation"));

        QuickCommands(Form owner, ToolStrip menu, Action showSimulation)
        {
            _owner = owner;
            _menu = menu;
            AddMode("QSTAB", "QSTABILIZE", "✥");
            _arm = Add("ARM", "⏻", s => ArmAsync(s));
            AddMode("AUTO", "AUTO", "▶");
            AddMode("RTL", "RTL", "⌂");
            AddMode("LOITER", "LOITER", "⟳");
            AddMode("FBWA", "FBWA", "✈");
            AddMode("CIRCLE", "CIRCLE", "○");
            _takeoff = Add("TAKEOFF", "↑", TakeoffOrLandAsync);
            _takeoffIcon = (Bitmap)_takeoff.Image;
            _landIcon = IconFor("↓", Brushes.Orange);
            _takeoff.Disposed += (s, e) => _landIcon.Dispose();
            Add("REBOOT", "↻", RebootAsync);
            Add("PREFLT", "⚙", s => SendCommand(s, MAVLink.MAV_CMD.PREFLIGHT_CALIBRATION, p3: 1));
            _checks = Add("ARMCHK", "✓", ToggleChecksAsync);
            var sitl = MakeButton("SITL", "▣");
            sitl.ToolTipText = "SIMULATION 화면 열기";
            sitl.Click += (s, e) => showSimulation();
            _buttons.Add(sitl);
            // Right alignment lays out collection order from right to left.
            foreach (var button in _buttons.AsEnumerable().Reverse())
                _menu.Items.Add(button);
            _owner.Disposed += (s, e) => _timer.Dispose();
            _timer.Tick += (s, e) => Refresh();
            Refresh();
            _timer.Start();
        }

        ToolStripButton Add(string text, string symbol, Func<Selection, Task<bool>> execute)
        {
            var button = MakeButton(text, symbol);
            button.Click += async (s, e) => await ExecuteAsync(button.Text, execute);
            _buttons.Add(button);
            return button;
        }

        void AddMode(string label, string mode, string symbol)
        {
            var button = Add(label, symbol, s => ConfirmModeAsync(s, mode));
            button.Tag = mode;
            button.ToolTipText = mode + " 모드로 전환";
        }

        static ToolStripButton MakeButton(string text, string symbol)
        {
            var bitmap = IconFor(symbol, Brushes.LightGreen);
            var button = new ToolStripButton(text, bitmap)
            {
                Alignment = ToolStripItemAlignment.Right, DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                TextImageRelation = TextImageRelation.ImageAboveText, ImageScaling = ToolStripItemImageScaling.None,
                AutoToolTip = false, Margin = new Padding(1), Overflow = ToolStripItemOverflow.AsNeeded,
                ToolTipText = text
            };
            button.Disposed += (s, e) => bitmap.Dispose();
            return button;
        }

        static Bitmap IconFor(string symbol, Brush brush)
        {
            var bitmap = new Bitmap(23, 18);
            using (var g = Graphics.FromImage(bitmap))
            using (var font = new Font("Segoe UI Symbol", 12))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(symbol, font, brush, new RectangleF(0, 0, bitmap.Width, bitmap.Height), format);
            return bitmap;
        }

        void Refresh()
        {
            var target = Selection.Capture();
            bool connected = target != null && !_busy;
            foreach (var button in _buttons)
            {
                if (button.Text == "SITL") continue;
                button.Enabled = connected && (!(button.Tag is string mode) || target.Supports(mode));
                if (button.Text == "PREFLT" || button.Text == "REBOOT")
                    button.Enabled &= target != null && !target.Vehicle.cs.armed;
            }

            bool armed = target?.Vehicle.cs.armed == true;
            _arm.Text = armed ? "DISARM" : "ARM";
            bool hasChecks = target?.Vehicle.param.ContainsKey("ARMING_CHECK") == true;
            _checks.Enabled = connected && !armed && hasChecks;
            _checks.Text = hasChecks && target.Vehicle.param["ARMING_CHECK"].Value == 0 ? "ARMCHK OFF" : "ARMCHK";
            bool airborne = target?.Airborne == true;
            _takeoff.Text = airborne ? "LAND" : "TAKEOFF";
            var icon = airborne ? _landIcon : _takeoffIcon;
            if (!ReferenceEquals(_takeoff.Image, icon)) _takeoff.Image = icon;
            _takeoff.ForeColor = airborne ? Color.Orange : _menu.ForeColor;
            _takeoff.Enabled = connected && armed && (airborne ? target.Supports(target.LandMode) : target.CanTakeoff);
        }

        async Task ExecuteAsync(string title, Func<Selection, Task<bool>> execute)
        {
            var selected = Selection.Capture();
            if (selected == null || _busy) return;
            _busy = true;
            Refresh();
            try
            {
                if (!await execute(selected))
                    CustomMessageBox.Show("FC가 명령을 확인하지 않았습니다.", title);
            }
            catch (Exception ex) { CustomMessageBox.Show(ex.Message, title); }
            finally
            {
                _busy = false;
                if (!_owner.IsDisposed) Refresh();
            }
        }

        static bool Confirm(string text, string title) =>
            CustomMessageBox.Show(text, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;

        static async Task<bool> ConfirmModeAsync(Selection selection, string mode)
        {
            if (ModeIs(selection, mode)) return true;
            if (selection.Airborne)
            {
                var warning = mode == "QSTABILIZE" || mode == "FBWA" ? "비행 중 — 추락 위험" : "비행 중 모드 전환";
                if (!Confirm($"{warning}\nFC {selection.Vehicle.sysid}: {selection.Vehicle.cs.mode} → {mode}", mode)) return true;
            }
            return await SetModeAsync(selection, mode);
        }

        static async Task<bool> ArmAsync(Selection selection)
        {
            bool arm = !selection.Vehicle.cs.armed;
            var title = arm ? "ARM" : "DISARM";
            bool airborne = selection.Airborne;
            if (!Confirm((!arm && airborne ? "비행 중 — 추락 위험\n" : "") +
                $"FC {selection.Vehicle.sysid}에 {title} 명령을 보내시겠습니까?", title)) return true;
            if (!arm && !airborne && selection.Airborne) return false;
            return selection.Current && selection.Vehicle.cs.armed != arm &&
                await selection.Port.doARMAsync(selection.Vehicle.sysid, selection.Vehicle.compid, arm);
        }

        static async Task<bool> ToggleChecksAsync(Selection selection)
        {
            if (selection.Vehicle.cs.armed || !selection.Vehicle.param.ContainsKey("ARMING_CHECK")) return false;
            var prior = selection.Vehicle.param["ARMING_CHECK"].Value;
            int next = prior == 0 ? 1 : 0;
            if (!Confirm($"FC {selection.Vehicle.sysid}의 ARMING_CHECK를 {prior}에서 {next}(으)로 변경하시겠습니까?", "ARMCHK"))
                return true;
            if (!selection.Current || selection.Vehicle.cs.armed || !selection.Vehicle.param.ContainsKey("ARMING_CHECK") ||
                selection.Vehicle.param["ARMING_CHECK"].Value != prior) return false;
            return await selection.Port.setParamAsync(selection.Vehicle.sysid, selection.Vehicle.compid, "ARMING_CHECK", next) &&
                selection.Vehicle.param["ARMING_CHECK"].Value == next;
        }

        static Task<bool> RebootAsync(Selection selection) =>
            Confirm($"FC {selection.Vehicle.sysid}를 재시작하시겠습니까?", "REBOOT")
                ? SendCommand(selection, MAVLink.MAV_CMD.PREFLIGHT_REBOOT_SHUTDOWN, p1: 1) : Task.FromResult(true);

        static Task<bool> SendCommand(Selection selection, MAVLink.MAV_CMD command, float p1 = 0, float p3 = 0)
        {
            if (!selection.Current || selection.Vehicle.cs.armed) return Task.FromResult(false);
            return selection.Port.doCommandAsync(selection.Vehicle.sysid, selection.Vehicle.compid, command,
                p1, 0, p3, 0, 0, 0, 0);
        }

        static async Task<bool> SetModeAsync(Selection selection, string mode)
        {
            if (!selection.Current || !selection.Supports(mode)) return false;
            if (ModeIs(selection, mode)) return true;
            selection.Port.setMode(selection.Vehicle.sysid, selection.Vehicle.compid, mode);
            for (int i = 0; i < 30 && selection.Current; i++)
            {
                if (ModeIs(selection, mode)) return true;
                await Task.Delay(100);
            }
            return false;
        }

        static bool ModeIs(Selection selection, string mode) =>
            string.Equals(selection.Vehicle.cs.mode, mode, StringComparison.OrdinalIgnoreCase);

        async Task<bool> TakeoffOrLandAsync(Selection selection)
        {
            if (selection.Airborne)
            {
                var landMode = selection.LandMode;
                if (!Confirm($"비행 중 착륙\nFC {selection.Vehicle.sysid}: {selection.Vehicle.cs.mode} → {landMode}", "LAND"))
                    return true;
                return selection.Airborne && await SetModeAsync(selection, landMode);
            }
            if (!selection.CanTakeoff) return false;
            using (var prompt = new Form
            {
                Text = "TAKEOFF", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MaximizeBox = false, MinimizeBox = false
            })
            {
                var controls = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Padding = new Padding(10) };
                var altitude = new NumericUpDown { Minimum = 2, Maximum = 100, Value = 10, Width = 65 };
                var takeoff = new Button { Text = "TAKEOFF", DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel };
                controls.Controls.AddRange(new Control[] { new Label { Text = "이륙 높이 (m), GUIDED로 전환", AutoSize = true },
                    altitude, takeoff, cancel });
                prompt.Controls.Add(controls);
                prompt.CancelButton = cancel;
                if (prompt.ShowDialog(_owner) != DialogResult.OK) return true;
                var previousMode = selection.Vehicle.cs.mode;
                if (!selection.Current || !selection.CanTakeoff || !await SetModeAsync(selection, "GUIDED") ||
                    !selection.Current || !selection.Vehicle.cs.armed || selection.Airborne) return false;
                bool accepted = await selection.Port.doCommandAsync(selection.Vehicle.sysid, selection.Vehicle.compid,
                    MAVLink.MAV_CMD.TAKEOFF, 0, 0, 0, 0, 0, 0, (float)altitude.Value);
                if (!accepted && selection.Current && !selection.Airborne && ModeIs(selection, "GUIDED"))
                    await SetModeAsync(selection, previousMode);
                return accepted;
            }
        }

        sealed class Selection
        {
            internal readonly MAVLinkInterface Port;
            internal readonly MAVState Vehicle;
            List<KeyValuePair<int, string>> _modes;

            Selection(MAVLinkInterface port)
            {
                Port = port;
                Vehicle = port.MAV;
            }

            internal static Selection Capture()
            {
                var port = MainV2.comPort;
                return port?.BaseStream?.IsOpen == true && !port.logreadmode ? new Selection(port) : null;
            }

            internal bool Current => ReferenceEquals(MainV2.comPort, Port) && Port.BaseStream?.IsOpen == true &&
                !Port.logreadmode && ReferenceEquals(Port.MAV, Vehicle);

            bool QuadPlane => Vehicle.param.ContainsKey("Q_ENABLE") && Vehicle.param["Q_ENABLE"].Value > 0;
            internal bool Airborne => Vehicle.cs.armed && (Vehicle.cs.alt / CurrentState.multiplieralt >= 2 ||
                Vehicle.cs.landed_state == (byte)MAVLink.MAV_LANDED_STATE.IN_AIR);
            internal bool CanTakeoff => Vehicle.cs.armed && !Airborne && Supports("GUIDED") &&
                (QuadPlane ? ModeIs(this, "QSTABILIZE") : Vehicle.cs.firmware == MissionPlanner.ArduPilot.Firmwares.ArduCopter2 &&
                    (ModeIs(this, "STABILIZE") || ModeIs(this, "GUIDED")));
            internal string LandMode => QuadPlane ? "QLAND" : "LAND";

            internal bool Supports(string mode) => (_modes ?? (_modes = MissionPlanner.ArduPilot.Common.getModesList(Vehicle.cs.firmware)))?
                .Any(entry => string.Equals(entry.Value, mode, StringComparison.OrdinalIgnoreCase)) == true;
        }
    }
}
#endif
