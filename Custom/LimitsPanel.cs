#if !LIB
using System;
using System.Drawing;
using System.Windows.Forms;
using MissionPlanner.CustomGcs.AltProfile;
using MissionPlanner.GCSViews;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    internal sealed class LimitsPanel : FloatingPanel
    {
        static readonly Color Available = Color.FromArgb(0, 200, 255);
        readonly DragNumber _min, _max, _low, _critical, _terrain;
        readonly Button _lowSet, _criticalSet, _apply;
        readonly Label _minName, _maxName, _lowName, _criticalName, _terrainName;
        readonly Label _description = new Label { AutoSize = true };
        readonly TableLayoutPanel _table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        readonly BatteryPanel _battery;
        readonly FlightPanelCommands _commands;
        float _lastLow = float.NaN, _lastCritical = float.NaN;
        MAVState _lastVehicle;
        bool _settingAltitude;
        bool _lowPending, _criticalPending;

        internal static void Attach(FlightData screen, Control map, AltProfileControl profile, BatteryPanel battery,
            FlightPanelCommands commands)
        {
            var panel = new LimitsPanel(profile, battery, commands)
            {
                DefaultLocation = () => map.PointToScreen(new Point(8, 8))
            };
            FlightPanelCommands.AttachPanel(screen, panel, "Warning Limits", "Custom_WarningLimits_Show");
        }

        LimitsPanel(AltProfileControl profile, BatteryPanel battery, FlightPanelCommands commands)
            : base("WarningLimits", "Warnings & Limits Setting", new Size(350, 225))
        {
            _battery = battery;
            _commands = commands;
            Body.Controls.Add(_table);
            _max = AddNumber(0, "AGL-High (m)", out _maxName);
            _min = AddNumber(1, "AGL-Low (m)", out _minName);
            _low = AddNumber(2, "Absolute-Low (mAh)", out _lowName, 10);
            _critical = AddNumber(3, "RH-Low (mAh)", out _criticalName, 10);
            _terrain = AddNumber(4, "Terrain Avoidance (m)", out _terrainName);
            _lowSet = AddButton(2, "Set");
            _criticalSet = AddButton(3, "Set");
            _apply = AddButton(4, "Apply");
            _table.Controls.Add(_description, 0, 5);
            _table.SetColumnSpan(_description, 3);
            _terrain.Display(0);
            LoadAltitude();
            AltProfileControl.LimitsChanged += LoadAltitude;
            Disposed += (s, e) => AltProfileControl.LimitsChanged -= LoadAltitude;
            _min.Preview += value => SetAltitude(value, AltProfileControl.MaxAlt);
            _max.Preview += value => SetAltitude(AltProfileControl.MinAlt, value);
            _min.Committed += value => LoadAltitude();
            _max.Committed += value => LoadAltitude();
            _low.Preview += value =>
            {
                _lowPending = true;
                battery.PreviewCapacity(BatteryPanel.LowCapacity, value);
            };
            _critical.Preview += value =>
            {
                _criticalPending = true;
                battery.PreviewCapacity(BatteryPanel.CriticalCapacity, value);
            };
            _lowSet.Click += async (s, e) =>
            {
                if (ReferenceEquals(_lastVehicle, FlightPanelCommands.Connected?.MAV) && _low.TryRead(out var value))
                    await battery.SetThreshold(BatteryPanel.LowCapacity, value);
            };
            _criticalSet.Click += async (s, e) =>
            {
                if (ReferenceEquals(_lastVehicle, FlightPanelCommands.Connected?.MAV) && _critical.TryRead(out var value))
                    await battery.SetThreshold(BatteryPanel.CriticalCapacity, value);
            };
            _apply.Click += (s, e) => ApplyTerrain();
            battery.ThresholdPreview += LoadFuelPreview;
            Disposed += (s, e) => battery.ThresholdPreview -= LoadFuelPreview;
            FlightPanelCommands.Tick(this, () => RefreshFields(profile.Visible));
        }

        DragNumber AddNumber(int row, string text, out Label name, double step = 1)
        {
            name = StyleLock.Lock(new Label { Text = text, AutoSize = true }, BodyBack, Available);
            var input = new DragNumber(step);
            _table.Controls.Add(name, 0, row);
            _table.Controls.Add(input, 1, row);
            return input;
        }

        Button AddButton(int row, string text)
        {
            var button = new Button { Text = text, AutoSize = true };
            _table.Controls.Add(button, 2, row);
            return button;
        }

        void SetAltitude(double min, double max)
        {
            if (min < 0 || max < min + 1 || max > 100000) return;
            _settingAltitude = true;
            try { AltProfileControl.SetLimits((float)min, (float)max); }
            finally { _settingAltitude = false; }
        }

        void LoadAltitude()
        {
            if (_settingAltitude || IsDisposed) return;
            _min.Display(AltProfileControl.MinAlt);
            _max.Display(AltProfileControl.MaxAlt);
        }

        void LoadFuelPreview(string key, double value)
        {
            if (key == BatteryPanel.LowCapacity)
            {
                _lowPending = false;
                _low.Display(value);
            }
            else if (key == BatteryPanel.CriticalCapacity)
            {
                _criticalPending = false;
                _critical.Display(value);
            }
        }

        void RefreshFields(bool profileVisible)
        {
            var vehicle = FlightPanelCommands.Connected?.MAV;
            if (!ReferenceEquals(_lastVehicle, vehicle))
            {
                _lastVehicle = vehicle;
                _lastLow = _lastCritical = float.NaN;
                _lowPending = _criticalPending = false;
            }
            RefreshFuel(vehicle, BatteryPanel.LowCapacity, _low, _lowSet, _lowName, ref _lastLow, _lowPending);
            RefreshFuel(vehicle, BatteryPanel.CriticalCapacity, _critical, _criticalSet, _criticalName,
                ref _lastCritical, _criticalPending);
            FlightPanelCommands.Paint(_minName, profileVisible ? Available : Color.LightGray);
            FlightPanelCommands.Paint(_maxName, profileVisible ? Available : Color.LightGray);
            bool terrain = TerrainAvailable();
            _terrain.Enabled = _apply.Enabled = terrain;
            FlightPanelCommands.Paint(_terrainName, terrain ? Available : Color.LightGray);
        }

        void RefreshFuel(MAVState vehicle, string key, DragNumber input, Button set, Label label, ref float last, bool pending)
        {
            bool available = BatteryPanel.Has(vehicle, key);
            input.Enabled = set.Enabled = available && !_commands.Busy;
            FlightPanelCommands.Paint(label, available ? Available : Color.LightGray);
            float value = BatteryPanel.Value(vehicle, key);
            if (last.Equals(value) || input.Capture || pending) return;
            last = value;
            input.Display(value);
        }

        static bool TerrainAvailable()
        {
            var plan = MainV2.instance?.FlightPlanner;
            return plan?.CHK_verifyheight.Checked == true && plan.HasShiftableMissionAltitude;
        }

        void ApplyTerrain()
        {
            if (!TerrainAvailable() || !_terrain.TryRead(out var metres) || metres == 0 ||
                metres != Math.Truncate(metres) || metres < int.MinValue || metres > int.MaxValue) return;
            int changed = MissionAltitude.MissionAltShift((int)metres);
            if (changed <= 0)
            {
                _description.Text = "변경할 수 있는 WP 고도를 확인하세요.";
                return;
            }
            _description.Text = $"PLAN {changed}개 갱신 · FC Write 필요";
            _terrain.Display(0);
            CustomMessageBox.Show("PLAN 임무 고도를 변경했습니다. FC Write 필요.", Text);
        }
    }
}
#endif
