#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using MissionPlanner.GCSViews;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal sealed class BatteryPanel : FlowLayoutPanel
    {
        internal const string LowCapacity = "BATT_LOW_MAH", CriticalCapacity = "BATT_CRT_MAH";
        const string LowVoltage = "BATT_LOW_VOLT", CriticalVoltage = "BATT_CRT_VOLT";
        readonly FlightPanelCommands _commands;
        readonly Dictionary<string, Threshold> _thresholds = new Dictionary<string, Threshold>();
        readonly Dictionary<string, ComboBox> _actions = new Dictionary<string, ComboBox>();
        readonly Dictionary<string, float> _restore = new Dictionary<string, float>();
        readonly Label _used = new Label { AutoSize = true };
        readonly Label _warningLabel = MakeLabel("BATT WARN"), _criticalLabel = MakeLabel("BATT CRIT");
        readonly CheckBox _volts, _capacity;
        MAVState _vehicle;
        object _stream;
        double _initialVoltage;
        bool _refreshing;
        internal event Action<string, double> ThresholdPreview;

        internal static BatteryPanel Attach(Control map, FlightPanelCommands commands)
        {
            var panel = new BatteryPanel(commands);
            var host = map.Parent;
            host.Controls.Add(panel);
            void Place()
            {
                panel.SetBounds(map.Left, map.Bottom - panel.Height, map.Width, panel.Height);
                panel.BringToFront();
            }
            host.Resize += (s, e) => Place();
            map.SizeChanged += (s, e) => Place();
            Place();
            return panel;
        }

        BatteryPanel(FlightPanelCommands commands)
        {
            _commands = commands;
            Height = 45;
            WrapContents = false;
            AutoScroll = true;
            BackColor = FloatingPanel.BodyBack;
            ForeColor = Color.White;
            _volts = AddCondition("Volt Cond", LowVoltage, CriticalVoltage);
            _capacity = AddCondition("Cap Cond", LowCapacity, CriticalCapacity);
            Controls.Add(_warningLabel);
            AddThreshold(LowVoltage, "V", 0.1);
            AddThreshold(LowCapacity, "mAh", 10);
            AddAction("BATT_FS_LOW_ACT");
            Controls.Add(_criticalLabel);
            AddThreshold(CriticalVoltage, "V", 0.1);
            AddThreshold(CriticalCapacity, "mAh", 10);
            AddAction("BATT_FS_CRT_ACT");
            Controls.Add(_used);
            StyleLock.Lock(this, BackColor, ForeColor);
            FlightPanelCommands.Tick(this, RefreshValues);
        }

        static Label MakeLabel(string text) => StyleLock.Lock(new Label { Text = text, AutoSize = true },
            FloatingPanel.BodyBack, Color.White);

        CheckBox AddCondition(string text, string low, string critical)
        {
            var box = new CheckBox { Text = text, AutoSize = true };
            Controls.Add(box);
            box.Click += async (s, e) => await SetCondition(low, critical, box.Checked);
            return box;
        }

        void AddThreshold(string key, string unit, double step)
        {
            var input = new DragNumber(step) { Width = 55, AccessibleName = key };
            var percent = MakeLabel("");
            Controls.Add(MakeLabel(unit));
            Controls.Add(input);
            Controls.Add(percent);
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
            var list = new ComboBox { Width = 94, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = key };
            _actions.Add(key, list);
            Controls.Add(list);
            list.SelectionChangeCommitted += async (s, e) =>
            {
                var port = FlightPanelCommands.Connected;
                var vehicle = port?.MAV;
                if (!ReferenceEquals(vehicle, _vehicle) || !Has(vehicle, key) ||
                    !(list.SelectedItem is KeyValuePair<int, string> option)) return;
                using (var target = new FlightPanelCommands.Target(port, vehicle))
                    await _commands.Run(target, () => Set(target, key, option.Key), ok => Finish(ok, null));
            };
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
                _restore.Clear();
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
                }
                int index = list.Items.Cast<KeyValuePair<int, string>>().ToList().FindIndex(entry => entry.Key == current);
                if (index < 0) index = list.Items.Add(new KeyValuePair<int, string>(current, current.ToString()));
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
                (active || _restore.ContainsKey(low) || _restore.ContainsKey(critical));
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
                await _commands.Run(target, () =>
                    ValidPair(key == low ? value : Value(v, low), key == critical ? value : Value(v, critical))
                        ? Set(target, key, value) : Task.FromResult(false), ok => Finish(ok, key));
        }

        async Task SetCondition(string low, string critical, bool enable)
        {
            var port = FlightPanelCommands.Connected;
            var v = port?.MAV;
            if (_commands.Busy || !ReferenceEquals(v, _vehicle) || !Has(v, low) || !Has(v, critical)) return;
            if (!enable)
            {
                if (Value(v, low) > 0) _restore[low] = Value(v, low);
                if (Value(v, critical) > 0) _restore[critical] = Value(v, critical);
            }
            _restore.TryGetValue(low, out var lowValue);
            _restore.TryGetValue(critical, out var criticalValue);
            using (var target = new FlightPanelCommands.Target(port, v))
                await _commands.Run(target, async () =>
            {
                if (enable && !ValidPair(lowValue, criticalValue)) return false;
                if (enable)
                {
                    if (!ValidPair(lowValue, Value(v, critical))) return false;
                    return await Set(target, low, lowValue) && ValidPair(Value(v, low), criticalValue) &&
                        await Set(target, critical, criticalValue);
                }
                return await Set(target, critical, 0) && await Set(target, low, 0);
            }, ok => Finish(ok, null));
        }

        async Task<bool> Set(FlightPanelCommands.Target target, string key, float value) =>
            !IsDisposed && target.Current && !target.Port.giveComport && Has(target.Vehicle, key) &&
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
