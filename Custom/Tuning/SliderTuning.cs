#if !LIB
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.ArduPilot;
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    public sealed partial class SliderTuning : MyUserControl, IActivate, IDeactivate
    {
        const string Title = "Custom Slider Tuning";
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        readonly NumericUpDown _prop = new NumericUpDown { Minimum = 5, Maximum = 30, DecimalPlaces = 1, Value = 10, Width = 62 };
        readonly NumericUpDown _weight = new NumericUpDown { Minimum = 0.3m, Maximum = 50, DecimalPlaces = 2, Value = 3, Width = 66 };
        readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill };
        readonly DataGridView _rate = CreateGrid();
        readonly TrackBar _slider = new TrackBar { Minimum = 0, Maximum = 1000, Width = 235, TickStyle = TickStyle.None };
        readonly CheckBox _link = new CheckBox { Text = "Auto-Link P/I", AutoSize = true };
        readonly Label _status = new Label { AutoSize = true };
        readonly Label _sliderLabel = new Label { AutoSize = true };
        readonly TextBox _exact = new TextBox { Width = 80 };
        readonly Button _set = ButtonFor("값 변경");
        readonly Button _write = ButtonFor("Write Params");
        readonly Button _undo = ButtonFor("이전 단계");
        readonly Button _redo = ButtonFor("이후 단계");
        readonly Button _revert = ButtonFor("Stage Revert");
        readonly Button _save = ButtonFor("Save .param");
        readonly Button _load = ButtonFor("Load .param");
        readonly Button _apply = ButtonFor("Apply");
        readonly Timer _timer = new Timer { Interval = 400 };
        readonly List<Dictionary<string, double>> _history = new List<Dictionary<string, double>>();

        TuningTarget _target;
        Dictionary<string, double> _opening = new Dictionary<string, double>();
        Dictionary<string, double> _committed = new Dictionary<string, double>();
        Dictionary<string, double> _staged = new Dictionary<string, double>();
        string _prefix;
        int _historyIndex;
        bool _writing;
        bool _refreshing;
        bool _sliderDirty;

        public SliderTuning()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var presets = Flow();
            presets.Controls.AddRange(new Control[] { new Label { Text = "프롭 (in)", AutoSize = true }, _prop,
                new Label { Text = "기체 중량 (kg, 배터리 제외)", AutoSize = true }, _weight, _apply });
            foreach (var size in PidPresets.Sizes)
            {
                var preset = new RadioButton { Text = size + "″", AutoSize = true, Tag = size };
                preset.Click += (s, e) => { _prop.Value = (int)preset.Tag; ApplyPreset(); };
                presets.Controls.Add(preset);
            }
            _prop.ValueChanged += (s, e) =>
            {
                foreach (var preset in presets.Controls.OfType<RadioButton>())
                    preset.Checked = (int)preset.Tag == _prop.Value;
            };
            presets.Controls.OfType<RadioButton>().Single(p => (int)p.Tag == _prop.Value).Checked = true;
            var actions = Flow();
            actions.Controls.AddRange(new Control[] { _write, _revert, _undo, _redo, _save, _load, _link });
            var sliderRow = Flow();
            sliderRow.Controls.AddRange(new Control[] { _slider, _sliderLabel, _exact, _set });
            var ratePage = new TabPage("Custom Slider Tuning");
            ratePage.Controls.Add(_rate);
            _tabs.TabPages.Add(ratePage);
            AddQuadPlaneTab(actions);

            root.Controls.Add(presets, 0, 0);
            root.Controls.Add(actions, 0, 1);
            root.Controls.Add(_tabs, 0, 2);
            root.Controls.Add(sliderRow, 0, 3);
            root.Controls.Add(_status, 0, 4);
            Controls.Add(root);

            ConfigureGrid(_rate);
            _tabs.SelectedIndexChanged += (s, e) => { if (!_refreshing) UpdateSlider(); };
            _slider.MouseUp += (s, e) => CommitSlider();
            _slider.KeyUp += (s, e) => CommitSlider();
            _slider.Scroll += (s, e) =>
            {
                var name = SelectedName();
                if (name == null) return;
                _sliderDirty = true;
                _exact.Text = Format(SliderValue(name));
            };
            _set.Click += (s, e) =>
            {
                var name = SelectedName();
                if (name == null) return;
                if (TryValue(_exact.Text, out var value)) Edit(name, value);
                else CustomMessageBox.Show("0 이상의 숫자를 입력하세요.", Title);
            };
            _apply.Click += (s, e) => ApplyPreset();
            _revert.Click += (s, e) => Stage(new Dictionary<string, double>(_opening));
            _undo.Click += (s, e) => MoveHistory(-1);
            _redo.Click += (s, e) => MoveHistory(1);
            _save.Click += (s, e) => TransferFile(true);
            _load.Click += (s, e) => TransferFile(false);
            _write.Click += async (s, e) => await WriteAsync();
            _timer.Tick += (s, e) => RefreshTarget();
        }

        public void Activate()
        {
            if (!_writing) CaptureOpeningValues(TuningTarget.Capture());
            _timer.Start();
        }

        public void Deactivate() => _timer.Stop();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        void RefreshTarget()
        {
            if (_writing) return;
            var current = TuningTarget.Capture();
            if (!ReferenceEquals(_target?.Vehicle, current?.Vehicle) ||
                (_opening.Count == 0 && current != null && GetNames(current).Any()))
                CaptureOpeningValues(current);
            UpdateActions();
        }

        void CaptureOpeningValues(TuningTarget target)
        {
            _target = target;
            _prefix = Prefix(target);
            _opening = target == null ? new Dictionary<string, double>() :
                GetNames(target).ToDictionary(name => name, target.Value);
            _committed = new Dictionary<string, double>(_opening);
            _staged = new Dictionary<string, double>(_opening);
            _history.Clear();
            _history.Add(_staged);
            _historyIndex = 0;
            _link.Checked = false;
            ResetQuadPlaneLock();
            RefreshRows();
        }

        static string Prefix(TuningTarget target)
        {
            if (target?.Vehicle.cs.firmware == Firmwares.ArduPlane) return "Q_A_";
            if (target?.Vehicle.cs.firmware == Firmwares.ArduCopter2) return "ATC_";
            return null;
        }

        IEnumerable<string> GetNames(TuningTarget target)
        {
            var prefix = Prefix(target);
            if (prefix == null) yield break;

            foreach (var name in PresetValues(target, prefix, 10, 3).Keys)
                yield return name;
            if (prefix == "Q_A_")
                foreach (var name in QuadPlaneNames.Where(target.Has))
                    yield return name;
        }

        static Dictionary<string, double> PresetValues(TuningTarget target, string prefix, double prop, double weight)
        {
            var result = new Dictionary<string, double>();
            foreach (var pair in PidPresets.Calculate(prefix, prop, weight))
            {
                var name = target.Has(pair.Key) ? pair.Key : pair.Key.Replace("_ACCEL_", "_ACC_");
                if (target.Has(name)) result[name] = pair.Value;
            }
            return result;
        }

        void ApplyPreset()
        {
            if (_prefix == null || _writing) return;
            var next = new Dictionary<string, double>(_staged);
            foreach (var pair in PresetValues(_target, _prefix, (double)_prop.Value, (double)_weight.Value))
                if (next.ContainsKey(pair.Key)) next[pair.Key] = pair.Value;
            Stage(next);
        }

        void Stage(Dictionary<string, double> values)
        {
            if (_writing || values.All(pair => Equal(_staged[pair.Key], pair.Value))) return;
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            _history.Add(values);
            _historyIndex++;
            _staged = values;
            RefreshRows();
        }

        void MoveHistory(int delta)
        {
            _historyIndex += delta;
            _staged = _history[_historyIndex];
            RefreshRows();
        }

        void Edit(string name, double value)
        {
            var next = new Dictionary<string, double>(_staged) { [name] = value };
            LinkQuadPlaneAxes(next, name, value);
            if (_link.Checked)
            {
                foreach (var key in next.Keys.ToArray())
                {
                    if (!key.Contains("_RAT_") || !key.EndsWith("_P", StringComparison.Ordinal) ||
                        (key != name && Equal(next[key], _staged[key]))) continue;
                    var integral = key.Substring(0, key.Length - 1) + "I";
                    if (next.ContainsKey(integral)) next[integral] = next[key];
                }
                if (name.Contains("_RAT_") && name.EndsWith("_I", StringComparison.Ordinal))
                {
                    var proportional = name.Substring(0, name.Length - 1) + "P";
                    if (next.ContainsKey(proportional))
                    {
                        next[proportional] = value;
                        LinkQuadPlaneAxes(next, proportional, value);
                    }
                }
            }
            Stage(next);
        }

        void RefreshRows()
        {
            _refreshing = true;
            var rateNames = _staged.Keys.Where(name => !QuadPlaneNames.Contains(name));
            FillRows(_rate, rateNames, false);
            RefreshQuadPlaneRows();
            _refreshing = false;
            UpdateActions();
            UpdateSlider();
        }

        void FillRows(DataGridView grid, IEnumerable<string> names, bool changesOnly)
        {
            var selected = grid.CurrentRow?.Cells[0].Value as string;
            grid.Rows.Clear();
            foreach (var name in names.OrderBy(name => name, StringComparer.Ordinal))
            {
                bool changed = !Equal(_opening[name], _staged[name]);
                if (changesOnly && !changed) continue;
                int index = grid.Rows.Add(name, _target.Has(name) ? Format(_target.Value(name)) : "—", Format(_staged[name]));
                if (changed)
                {
                    grid.Rows[index].Cells[2].Style.BackColor = SystemColors.Highlight;
                    grid.Rows[index].Cells[2].Style.ForeColor = SystemColors.HighlightText;
                }
                if (name == selected) grid.CurrentCell = grid.Rows[index].Cells[2];
            }
        }

        void ConfigureGrid(DataGridView grid)
        {
            grid.SelectionChanged += (s, e) => { if (!_refreshing) UpdateSlider(); };
        }

        DataGridView ActiveGrid => _tabs.SelectedTab?.Controls.OfType<DataGridView>().FirstOrDefault();

        string SelectedName() => ActiveGrid?.CurrentRow?.Cells[0].Value as string;

        double SliderMaximum(string name) => Math.Max(_opening[name], _staged[name]) * 2.0 +
            (name.EndsWith("_D", StringComparison.Ordinal) ? 0.002 : 0.1);

        double SliderValue(string name) => Math.Round(SliderMaximum(name) * _slider.Value / _slider.Maximum, 7);

        void UpdateSlider()
        {
            var name = SelectedName();
            _slider.Enabled = _exact.Enabled = _set.Enabled = name != null && !_writing;
            _sliderLabel.Text = name ?? "";
            _exact.Text = name == null ? "" : Format(_staged[name]);
            _slider.Value = name == null ? 0 : (int)Math.Round(_staged[name] * _slider.Maximum / SliderMaximum(name));
            _sliderDirty = false;
        }

        void CommitSlider()
        {
            var name = SelectedName();
            if (name != null && _sliderDirty) Edit(name, SliderValue(name));
        }

        void UpdateActions()
        {
            _status.Text = _writing ? "FC 쓰기 진행 중…" :
                _target == null ? "FC에 연결하세요." :
                _opening.Count == 0 ? "FC에서 지원되는 튜닝 파라미터를 찾을 수 없습니다." :
                !_target.CanWrite ? "쓰려면 FC를 연결하고 시동을 해제하세요." :
                $"FC {_target.Vehicle.sysid} · 표시된 변경은 Write Params를 누르면 적용됩니다.";
            bool editable = !_writing && _opening.Count != 0;
            _apply.Enabled = _revert.Enabled = _save.Enabled = _load.Enabled = editable;
            _undo.Enabled = editable && _historyIndex > 0;
            _redo.Enabled = editable && _historyIndex + 1 < _history.Count;
            _write.Enabled = editable && _target.CanWrite && Pending().Any();
            _tabs.Enabled = !_writing;
            _link.Enabled = editable;
            _axisLock.Enabled = editable;
            _compare.Enabled = editable;
        }

        IEnumerable<KeyValuePair<string, double>> Pending() =>
            _staged.Where(pair => !Equal(_committed[pair.Key], pair.Value));

        async System.Threading.Tasks.Task WriteAsync()
        {
            if (_writing || _target?.CanWrite != true) return;
            var changes = Pending().ToArray();
            if (changes.Length == 0) return;
            _writing = true;
            UpdateActions();
            UpdateSlider();
            try
            {
                if (CustomMessageBox.Show("다음 값을 FC에 쓰시겠습니까?\n\n" + TuningTarget.Describe(changes),
                    Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                await _target.WriteAsync(changes);
                CustomMessageBox.Show("FC 쓰기를 확인했습니다.", Title);
            }
            catch (Exception ex) { CustomMessageBox.Show(ex.Message, Title); }
            finally
            {
                foreach (var change in changes)
                    if (_target.Has(change.Key) && Equal(_target.Value(change.Key), change.Value))
                        _committed[change.Key] = change.Value;
                _writing = false;
                if (!IsDisposed) RefreshRows();
            }
        }

        void TransferFile(bool save)
        {
            using (FileDialog dialog = save ? (FileDialog)new SaveFileDialog() : new OpenFileDialog())
            {
                dialog.Filter = ParamFile.FileMask;
                dialog.DefaultExt = "param";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (save)
                    {
                        ParamFile.SaveParamFile(dialog.FileName, new Hashtable(_staged));
                        return;
                    }

                    var next = new Dictionary<string, double>(_staged);
                    int loaded = 0;
                    foreach (var pair in ParamFile.loadParamFile(dialog.FileName))
                    {
                        if (!next.ContainsKey(pair.Key)) continue;
                        if (!Valid(pair.Value)) throw new FormatException(pair.Key + " 값이 범위를 벗어났습니다.");
                        next[pair.Key] = pair.Value;
                        loaded++;
                    }
                    if (loaded == 0) CustomMessageBox.Show("현재 화면에 해당하는 파라미터가 없습니다.", Title);
                    else Stage(next);
                }
                catch (Exception ex) { CustomMessageBox.Show(ex.Message, Title); }
            }
        }

        static string Format(double value) => value.ToString("0.#######", Invariant);
        static bool Equal(double first, double second) => (float)first == (float)second;
        static bool Valid(double value) => value >= 0 && value <= float.MaxValue;

        static bool TryValue(string text, out double value) =>
            (double.TryParse(text, NumberStyles.Float, Invariant, out value) ||
             double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) && Valid(value);

        static Button ButtonFor(string text) => new Button { Text = text, AutoSize = true };
        static FlowLayoutPanel Flow() => new FlowLayoutPanel
        {
            AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(4)
        };

        static DataGridView CreateGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            grid.Columns.Add("Name", "파라미터");
            grid.Columns.Add("Fc", "FC 값");
            grid.Columns.Add("New", "새 값");
            return grid;
        }
    }
}
#endif
