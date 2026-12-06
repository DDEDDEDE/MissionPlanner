#if !LIB
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using GMap.NET.WindowsForms;
using Microsoft.Web.WebView2.Core;
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.CustomGcs
{
    internal sealed partial class Map3DHost
    {
        static readonly log4net.ILog Log = log4net.LogManager.GetLogger(typeof(Map3DHost));
        static readonly string[] Colors = { "#ffd400", "#00e5ff", "#ff4081", "#76ff03", "#ff9100", "#b388ff", "#ffffff", "#ff1744" };
        readonly Control _host;
        readonly GMapControl _map;
        readonly Control _zoom;
        readonly Button _toggle;
        readonly Func<IEnumerable<PointLatLngAlt>> _mission;
        readonly Func<object> _info;
        readonly Action<bool> _setInfo;
        readonly bool _data;
        readonly Timer _timer = new Timer { Interval = 50 };
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly Dictionary<string, string> _sent = new Dictionary<string, string>();
        readonly ContextMenuStrip _pickMenu = new ContextMenuStrip();
        readonly Dictionary<string, (MAVLinkInterface Port, MAVState Mav)> _vehicles =
            new Dictionary<string, (MAVLinkInterface, MAVState)>();
        Map3DView _view;
        GMapOverlay _noFly;
        bool _shown;
        bool _follow;
        bool _zoomWasVisible;
        int _tick;
        string _vworldKey;
        string _ngiiKey;

        internal Map3DHost(Control host, GMapControl map, Func<IEnumerable<PointLatLngAlt>> mission,
            Control zoom = null, Func<object> info = null, Action<bool> setInfo = null)
        {
            _host = host;
            _map = map;
            _mission = mission;
            _zoom = zoom;
            _info = info;
            _setInfo = setInfo;
            _data = info != null;
            _toggle = new Button
            {
                Text = "3D", Size = new Size(46, 22), Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(Math.Max(0, host.ClientSize.Width - 46), 0), TabStop = false,
                FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(40, 40, 40), ForeColor = Color.White
            };
            _toggle.FlatAppearance.BorderSize = 0;
            _toggle.ContextMenuStrip = BuildMenu();
            _toggle.Click += async (s, e) => await Toggle();
            _timer.Tick += (s, e) => Tick();
            _pickMenu.Closed += (s, e) => _view?.Send(new { type = "pickClear" });
            _map.OnMapZoomChanged += () =>
            {
                if (Active) _view.Send(new { type = "zoomTo", h = CameraHeight() });
            };
            host.Controls.Add(_toggle);
            _toggle.BringToFront();
            host.VisibleChanged += (s, e) => UpdateTimer();
            if (_data) NoFly.NoFly.NoFlyEvent += OnNoFly;
            host.Disposed += (s, e) =>
            {
                if (_data) NoFly.NoFly.NoFlyEvent -= OnNoFly;
                _timer.Dispose();
                _pickMenu.Dispose();
                _toggle.ContextMenuStrip?.Dispose();
            };
        }

        bool Active => _shown && _view?.Ready == true && _host.Visible;
        void OnNoFly(object sender, NoFly.NoFly.NoFlyEventArgs e) => _noFly = e.NoFlyZones;

        ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("지도 API 키", null, (s, e) =>
            {
                CustomMapRegistration.EditKeys(_host.FindForm());
                RefreshKeys();
            });
            menu.Items.Add("Cesium ion 토큰", null, (s, e) =>
            {
                var token = Map3DView.IonToken;
                if (InputBox.Show("Cesium ion", "지형용 액세스 토큰", ref token, password: true) != DialogResult.OK) return;
                Settings.Instance["CesiumIonToken"] = token.Trim();
                _view?.Reload();
            });
            menu.Items.Add("지오이드 보정", null, (s, e) =>
            {
                var value = Geoid.ToString(CultureInfo.CurrentCulture);
                if (InputBox.Show("3D 지도", "지형 고도 보정값(m)", ref value) == DialogResult.OK &&
                    double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var metres) &&
                    !double.IsInfinity(metres) && !double.IsNaN(metres))
                    Settings.Instance["Map3DGeoid"] = metres.ToString(CultureInfo.InvariantCulture);
            });
            foreach (var source in new[] { "vworld", "esri", "ngii" })
            {
                var name = source == "vworld" ? "VWorld" : source == "esri" ? "Esri World Imagery" : "국토지리정보원 (NGII)";
                var item = new ToolStripMenuItem(name);
                item.Click += (s, e) =>
                {
                    KeyedTileProvider keyed = source == "vworld" ? (KeyedTileProvider)VWorldProvider.Instance :
                        source == "ngii" ? NgiiProvider.Instance : null;
                    if (keyed != null && keyed.Key.Length == 0)
                    {
                        CustomMapRegistration.EditKeys(_host.FindForm(), keyed);
                        if (keyed.Key.Length == 0) return;
                    }
                    var previous = Map3DView.Imagery;
                    Settings.Instance["Map3DImagery"] = source;
                    if (previous == "vworld" || source == "vworld" || _view?.Ready != true)
                        _view?.Reload();
                    else
                        _view.SetImagery();
                };
                menu.Opening += (s, e) => item.Checked = Map3DView.Imagery == source;
                menu.Items.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            var engine = new ToolStripMenuItem("VWorld 3D 엔진") { CheckOnClick = true };
            menu.Opening += (s, e) =>
            {
                engine.Enabled = Map3DView.Imagery == "vworld";
                engine.Checked = Settings.Instance["Map3DEngine"] != "cesium";
            };
            engine.Click += (s, e) =>
            {
                Settings.Instance["Map3DEngine"] = engine.Checked ? "vworld" : "cesium";
                _view?.Reload();
            };
            menu.Items.Add(engine);
            var follow = new ToolStripMenuItem("현재 기체 따라가기") { CheckOnClick = true };
            follow.CheckedChanged += (s, e) => _follow = follow.Checked;
            menu.Items.Add(follow);
            menu.Items.Add("FPV", null, (s, e) =>
            {
                if (Active) _view.Send(new { type = "camMode", m = "fpv" });
            });
            return menu;
        }

        async System.Threading.Tasks.Task Toggle()
        {
            _toggle.Enabled = false;
            try
            {
                if (_view == null)
                {
                    CoreWebView2Environment.GetAvailableBrowserVersionString();
                    _view = new Map3DView { Dock = DockStyle.Fill, Visible = false };
                    _view.Message += OnMessage;
                    _host.Controls.Add(_view);
                    _view.BringToFront();
                    _toggle.BringToFront();
                    await _view.InitializeAsync();
                }
                if (_host.IsDisposed) return;
                _shown = !_shown;
                _view.Visible = _shown;
                if (_zoom != null)
                {
                    if (_shown) _zoomWasVisible = _zoom.Visible;
                    _zoom.Visible = !_shown && _zoomWasVisible;
                }
                _toggle.Text = _shown ? "2D" : "3D";
                if (_shown) ResetView();
                UpdateTimer();
            }
            catch (Exception ex)
            {
                Log.Debug("Could not open Map3D", ex);
                _view?.Dispose();
                _view = null;
                if (!_host.IsDisposed)
                    MessageBox.Show(_host.FindForm(),
                        ex is WebView2RuntimeNotFoundException
                            ? "3D 지도를 사용하려면 Microsoft Edge WebView2 런타임을 설치하세요."
                            : "3D 지도를 열 수 없습니다. WebView2 런타임 및 지도 파일을 확인하세요.",
                        "3D 지도", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (!_toggle.IsDisposed) _toggle.Enabled = true;
            }
        }

        void UpdateTimer()
        {
            if (_host.IsDisposed) return;
            _timer.Enabled = _shown && _host.Visible;
            if (!_timer.Enabled) _pickMenu.Close();
        }

        void RefreshKeys()
        {
            if (_vworldKey == Map3DView.VWorldKey && _ngiiKey == NgiiProvider.Instance.Key) return;
            _vworldKey = Map3DView.VWorldKey;
            _ngiiKey = NgiiProvider.Instance.Key;
            _view?.Reload();
        }

        double CameraHeight() =>
            Math.Max(50, 156543.03 * Math.Cos(_map.Position.Lat * Math.PI / 180) /
                Math.Pow(2, _map.Zoom) * Math.Max(300, _map.Height));

        void ResetView()
        {
            if (!Active) return;
            _vworldKey = Map3DView.VWorldKey;
            _ngiiKey = NgiiProvider.Instance.Key;
            _sent.Clear();
            _tick = 0;
            var position = _map.Position;
            if (position.Lat != 0 || position.Lng != 0)
                _view.Send(new { type = "flyTo", lat = position.Lat, lng = position.Lng, h = CameraHeight() });
            Tick();
        }

        void OnMessage(JObject message)
        {
            var type = (string)message["type"];
            if (type == "ready") ResetView();
            if (!Active) return;
            switch (type)
            {
                case "rclick" when _data: ShowPick(message); break;
                case "dismiss": _pickMenu.Close(); break;
                case "infoBoxToggle":
                    if (message["on"]?.Type == JTokenType.Boolean)
                    {
                        _setInfo?.Invoke((bool)message["on"]);
                        _sent.Remove("infoBox");
                    }
                    break;
                case "selectvehicle" when _data:
                    var id = (string)message["id"];
                    if (id != null && _vehicles.TryGetValue(id, out var target) && target.Port.BaseStream.IsOpen)
                    {
                        target.Port.sysidcurrent = target.Mav.sysid;
                        target.Port.compidcurrent = target.Mav.compid;
                        MainV2.comPort = target.Port;
                    }
                    break;
            }
        }

        void SendChanged(string type, object message)
        {
            var json = JsonConvert.SerializeObject(message);
            if (_sent.TryGetValue(type, out var previous) && previous == json) return;
            _view.SendJson(json);
            _sent[type] = json;
        }

        void Tick()
        {
            if (!Active) return;
            try
            {
                var tick = _tick++;
                var cadence = _vehicles.Count <= 6 ? 1 : _vehicles.Count <= 12 ? 2 : 4;
                if (tick % cadence == 0) SendVehicles();
                if (tick % 4 == 0)
                {
                    RefreshKeys();
                    if (!Active) return;
                    SendChanged("navTop", new { type = "navTop", px = _toggle.Bottom, hw = _host.ClientSize.Width });
                }
                if (tick % 20 == 0 && _info != null)
                    SendChanged("infoBox", new { type = "infoBox", o = _info(), hw = _host.ClientSize.Width });
                if (tick % 40 == 0)
                {
                    SendMission();
                    SendZones();
                }
            }
            catch (Exception ex) { Log.Debug("Map3D refresh failed", ex); }
        }
    }
}
#endif
