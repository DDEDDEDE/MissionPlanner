#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.ArduPilot;
using MissionPlanner.Controls;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;

namespace MissionPlanner.CustomGcs
{
    public sealed class AutoTuneWizard : MyUserControl, IActivate, IDeactivate
    {
        const string Title = "AutoTune 가이드";
        enum Profile { Copter, Plane, QuadPlane }

        readonly FlowLayoutPanel _content = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, Padding = new Padding(12)
        };
        readonly Timer _timer = new Timer { Interval = 300 };
        readonly Dictionary<string, TextBox> _inputs = new Dictionary<string, TextBox>();
        readonly string[] _reservedChannels =
            { "RCMAP_ROLL", "RCMAP_PITCH", "RCMAP_THROTTLE", "RCMAP_YAW", "FLTMODE_CH" };

        TuningTarget _target;
        Profile _profile;
        int _step;
        bool _writing;
        Button _write, _back, _next;
        ComboBox _channels;
        Label _status;

        public AutoTuneWizard()
        {
            Controls.Add(_content);
            _timer.Tick += (s, e) => RefreshConnection();
        }

        public void Activate()
        {
            RefreshConnection();
            _timer.Start();
        }

        public void Deactivate() => _timer.Stop();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _timer.Dispose();
            base.Dispose(disposing);
        }

        void RefreshConnection()
        {
            if (_writing)
                return;

            var current = TuningTarget.Capture();
            if (_status == null || !ReferenceEquals(current?.Vehicle, _target?.Vehicle))
            {
                _target = current;
                _step = 0;
                Render();
            }
            UpdateButtons();
        }

        void Render()
        {
            _content.SuspendLayout();
            while (_content.Controls.Count > 0)
                _content.Controls[0].Dispose();
            _inputs.Clear();
            _write = null;
            _channels = null;
            _back = null;
            _next = null;
            _status = AddLabel("");

            if (_target == null)
            {
                AddLabel("FC를 연결하고 파라미터를 불러오세요.");
            }
            else
            {
                var profiles = GetProfiles();
                if (profiles.Count == 0)
                    AddLabel("이 FC에서 지원되는 AutoTune 설정을 찾을 수 없습니다. 파라미터 목록을 확인하세요.");
                else
                    RenderStep(profiles);
            }

            _content.ResumeLayout();
            UpdateButtons();
        }

        List<Profile> GetProfiles()
        {
            var profiles = new List<Profile>();
            var firmware = _target.Vehicle.cs.firmware;
            if (firmware == Firmwares.ArduCopter2 && (_target.Has("AUTOTUNE_AXES") || _target.Has("AUTOTUNE_AGGR")))
                profiles.Add(Profile.Copter);
            if (firmware == Firmwares.ArduPlane && _target.Has("AUTOTUNE_LEVEL"))
                profiles.Add(Profile.Plane);
            if (firmware == Firmwares.ArduPlane && (_target.Has("Q_AUTOTUNE_AXES") || _target.Has("Q_AUTOTUNE_AGGR")))
                profiles.Add(Profile.QuadPlane);
            return profiles;
        }

        void RenderStep(List<Profile> profiles)
        {
            switch (_step)
            {
                case 0:
                    AddLabel("1 / 4   기체와 튜닝 방식 선택");
                    AddLabel("파라미터를 백업하고 기본 자세 제어가 안정적인지 확인하세요.");
                    var choice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 225 };
                    foreach (var profile in profiles)
                        choice.Items.Add(profile == Profile.QuadPlane ? "QuadPlane VTOL" : profile.ToString());
                    choice.SelectedIndex = Math.Max(0, profiles.IndexOf(_profile));
                    _profile = profiles[choice.SelectedIndex];
                    choice.SelectedIndexChanged += (s, e) => _profile = profiles[choice.SelectedIndex];
                    _content.Controls.Add(choice);
                    break;
                case 1:
                    AddLabel("2 / 4   AutoTune 파라미터");
                    if (_profile == Profile.Plane)
                    {
                        AddField("AUTOTUNE_LEVEL", "0–10");
                        AddField("AUTOTUNE_AXES", "Roll=1, Pitch=2, Yaw=4");
                    }
                    else
                    {
                        var prefix = _profile == Profile.QuadPlane ? "Q_" : "";
                        AddField(prefix + "AUTOTUNE_AXES", _profile == Profile.Copter
                            ? "Roll=1, Pitch=2, Yaw=4, Yaw D=8 (지원 펌웨어)" : "Roll=1, Pitch=2, Yaw=4");
                        AddField(prefix + "AUTOTUNE_AGGR", "0.05–0.10");
                    }
                    AddWriteButton();
                    break;
                case 2:
                    AddLabel("3 / 4   RC 스위치 설정");
                    if (_profile == Profile.Copter)
                        RenderCopterSwitch();
                    else if (_profile == Profile.QuadPlane)
                        AddLabel("송신기 비행 모드 스위치에 QAUTOTUNE(22)을 설정하고 모드 전환을 확인하세요.");
                    else
                        AddLabel("송신기 비행 모드 스위치에 AUTOTUNE을 설정하세요. Plane 보조 스위치 기능 번호는 107입니다.");
                    break;
                case 3:
                    AddLabel("4 / 4   실행 및 저장");
                    if (_profile == Profile.Copter)
                    {
                        AddLabel("안정적인 AltHold 호버에서 AutoTune 스위치를 켜고 GCS 진행 메시지를 확인하세요.");
                        AddLabel("완료 후 스위치를 껐다 켜 새 게인을 시험하세요. 적용하려면 스위치를 켠 상태로 착륙하고 시동을 해제하세요.");
                    }
                    else if (_profile == Profile.QuadPlane)
                    {
                        AddLabel("안정적인 VTOL 호버에서 QAUTOTUNE으로 전환하고 GCS 진행 메시지를 확인하세요.");
                        AddLabel("결과를 적용하려면 성공 메시지 후 QAUTOTUNE이 활성화된 상태로 착륙하고 시동을 해제하세요.");
                    }
                    else
                    {
                        AddLabel("안정적인 고정익 비행 상태에서 AUTOTUNE 모드로 전환하세요.");
                        AddLabel("비행 중 롤과 피치 응답 및 GCS 진행 메시지를 확인하세요. 착륙 후 FC에서 저장된 게인을 읽고 백업하세요.");
                    }
                    AddLabel("불안정한 응답이 나타나면 튜닝을 중지하고 안정적인 비행 모드로 돌아가세요.");
                    break;
            }

            var navigation = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            _back = new Button { Text = "이전", AutoSize = true };
            _next = new Button { Text = _step == 3 ? "처음으로" : "다음", AutoSize = true };
            void QueueStep(int step)
            {
                _back.Enabled = _next.Enabled = false;
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    _step = step;
                    Render();
                }));
            }
            _back.Click += (s, e) => QueueStep(_step - 1);
            _next.Click += (s, e) => QueueStep((_step + 1) % 4);
            navigation.Controls.Add(_back);
            navigation.Controls.Add(_next);
            _content.Controls.Add(navigation);
        }

        void RenderCopterSwitch()
        {
            var channels = Enumerable.Range(1, 16).Where(IsFreeChannel).ToArray();
            var assigned = Enumerable.Range(1, 16).Select(OptionName)
                .Where(name => _target.Has(name) && _target.Value(name) == 17).ToArray();
            if (assigned.Length > 0)
            {
                AddLabel("현재 AutoTune(17) 채널: " + string.Join(", ", assigned));
                return;
            }
            if (channels.Length == 0)
            {
                AddLabel("사용 가능한 RCx_OPTION 채널이 없습니다.");
                return;
            }

            AddLabel("송신기의 미사용 보조 스위치에 연결된 채널을 선택하세요.");
            _channels = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 225 };
            foreach (var channel in channels)
                _channels.Items.Add(channel);
            _channels.Format += (s, e) => e.Value = OptionName((int)e.ListItem);
            _channels.FormattingEnabled = true;
            _channels.SelectedIndexChanged += (s, e) => UpdateButtons();
            _content.Controls.Add(_channels);
            AddWriteButton();
        }

        bool IsFreeChannel(int channel)
        {
            var name = OptionName(channel);
            return _target.Has(name) && _target.Value(name) == 0 &&
                   !_reservedChannels.Any(param => _target.Has(param) && _target.Value(param) == channel);
        }

        static string OptionName(int channel) => "RC" + channel.ToString(CultureInfo.InvariantCulture) + "_OPTION";

        Label AddLabel(string text)
        {
            var label = new Label { Text = text, AutoSize = true, MaximumSize = new Size(490, 0) };
            _content.Controls.Add(label);
            return label;
        }

        void AddField(string name, string description)
        {
            if (!_target.Has(name))
                return;

            AddLabel(name + " (" + description + ")");
            var field = new TextBox
            {
                Width = 120,
                Text = _target.Value(name).ToString("0.######", CultureInfo.InvariantCulture)
            };
            _inputs.Add(name, field);
            _content.Controls.Add(field);
        }

        void AddWriteButton()
        {
            _write = new Button { AutoSize = true, Text = _step == 2 ? "AutoTune(17) 배정" : "FC에 쓰기" };
            _write.Click += async (s, e) => await WriteAsync();
            _content.Controls.Add(_write);
        }

        void UpdateButtons()
        {
            if (_status == null)
                return;

            bool canWrite = _target?.CanWrite == true;
            _status.Text = _writing ? "FC 쓰기 진행 중..." : _target == null ? "" :
                canWrite ? $"FC {_target.Vehicle.sysid} 연결됨" : "쓰기 전에 FC 연결 및 시동 해제 상태를 확인하세요.";
            if (_write != null)
                _write.Enabled = !_writing && canWrite && (_channels == null || _channels.SelectedIndex >= 0);
            if (_back != null)
                _back.Enabled = !_writing && _step > 0;
            if (_next != null)
                _next.Enabled = !_writing;
        }

        async System.Threading.Tasks.Task WriteAsync()
        {
            if (_writing || _target?.CanWrite != true)
                return;

            var changes = new List<KeyValuePair<string, double>>();
            if (_step == 2)
            {
                if (!(_channels.SelectedItem is int channel))
                    return;
                changes.Add(new KeyValuePair<string, double>(OptionName(channel), 17));
            }
            else
            {
                foreach (var input in _inputs)
                {
                    if (!double.TryParse(input.Value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                        !Valid(input.Key, value))
                    {
                        CustomMessageBox.Show(input.Key + " 값을 확인하세요. 소수점은 마침표(.)를 사용하세요.", Title);
                        return;
                    }
                    changes.Add(new KeyValuePair<string, double>(input.Key, value));
                }
            }

            _writing = true;
            UpdateButtons();
            try
            {
                if (CustomMessageBox.Show("다음 값을 FC에 쓰시겠습니까?\n\n" + TuningTarget.Describe(changes),
                    Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;

                if (_step == 2 && !IsFreeChannel((int)_channels.SelectedItem))
                    throw new InvalidOperationException("선택한 RC 채널이 이미 사용 중입니다.");
                await _target.WriteAsync(changes);
                CustomMessageBox.Show("FC 쓰기를 확인했습니다.", Title);
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show(ex.Message, Title);
            }
            finally
            {
                _writing = false;
                if (!IsDisposed)
                {
                    if (_step == 2)
                        Render();
                    RefreshConnection();
                }
            }
        }

        bool Valid(string name, double value)
        {
            if (name.EndsWith("_AGGR", StringComparison.Ordinal))
                return value >= 0.05 && value <= 0.10;
            if (name == "AUTOTUNE_LEVEL")
                return value >= 0 && value <= 10 && value == Math.Truncate(value);
            return value >= 1 && value <= (_profile == Profile.Copter ? 15 : 7) &&
                   value == Math.Truncate(value);
        }
    }
}
#endif
