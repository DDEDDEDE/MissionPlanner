#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MissionPlanner.GCSViews;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E13: BATT WARN/CRIT thresholds and failsafe actions. Lives in its own DATA tab ("Battery",
    /// after Messages), so the rows are stacked vertically and wrap to the tab width.
    /// </summary>
    internal sealed class BatteryPanel : Panel
    {
        internal const string LowCapacity = "BATT_LOW_MAH", CriticalCapacity = "BATT_CRT_MAH";
        const string LowVoltage = "BATT_LOW_VOLT", CriticalVoltage = "BATT_CRT_VOLT";
        static readonly Font HeaderFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        readonly FlightPanelCommands _commands;
        readonly Dictionary<string, Threshold> _thresholds = new Dictionary<string, Threshold>();
        readonly Dictionary<string, ComboBox> _actions = new Dictionary<string, ComboBox>();
        readonly FlowLayoutPanel _stack;
        FlowLayoutPanel _row;
        readonly Label _used = MakeLabel("");
        readonly Label _warningLabel = MakeHeader("BATT WARN"), _criticalLabel = MakeHeader("BATT CRIT");
        readonly CheckBox _volts, _capacity;
        MAVState _vehicle;
        object _stream;
        double _initialVoltage;
        bool _refreshing;
        internal event Action<string, double> ThresholdPreview;

        internal BatteryPanel(FlightPanelCommands commands)
        {
            _commands = commands;
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = FloatingPanel.BodyBack;
            ForeColor = Color.White;
            _stack = Lock(new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = Point.Empty, Padding = new Padding(4)
            });
            Controls.Add(_stack);

            NewRow();
            _volts = AddCondition("Volt Cond", LowVoltage, CriticalVoltage);
            _capacity = AddCondition("Cap Cond", LowCapacity, CriticalCapacity);
            NewRow().Controls.Add(_warningLabel);
            NewRow();
            AddThreshold(LowVoltage, "V", 0.1);
            AddThreshold(LowCapacity, "mAh", 10);
            NewRow().Controls.Add(MakeLabel("Action"));
            AddAction("BATT_FS_LOW_ACT");
            NewRow().Controls.Add(_criticalLabel);
            NewRow();
            AddThreshold(CriticalVoltage, "V", 0.1);
            AddThreshold(CriticalCapacity, "mAh", 10);
            NewRow().Controls.Add(MakeLabel("Action"));
            AddAction("BATT_FS_CRT_ACT");
            NewRow().Controls.Add(_used);

            StyleLock.Lock(this, BackColor, ForeColor);
            Resize += (s, e) => FitRows();
            FitRows();
            FlightPanelCommands.Tick(this, RefreshValues);
        }

        static T Lock<T>(T control) where T : Control => StyleLock.Lock(control, FloatingPanel.BodyBack, Color.White);

        static Label MakeLabel(string text) =>
            Lock(new Label { Text = text, AutoSize = true, Margin = new Padding(3, 6, 3, 0) });

        static Label MakeHeader(string text) =>
            Lock(new Label { Text = text, AutoSize = true, Font = HeaderFont, Margin = new Padding(3, 8, 3, 0) });

        /// <summary>Starts a new line; its items wrap when the tab is narrower than the line.</summary>
        FlowLayoutPanel NewRow()
        {
            _row = Lock(new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty
            });
            _stack.Controls.Add(_row);
            return _row;
        }

        /// <summary>Caps every line at the visible width so the line wraps instead of being cut.</summary>
        void FitRows()
        {
            int width = Math.Max(80, ClientSize.Width - _stack.Padding.Horizontal - 2);
            foreach (Control row in _stack.Controls)
            {
                row.MaximumSize = new Size(width, 0);
                foreach (Control item in row.Controls)
                    if (item is ComboBox list && list.Tag is int wanted)
                        list.Width = Math.Max(60, Math.Min(wanted, width - 8));
            }
        }

        CheckBox AddCondition(string text, string low, string critical)
        {
            var box = Lock(new CheckBox { Text = text, AutoSize = true, Margin = new Padding(3, 3, 12, 3) });
            _row.Controls.Add(box);
            box.Click += async (s, e) => await SetCondition(low, critical, box.Checked);
            return box;
        }

        void AddThreshold(string key, string unit, double step)
        {
            var input = new DragNumber(step) { Width = 60, AccessibleName = key };
            var percent = MakeLabel("");
            // unit, value and percent stay together when the line wraps
            var group = Lock(new FlowLayoutPanel
            {
                WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 0, 8, 0)
            });
            var unitLabel = MakeLabel(unit);
            unitLabel.MinimumSize = new Size(30, 0);
            group.Controls.Add(unitLabel);
            group.Controls.Add(input);
            percent.MinimumSize = new Size(36, 0);
            group.Controls.Add(percent);
            _row.Controls.Add(group);
            _thresholds.Add(key, new Threshold(input, percent));
            input.Preview += value =>
            {
                UpdatePercent(key, value);
                ThresholdPreview?.Invoke(key, value);
            };
            input.Committed += async value => await SetThreshold(key, value);
        }

        void AddAction(string key)
        {
            var list = new ComboBox { Width = 120, Tag = 120, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = key };
            _actions.Add(key, list);
            _row.Controls.Add(list);
            list.SelectionChangeCommitted += async (s, e) =>
            {
                var port = FlightPanelCommands.Connected;
                var vehicle = port?.MAV;
                if (!ReferenceEquals(vehicle, _vehicle) || !Has(vehicle, key) ||
                    !(list.SelectedItem is KeyValuePair<int, string> option)) return;
                using (var target = new FlightPanelCommands.Target(port, vehicle))
                    await _commands.Run(target, async () =>
                    {
                        var prior = Value(vehicle, key);
                        return !ConfirmChange(target, (key, prior, option.Key)) ||
                            await Set(target, key, option.Key);
                    }, ok => Finish(ok, null));
            };
        }

        /// <summary>Sizes an action list to its longest option so names such as "Loiter to QLand" are not cut.</summary>
        void FitActionList(ComboBox list)
        {
            int widest = 0;
            foreach (KeyValuePair<int, string> option in list.Items)
                widest = Math.Max(widest, TextRenderer.MeasureText(option.Value ?? "", list.Font).Width);
            int wanted = Math.Max(90, widest + SystemInformation.VerticalScrollBarWidth + 12);
            list.Tag = wanted;
            list.DropDownWidth = wanted;
            FitRows();
        }

        internal static bool Has(MAVState v, string key) => v?.param.ContainsKey(key) == true;
        internal static float Value(MAVState v, string key) => Has(v, key) ? (float)v.param[key].Value : 0;

        internal void PreviewCapacity(string key, double value)
        {
            if (IsDisposed) return;
            _thresholds[key].Input.Display(value);
            UpdatePercent(key, value);
        }

        void UpdatePercent(string key, double value)
        {
            double reference = key.EndsWith("_VOLT", StringComparison.Ordinal) ? _initialVoltage :
                Value(_vehicle, "BATT_CAPACITY");
            _thresholds[key].Percent.Text = reference > 0 ? (value / reference).ToString("P0") : "—";
        }

        void RefreshValues()
        {
            var port = FlightPanelCommands.Connected;
            var v = port?.MAV;
            var stream = port?.BaseStream;
            if (!ReferenceEquals(_vehicle, v) || !ReferenceEquals(_stream, stream))
            {
                _vehicle = v;
                _stream = stream;
                _initialVoltage = 0;
                foreach (var action in _actions.Values) action.Items.Clear();
                foreach (var threshold in _thresholds.Values) threshold.Last = float.NaN;
            }
            if (_initialVoltage <= 0 && v?.cs.battery_voltage > 0) _initialVoltage = v.cs.battery_voltage;
            _refreshing = true;
            foreach (var pair in _thresholds)
            {
                var row = pair.Value;
                row.Input.Enabled = !_commands.Busy && Has(v, pair.Key);
                float actual = Value(v, pair.Key);
                if (!row.Last.Equals(actual) && !row.Input.Capture)
                {
                    row.Last = actual;
                    row.Input.Display(actual);
                }
                if (row.Input.TryRead(out var displayed)) UpdatePercent(pair.Key, displayed);
            }
            RefreshCondition(_volts, LowVoltage, CriticalVoltage);
            RefreshCondition(_capacity, LowCapacity, CriticalCapacity);
            foreach (var pair in _actions)
            {
                var list = pair.Value;
                list.Enabled = !_commands.Busy && Has(v, pair.Key);
                if (!Has(v, pair.Key)) continue;
                var current = (int)Value(v, pair.Key);
                if (list.Items.Count == 0)
                {
                    list.DisplayMember = "Value";
                    foreach (var option in ParameterMetaDataRepository.GetParameterOptionsInt(pair.Key,
                        v.cs.firmware.ToString())) list.Items.Add(option);
                    FitActionList(list);
                }
                int index = list.Items.Cast<KeyValuePair<int, string>>().ToList().FindIndex(entry => entry.Key == current);
                if (index < 0)
                {
                    index = list.Items.Add(new KeyValuePair<int, string>(current, current.ToString()));
                    FitActionList(list);
                }
                if (!list.DroppedDown) list.SelectedIndex = index;
                list.Enabled &= list.Items.Count > 1;
            }
            _used.Text = v == null ? "" : $"Used {v.cs.battery_usedmah:0} mAh";
            RefreshAlerts(v);
            _refreshing = false;
        }

        void RefreshAlerts(MAVState vehicle)
        {
            var state = vehicle?.cs;
            var capacity = Value(vehicle, "BATT_CAPACITY");
            var measuredVoltage = state?.battery_voltage ?? 0;
            var remaining = capacity > 0 && state?.battery_usedmah >= 0
                ? Math.Max(0, capacity - state.battery_usedmah) : double.PositiveInfinity;
            bool AtOrBelow(string voltage, string mah)
            {
                var voltageLimit = Value(vehicle, voltage);
                var capacityLimit = Value(vehicle, mah);
                return (voltageLimit > 0 && measuredVoltage > 0 && measuredVoltage <= voltageLimit) ||
                    (capacityLimit > 0 && remaining <= capacityLimit);
            }
            bool flash = DateTime.UtcNow.Millisecond < 500;
            bool critical = AtOrBelow(CriticalVoltage, CriticalCapacity);
            FlightPanelCommands.Paint(_criticalLabel, flash && critical ? Color.Red : Color.White);
            FlightPanelCommands.Paint(_warningLabel, flash && !critical && AtOrBelow(LowVoltage, LowCapacity)
                ? Color.OrangeRed : Color.White);
        }

        void RefreshCondition(CheckBox box, string low, string critical)
        {
            bool active = Value(_vehicle, low) > 0 || Value(_vehicle, critical) > 0;
            box.Checked = active;
            box.Enabled = !_commands.Busy && Has(_vehicle, low) && Has(_vehicle, critical) &&
                (active || Restore(_vehicle, low) > 0 || Restore(_vehicle, critical) > 0);
        }

        internal static bool ValidPair(double low, double critical) =>
            low >= 0 && critical >= 0 && (low == 0 || critical == 0 || low > critical);

        internal async Task SetThreshold(string key, double raw)
        {
            var port = FlightPanelCommands.Connected;
            var v = port?.MAV;
            if (_refreshing || _commands.Busy || !ReferenceEquals(v, _vehicle) || !Has(v, key)) return;
            var voltage = key.EndsWith("_VOLT", StringComparison.Ordinal);
            var low = voltage ? LowVoltage : LowCapacity;
            var critical = voltage ? CriticalVoltage : CriticalCapacity;
            float value = (float)raw;
            if (!ValidPair(key == low ? value : Value(v, low), key == critical ? value : Value(v, critical)))
            {
                var warning = "BATT WARN은 BATT CRIT보다 커야 합니다 (0은 해제).";
                v.cs.messageHigh = warning;
                Finish(false, key, false);
                CustomMessageBox.Show(warning, "Battery");
                return;
            }
            using (var target = new FlightPanelCommands.Target(port, v))
                await _commands.Run(target, async () =>
                {
                    if (!ConfirmChange(target, (key, Value(v, key), value))) return true;
                    return ValidPair(key == low ? value : Value(v, low), key == critical ? value : Value(v, critical)) &&
                        await Set(target, key, value);
                }, ok => Finish(ok, key));
        }

        async Task SetCondition(string low, string critical, bool enable)
        {
            var port = FlightPanelCommands.Connected;
            var v = port?.MAV;
            if (_commands.Busy || !ReferenceEquals(v, _vehicle) || !Has(v, low) || !Has(v, critical)) return;
            using (var target = new FlightPanelCommands.Target(port, v))
                await _commands.Run(target, async () =>
            {
                var oldLow = Value(v, low);
                var oldCritical = Value(v, critical);
                var lowValue = enable ? Restore(v, low) : 0;
                var criticalValue = enable ? Restore(v, critical) : 0;
                if (enable && !ValidPair(lowValue, criticalValue)) return false;
                if (!ConfirmChange(target, (low, oldLow, lowValue), (critical, oldCritical, criticalValue))) return true;
                if (enable)
                {
                    if (!ValidPair(lowValue, Value(v, critical))) return false;
                    return await Set(target, low, lowValue) && ValidPair(Value(v, low), criticalValue) &&
                        await Set(target, critical, criticalValue);
                }
                Settings.Instance[RestoreKey(v, low)] = oldLow.ToString("R", CultureInfo.InvariantCulture);
                Settings.Instance[RestoreKey(v, critical)] = oldCritical.ToString("R", CultureInfo.InvariantCulture);
                Settings.Instance.Save();
                return await Set(target, critical, 0) && await Set(target, low, 0);
            }, ok => Finish(ok, null));
        }

        static string RestoreKey(MAVState v, string key) => $"Custom_BatteryRestore_{v.cs.firmware}_{v.sysid}_{key}";

        static float Restore(MAVState v, string key) => v != null &&
            float.TryParse(Settings.Instance[RestoreKey(v, key)], NumberStyles.Float, CultureInfo.InvariantCulture, out var saved) &&
            saved > 0 && !float.IsInfinity(saved) ? saved : 0;

        static bool ImmediateRisk(MAVState vehicle, string key, float value)
        {
            if (value <= 0) return false;
            var state = vehicle.cs;
            var capacity = Value(vehicle, "BATT_CAPACITY");
            if (key.EndsWith("_VOLT", StringComparison.Ordinal))
                return state.battery_voltage > 0 && value >= state.battery_voltage;
            return key.EndsWith("_MAH", StringComparison.Ordinal) && capacity > 0 && state.battery_usedmah >= 0 &&
                value >= Math.Max(0, capacity - state.battery_usedmah);
        }

        bool ConfirmChange(FlightPanelCommands.Target target, params (string key, float before, float after)[] changes)
        {
            var vehicle = target.Vehicle;
            if (!target.Current || IsDisposed) return false;
            if (vehicle.cs.armed && changes.Any(change => change.after == 0 && change.before != 0))
            {
                CustomMessageBox.Show("ARM 상태에서는 배터리 failsafe 임계값을 끄거나 동작을 None으로 바꿀 수 없습니다.", "Battery");
                return false;
            }
            var risk = changes.Any(change => ImmediateRisk(vehicle, change.key, change.after));
            var text = $"FC {target.SysId} 배터리 설정\n" +
                string.Join("\n", changes.Select(change => $"{change.key}: {change.before:G} → {change.after:G}"));
            if (vehicle.cs.armed) text += "\nARM 상태입니다.";
            if (risk) text += "\n현재 전압 또는 남은 용량 기준으로 failsafe가 즉시 발동할 수 있습니다.";
            return CustomMessageBox.Show(text, "Battery", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes &&
                target.Current && !IsDisposed && changes.All(change => Value(vehicle, change.key).Equals(change.before)) &&
                (risk || !changes.Any(change => ImmediateRisk(vehicle, change.key, change.after)));
        }

        async Task<bool> Set(FlightPanelCommands.Target target, string key, float value) =>
            !IsDisposed && target.Current && !target.Port.giveComport && Has(target.Vehicle, key) &&
            (value != 0 || !target.Vehicle.cs.armed || Value(target.Vehicle, key) == 0) &&
            await target.Port.setParamAsync(target.SysId, target.CompId, key, value) &&
            target.Current && Value(target.Vehicle, key).Equals(value);

        void Finish(bool ok, string key, bool report = true)
        {
            if (IsDisposed) return;
            if (key != null)
            {
                _thresholds[key].Last = float.NaN;
                ThresholdPreview?.Invoke(key, Value(FlightPanelCommands.Connected?.MAV, key));
            }
            RefreshValues();
            if (!ok && report) CustomMessageBox.Show("FC 파라미터 쓰기를 확인하지 못했습니다. 현재 값을 확인하세요.", "Battery");
        }

        sealed class Threshold
        {
            internal readonly DragNumber Input;
            internal readonly Label Percent;
            internal float Last = float.NaN;

            internal Threshold(DragNumber input, Label percent)
            {
                Input = input;
                Percent = percent;
            }
        }
    }
}
#endif
