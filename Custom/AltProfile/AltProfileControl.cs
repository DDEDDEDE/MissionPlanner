using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using log4net;
using MissionPlanner.Controls;
using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;
using MissionPlanner.Utilities;

namespace MissionPlanner.CustomGcs.AltProfile
{
    /// <summary>
    /// E2/E3/E4/E5: altitude profile overlay shown over the bottom of the FlightData map.
    /// </summary>
    public class AltProfileControl : UserControl
    {
        static readonly ILog log = LogManager.GetLogger(typeof(AltProfileControl));

        // shared min/max limits (E9 Warnings & Limits binds to these)
        static float _minAlt = (float)Settings.Instance.GetDouble("Custom_AltProfile_Min", 20);
        static float _maxAlt = (float)Settings.Instance.GetDouble("Custom_AltProfile_Max", 120);
        public static event Action LimitsChanged;

        public static float MinAlt
        {
            get => _minAlt;
            set { SetLimits(value, _maxAlt); }
        }

        public static float MaxAlt
        {
            get => _maxAlt;
            set { SetLimits(_minAlt, value); }
        }

        public static void SetLimits(float min, float max)
        {
            min = Math.Max(0, min);
            max = Math.Max(min + 1, max);
            if (Math.Abs(min - _minAlt) < 0.01 && Math.Abs(max - _maxAlt) < 0.01) return;
            _minAlt = min;
            _maxAlt = max;
            Settings.Instance["Custom_AltProfile_Min"] = min.ToString("0.#");
            Settings.Instance["Custom_AltProfile_Max"] = max.ToString("0.#");
            LimitsChanged?.Invoke();
        }

        public AltProfileData Data { get; } = new AltProfileData();

        public bool ShowStats { get; set; } = true;

        const int HeaderH = 22, MarginL = 42, MarginR = 44, MarginB = 18, MarginT = 8;

        static readonly Color ColBack = Color.FromArgb(215, 20, 24, 28);
        static readonly Color ColGrid = Color.FromArgb(60, 255, 255, 255);
        static readonly Color ColTerrain = Color.FromArgb(150, 120, 85, 50);
        static readonly Color ColMission = Color.FromArgb(0, 200, 255);
        static readonly Color ColMin = Color.FromArgb(190, 120, 60);
        static readonly Color ColMax = Color.FromArgb(80, 200, 90);
        static readonly Color ColTraceOk = Color.FromArgb(255, 230, 80);
        static readonly Color ColTraceBad = Color.FromArgb(255, 60, 50);
        static readonly Color ColVolt = Color.FromArgb(120, 140, 255);
        static readonly Color ColCurr = Color.FromArgb(230, 100, 230);

        readonly Panel _header;
        readonly Button _btnStats, _btnClear, _btnSitl, _btnScript, _btnSave, _btnRead;
        bool _wasConnected;
        DateTime _connectedAt;
        bool _autoReadDone;
        bool _userPlaced;
        readonly Timer _timer;
        readonly ToolTip _tip = new ToolTip();

        // view (zoom/pan); null = auto
        double? _viewX0, _viewX1;
        float? _viewY0, _viewY1;

        enum Drag { None, Min, Max, Pan, Move, Resize }
        Drag _drag;
        Point _dragFrom;
        Rectangle _boundsFrom;
        double _panX0, _panX1;
        float _panY0, _panY1;

        readonly MissionPlanner.CustomGcs.CommandAckWatch _scriptAck = new MissionPlanner.CustomGcs.CommandAckWatch("Script 재시작"); // custom: E5 blink until COMMAND_ACK
        bool _blinkPhase;
        int _blinkTick;

        public AltProfileControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.FromArgb(20, 24, 28);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 8f);
            MinimumSize = new Size(300, 120);

            _header = new Panel { Dock = DockStyle.Top, Height = HeaderH, BackColor = FloatingPanel.TitleBack, Tag = "custom" };
            var title = new Label
            {
                Text = "Alt Profile", ForeColor = FloatingPanel.TitleFore, Dock = DockStyle.Fill, Tag = "custom",
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };
            _btnSave = HeaderButton("Save", "차트 이미지 저장");
            _btnScript = HeaderButton("Script", "Lua 스크립트 재시작 (SCRIPTING_CMD STOP_AND_RESTART)");
            _btnSitl = HeaderButton("SITL Rst", "SITL 을 같은 설정으로 재시작");
            _btnClear = HeaderButton("Clear", "트레이스·통계 초기화 (Disarm 상태에서만)");
            _btnStats = HeaderButton("Stats", "비행 통계 표시/숨김");
            _btnRead = HeaderButton("Read WP", "FC 미션 다시 읽기");

            _btnSave.Click += (s, e) => SaveImage();
            _btnScript.Click += (s, e) => RestartScripts();
            _btnSitl.Click += async (s, e) => await RestartSitl();
            _btnClear.Click += (s, e) => ClearData();
            _btnStats.Click += (s, e) => { ShowStats = !ShowStats; Invalidate(); };
            _btnRead.Click += async (s, e) => await ReadMission();

            _header.Controls.Add(title);
            _header.Controls.AddRange(new Control[] { _btnRead, _btnStats, _btnClear, _btnSitl, _btnScript, _btnSave });
            Controls.Add(_header);
            title.BringToFront(); // Fill must be docked last
            StyleLock.Lock(_header, FloatingPanel.TitleBack, FloatingPanel.TitleFore);
            StyleLock.Lock(this, BackColor, Color.White);

            foreach (Control c in new Control[] { _header, title })
            {
                c.MouseDown += HeaderMouseDown;
                c.MouseMove += HeaderMouseMove;
                c.MouseUp += (s, e) => EndDrag();
            }

            Data.MissionChanged += OnMissionChanged;
            LimitsChanged += () => { if (IsHandleCreated) BeginInvoke((Action)Invalidate); };
            SitlRestart.Restarted += () => { ClearData(true); };

            _timer = new Timer { Interval = 200 };
            _timer.Tick += Tick;
            _timer.Start();
        }

        Button HeaderButton(string text, string tip)
        {
            var b = new Button
            {
                Text = text, Dock = DockStyle.Right, Width = 56, FlatStyle = FlatStyle.Flat, TabStop = false,
                ForeColor = Color.White, BackColor = Color.FromArgb(40, 90, 95), Tag = "custom",
                Font = new Font("Segoe UI", 7.5f)
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(0, 110, 115);
            _tip.SetToolTip(b, tip);
            StyleLock.Lock(b, b.BackColor, Color.White);
            return b;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        static bool Connected => MainV2.comPort?.BaseStream != null && MainV2.comPort.BaseStream.IsOpen;

        void Tick(object sender, EventArgs e)
        {
            try
            {
                var cs = MainV2.comPort.MAV.cs;
                if (Connected && !_wasConnected)
                {
                    _connectedAt = DateTime.Now;
                    _autoReadDone = false;
                }
                _wasConnected = Connected;

                if (Connected && !_autoReadDone && MainV2.comPort.MAV.wps.Count == 0 &&
                    (DateTime.Now - _connectedAt).TotalSeconds > 8 && MainV2.comPort.MAV.param.Count > 50)
                {
                    _autoReadDone = true;
                    _ = ReadMission();
                }

                if (Connected)
                {
                    Data.Sample(cs);
                    if (++_blinkTick % 5 == 0)
                        Data.UpdateMission(MainV2.comPort.MAV.wps, cs.HomeLocation);
                }
                else
                {
                    _scriptAck.Cancel();
                }

                UpdateButtons(cs);
                if (Visible) Invalidate();
            }
            catch (Exception ex)
            {
                log.Debug(ex);
            }
        }

        void UpdateButtons(CurrentState cs)
        {
            _btnClear.Enabled = !cs.armed;

            var sitlActive = Connected && SitlRestart.IsRunning && SitlRestart.HasStartInfo;
            StyleLock.Set(_btnSitl, sitlActive ? Color.FromArgb(180, 60, 0) : Color.FromArgb(80, 80, 80));
            _btnSitl.FlatAppearance.BorderColor = sitlActive ? Color.FromArgb(255, 140, 60) : Color.FromArgb(90, 90, 90);

            var scrEnabled = Connected && MainV2.comPort.MAV.param.ContainsKey("SCR_ENABLE") &&
                             MainV2.comPort.MAV.param["SCR_ENABLE"].Value >= 1;
            var scriptPhase = _scriptAck.Poll(Connected);
            if (scriptPhase == MissionPlanner.CustomGcs.CommandAckWatch.Phase.Failed)
                StyleLock.Set(_btnScript, Color.FromArgb(200, 30, 30));
            else if (scriptPhase == MissionPlanner.CustomGcs.CommandAckWatch.Phase.Waiting)
            {
                // 400 ms period at 200 ms tick
                if (_blinkTick % 2 == 0) _blinkPhase = !_blinkPhase;
                StyleLock.Set(_btnScript, _blinkPhase ? Color.FromArgb(0, 150, 255) : Color.FromArgb(255, 180, 0));
            }
            else
            {
                StyleLock.Set(_btnScript, scrEnabled ? Color.FromArgb(0, 150, 255) : Color.FromArgb(80, 80, 80));
            }
        }

        void OnMissionChanged()
        {
            // auto limits around the highest WP
            if (Data.Mission.Count > 1)
            {
                var top = Data.Mission.Max(m => m.Alt);
                SetLimits(Math.Max(0, top - 10), top + 10);
            }
            _viewX0 = _viewX1 = null;
            _viewY0 = _viewY1 = null;
        }

        async System.Threading.Tasks.Task ReadMission()
        {
            if (!Connected) return;
            _btnRead.Enabled = false;
            try
            {
                var port = MainV2.comPort;
                port.MAV.wps.Clear();
                await System.Threading.Tasks.Task.Run(() => ArduPilot.mav_mission.download(port, port.MAV.sysid,
                    port.MAV.compid, MAVLink.MAV_MISSION_TYPE.MISSION).Wait());
            }
            catch (Exception ex)
            {
                log.Warn("Alt Profile mission read failed", ex);
            }
            finally
            {
                _btnRead.Enabled = true;
            }
        }

        public void ClearData(bool force = false)
        {
            var cs = MainV2.comPort.MAV.cs;
            if (cs.armed && !force) return;
            Data.Clear(cs.battery_usedmah);
            _viewX0 = _viewX1 = null;
            _viewY0 = _viewY1 = null;
            LandingMarker.Clear();
            Invalidate();
        }

        async System.Threading.Tasks.Task RestartSitl()
        {
            if (!(Connected && SitlRestart.IsRunning && SitlRestart.HasStartInfo))
                return;
            if (CustomMessageBox.Show("SITL을 재시작하겠습니까? 현재 비행 데이터가 초기화됩니다.", "SITL Restart",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, "예", "아니오") != DialogResult.Yes)
                return;
            try
            {
                _btnSitl.Enabled = false;
                if (!await SitlRestart.RestartAsync())
                    CustomMessageBox.Show("SITL 재시작 후 TCP 5760 접속에 실패했습니다.", Strings.ERROR);
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show("SITL 재시작 실패: " + ex.Message, Strings.ERROR);
            }
            finally
            {
                _btnSitl.Enabled = true;
            }
        }

        void RestartScripts()
        {
            if (!Connected) return;
            if (!(MainV2.comPort.MAV.param.ContainsKey("SCR_ENABLE") && MainV2.comPort.MAV.param["SCR_ENABLE"].Value >= 1))
            {
                CustomMessageBox.Show("SCR_ENABLE=1 이어야 스크립트를 재시작할 수 있습니다.", "Script");
                return;
            }
            try
            {
                _scriptAck.Start(MainV2.comPort, (byte)MainV2.comPort.sysidcurrent, (byte)MainV2.comPort.compidcurrent, MAVLink.MAV_CMD.SCRIPTING);
                MainV2.comPort.doCommand((byte)MainV2.comPort.sysidcurrent, (byte)MainV2.comPort.compidcurrent,
                    MAVLink.MAV_CMD.SCRIPTING, (float)MAVLink.SCRIPTING_CMD.STOP_AND_RESTART, 0, 0, 0, 0, 0, 0, false);
            }
            catch (Exception ex)
            {
                _scriptAck.Cancel();
                CustomMessageBox.Show("스크립트 재시작 명령 실패: " + ex.Message, Strings.ERROR);
            }
        }

        void SaveImage()
        {
            using (var sfd = new SaveFileDialog
                   {
                       Filter = "PNG Image|*.png|Bitmap Image|*.bmp",
                       FileName = "AltProfile_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png",
                       Title = "Save Alt Profile Image"
                   })
            {
                if (sfd.ShowDialog() != DialogResult.OK) return;
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(sfd.FileName, sfd.FilterIndex == 2 ? ImageFormat.Bmp : ImageFormat.Png);
                }
            }
        }

        // ---------------- geometry ----------------

        Rectangle PlotRect => new Rectangle(MarginL, HeaderH + MarginT, Math.Max(10, Width - MarginL - MarginR),
            Math.Max(10, Height - HeaderH - MarginT - MarginB));

        void AutoRange(out double x0, out double x1, out float y0, out float y1)
        {
            var maxKm = Math.Max(Math.Max(Data.MissionKm, Data.TraceKm) * 1.05, 0.2);
            x0 = _viewX0 ?? 0;
            x1 = _viewX1 ?? maxKm;

            float top = _maxAlt;
            if (Data.Mission.Count > 0) top = Math.Max(top, Data.Mission.Max(m => m.Alt));
            if (Data.Trace.Count > 0) top = Math.Max(top, Data.Trace.Max(t => t.Alt));
            top = Math.Max(top, Data.PeakTerrainAlt);
            float bottom = 0;
            if (Data.Terrain.Count > 0) bottom = Math.Min(0, Data.Terrain.Min(t => t.Value));
            y0 = _viewY0 ?? bottom;
            y1 = _viewY1 ?? top * 1.15f + 5;
        }

        float X(double km, double x0, double x1, Rectangle r) => (float)(r.Left + (km - x0) / (x1 - x0) * r.Width);
        float Y(double alt, float y0, float y1, Rectangle r) => (float)(r.Bottom - (alt - y0) / (y1 - y0) * r.Height);
        double Alt(int py, float y0, float y1, Rectangle r) => y0 + (double)(r.Bottom - py) / r.Height * (y1 - y0);
        double Km(int px, double x0, double x1, Rectangle r) => x0 + (double)(px - r.Left) / r.Width * (x1 - x0);

        // ---------------- painting ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(ColBack))
                g.FillRectangle(bg, 0, HeaderH, Width, Height - HeaderH);

            var r = PlotRect;
            AutoRange(out var x0, out var x1, out var y0, out var y1);

            g.SetClip(new Rectangle(0, HeaderH, Width, Height - HeaderH));
            DrawGrid(g, r, x0, x1, y0, y1);
            g.SetClip(r);
            DrawTerrain(g, r, x0, x1, y0, y1);
            DrawMission(g, r, x0, x1, y0, y1);
            DrawElectrical(g, r, x0, x1);
            DrawTrace(g, r, x0, x1, y0, y1);
            if (ShowStats) DrawStats(g, r, x0, x1, y0, y1);
            g.ResetClip();
            DrawLimits(g, r, y0, y1);
            DrawLegend(g, r);

            // resize grip (top-left of the plot area)
            using (var p = new Pen(Color.FromArgb(120, 255, 255, 255)))
            {
                g.DrawLine(p, 2, HeaderH + 8, 8, HeaderH + 2);
                g.DrawLine(p, 2, HeaderH + 12, 12, HeaderH + 2);
            }
        }

        void DrawGrid(Graphics g, Rectangle r, double x0, double x1, float y0, float y1)
        {
            using (var pen = new Pen(ColGrid))
            using (var br = new SolidBrush(Color.FromArgb(200, 220, 220, 220)))
            {
                var ystep = NiceStep((y1 - y0) / 5);
                for (var a = Math.Ceiling(y0 / ystep) * ystep; a <= y1; a += ystep)
                {
                    var y = Y(a, y0, y1, r);
                    g.DrawLine(pen, r.Left, y, r.Right, y);
                    g.DrawString(a.ToString("0") + "m", Font, br, 2, y - 7);
                }
                var xstep = NiceStep((x1 - x0) / 6);
                for (var k = Math.Ceiling(x0 / xstep) * xstep; k <= x1; k += xstep)
                {
                    var x = X(k, x0, x1, r);
                    g.DrawLine(pen, x, r.Top, x, r.Bottom);
                    g.DrawString(k.ToString(xstep < 0.1 ? "0.00" : "0.0") + "km", Font, br, x - 14, r.Bottom + 2);
                }
            }
        }

        static double NiceStep(double raw)
        {
            if (raw <= 0) return 1;
            var mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            var n = raw / mag;
            return (n < 1.5 ? 1 : n < 3.5 ? 2 : n < 7.5 ? 5 : 10) * mag;
        }

        void DrawTerrain(Graphics g, Rectangle r, double x0, double x1, float y0, float y1)
        {
            if (Data.Terrain.Count < 2) return;
            var pts = Data.Terrain.Select(t => new PointF(X(t.Key, x0, x1, r), Y(t.Value, y0, y1, r))).ToList();
            pts.Insert(0, new PointF(pts[0].X, r.Bottom));
            pts.Add(new PointF(pts[pts.Count - 1].X, r.Bottom));
            using (var br = new SolidBrush(ColTerrain))
                g.FillPolygon(br, pts.ToArray());
        }

        void DrawMission(Graphics g, Rectangle r, double x0, double x1, float y0, float y1)
        {
            if (Data.Mission.Count < 2) return;
            var pts = Data.Mission.Select(m => new PointF(X(m.DistKm, x0, x1, r), Y(m.Alt, y0, y1, r))).ToArray();
            using (var pen = new Pen(Color.FromArgb(170, ColMission), 1.5f) { DashStyle = DashStyle.Dash })
                g.DrawLines(pen, pts);
            using (var br = new SolidBrush(ColMission))
            using (var tb = new SolidBrush(Color.White))
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    g.FillEllipse(br, pts[i].X - 3, pts[i].Y - 3, 6, 6);
                    var label = Data.Mission[i].WpNo == 0 ? "H" : Data.Mission[i].WpNo.ToString();
                    g.DrawString(label, Font, tb, pts[i].X - 4, pts[i].Y - 16);
                }
            }
        }

        void DrawElectrical(Graphics g, Rectangle r, double x0, double x1)
        {
            if (Data.Trace.Count < 2) return;
            var vmax = Math.Max(1f, Data.Trace.Max(t => t.Volt));
            var imax = Math.Max(1f, Data.Trace.Max(t => t.Current));
            var v = Data.Trace.Select(t => new PointF(X(t.DistKm, x0, x1, r), r.Bottom - t.Volt / vmax * r.Height * 0.95f)).ToArray();
            var c = Data.Trace.Select(t => new PointF(X(t.DistKm, x0, x1, r), r.Bottom - t.Current / imax * r.Height * 0.95f)).ToArray();
            using (var pv = new Pen(Color.FromArgb(110, ColVolt)))
            using (var pc = new Pen(Color.FromArgb(90, ColCurr)))
            {
                g.DrawLines(pv, v);
                g.DrawLines(pc, c);
            }
            // right axis labels
            g.ResetClip();
            using (var bv = new SolidBrush(ColVolt))
            using (var bc = new SolidBrush(ColCurr))
            {
                var last = Data.Trace[Data.Trace.Count - 1];
                g.DrawString(last.Volt.ToString("0.0") + "V", Font, bv, r.Right + 2, r.Top);
                g.DrawString(last.Current.ToString("0.0") + "A", Font, bc, r.Right + 2, r.Top + 12);
            }
            g.SetClip(r);
        }

        void DrawTrace(Graphics g, Rectangle r, double x0, double x1, float y0, float y1)
        {
            if (Data.Trace.Count < 2) return;
            using (var ok = new Pen(ColTraceOk, 2f))
            using (var bad = new Pen(ColTraceBad, 2.5f))
            {
                float peakBad = float.MinValue;
                PointF peakPt = PointF.Empty;
                for (int i = 1; i < Data.Trace.Count; i++)
                {
                    var a = Data.Trace[i - 1];
                    var b = Data.Trace[i];
                    var outOfRange = b.Alt < _minAlt || b.Alt > _maxAlt;
                    g.DrawLine(outOfRange ? bad : ok, X(a.DistKm, x0, x1, r), Y(a.Alt, y0, y1, r),
                        X(b.DistKm, x0, x1, r), Y(b.Alt, y0, y1, r));
                    if (outOfRange && b.Alt > peakBad)
                    {
                        peakBad = b.Alt;
                        peakPt = new PointF(X(b.DistKm, x0, x1, r), Y(b.Alt, y0, y1, r));
                    }
                }
                if (peakBad > float.MinValue)
                    using (var br = new SolidBrush(ColTraceBad))
                        g.DrawString(peakBad.ToString("0.0") + "m", new Font(Font, FontStyle.Bold), br, peakPt.X + 3, peakPt.Y - 14);
            }

            // aircraft marker
            var lastPt = Data.Trace[Data.Trace.Count - 1];
            var px = X(lastPt.DistKm, x0, x1, r);
            var py = Y(lastPt.Alt, y0, y1, r);
            using (var br = new SolidBrush(Color.White))
                g.FillPolygon(br, new[] { new PointF(px + 8, py), new PointF(px - 6, py - 5), new PointF(px - 3, py), new PointF(px - 6, py + 5) });
        }

        void DrawLimits(Graphics g, Rectangle r, float y0, float y1)
        {
            DrawLimit(g, r, _maxAlt, ColMax, "Max: " + _maxAlt.ToString("0") + "m", y0, y1);
            DrawLimit(g, r, _minAlt, ColMin, "Min: " + _minAlt.ToString("0") + "m", y0, y1);
        }

        void DrawLimit(Graphics g, Rectangle r, float alt, Color col, string text, float y0, float y1)
        {
            var y = Y(alt, y0, y1, r);
            if (y < r.Top - 1 || y > r.Bottom + 1) return;
            using (var pen = new Pen(col, 1.5f) { DashStyle = DashStyle.Dash })
                g.DrawLine(pen, r.Left, y, r.Right, y);
            using (var br = new SolidBrush(col))
                g.DrawString(text, Font, br, r.Right - 70, y - 14);
        }

        void DrawLegend(Graphics g, Rectangle r)
        {
            var items = new[]
            {
                Tuple.Create(ColMission, "Mission"), Tuple.Create(ColTraceOk, "Trace"), Tuple.Create(ColTraceBad, "Out"),
                Tuple.Create(ColTerrain, "Terrain"), Tuple.Create(ColVolt, "V"), Tuple.Create(ColCurr, "A")
            };
            float x = r.Left + 6;
            var y = r.Top + 2;
            foreach (var it in items)
            {
                using (var br = new SolidBrush(it.Item1))
                using (var tb = new SolidBrush(Color.FromArgb(220, 230, 230, 230)))
                {
                    g.FillRectangle(br, x, y + 4, 10, 4);
                    g.DrawString(it.Item2, Font, tb, x + 12, y);
                    x += 14 + g.MeasureString(it.Item2, Font).Width + 4;
                }
            }
            if (Data.PeakTerrainAlt > 0)
                using (var br = new SolidBrush(Color.FromArgb(220, 200, 160, 110)))
                    g.DrawString("Terrain max: " + Data.PeakTerrainAlt.ToString("0") + "m", Font, br, x + 8, y);
        }

        void DrawStats(Graphics g, Rectangle r, double x0, double x1, float y0, float y1)
        {
            var cap = MainV2.comPort.MAV.param.ContainsKey("BATT_CAPACITY") ? MainV2.comPort.MAV.param["BATT_CAPACITY"].Value : 0;
            using (var bg = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
            using (var fg = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
            {
                int n = 0;
                foreach (var s in Data.Snapshots)
                {
                    n++;
                    var text =
                        $"#{n}\n" +
                        $"Dist Traveled  {s.DistM:0} m\n" +
                        $"Time in Air    {(int)(s.TimeS / 60)}m {(int)(s.TimeS % 60):00}s\n" +
                        $"Bat Remaining  {s.BatRemaining} %\n" +
                        $"Bat used EST   {s.UsedMah:0} mAh\n" +
                        $"Bat efficiency {s.MahPerKm:0} mAh/km\n" +
                        $"Bat km left    {(cap > 0 ? s.KmLeft(cap).ToString("0.0") : "-")} km";
                    var size = g.MeasureString(text, Font);
                    var cx = X((s.StartKm + s.EndKm) / 2, x0, x1, r);
                    var cy = Y(s.PeakAlt / 2, y0, y1, r);
                    var rect = new RectangleF(cx - size.Width / 2, cy - size.Height / 2, size.Width + 4, size.Height + 2);
                    // keep the box inside the plot: short flights put the centre near an edge.
                    // Top limit is below the legend row (drawn later); a box taller than the
                    // plot overflows downwards so the "#n" header stays readable.
                    const int legendH = 16;
                    rect.X = Math.Max(r.Left, Math.Min(rect.X, r.Right - rect.Width));
                    rect.Y = Math.Max(r.Top + legendH, Math.Min(rect.Y, r.Bottom - rect.Height));
                    g.FillRectangle(bg, rect);
                    g.DrawString(text, Font, fg, rect.X + 2, rect.Y + 1);
                }
            }
        }

        // ---------------- mouse ----------------

        void HeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _drag = Drag.Move;
            _dragFrom = Cursor.Position;
            _boundsFrom = Bounds;
        }

        void HeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (_drag != Drag.Move) return;
            var d = new Point(Cursor.Position.X - _dragFrom.X, Cursor.Position.Y - _dragFrom.Y);
            Location = new Point(_boundsFrom.X + d.X, _boundsFrom.Y + d.Y);
        }

        void EndDrag()
        {
            if (_drag == Drag.Move || _drag == Drag.Resize) SaveBounds();
            _drag = Drag.None;
            Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var r = PlotRect;
            AutoRange(out var x0, out var x1, out var y0, out var y1);

            if (e.Button == MouseButtons.Left && e.X < 14 && e.Y < HeaderH + 14)
            {
                _drag = Drag.Resize;
                _dragFrom = Cursor.Position;
                _boundsFrom = Bounds;
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                if (Math.Abs(e.Y - Y(_maxAlt, y0, y1, r)) <= 4) { _drag = Drag.Max; return; }
                if (Math.Abs(e.Y - Y(_minAlt, y0, y1, r)) <= 4) { _drag = Drag.Min; return; }
                _drag = Drag.Pan;
                _dragFrom = e.Location;
                _panX0 = x0; _panX1 = x1; _panY0 = y0; _panY1 = y1;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var r = PlotRect;
            AutoRange(out var x0, out var x1, out var y0, out var y1);

            switch (_drag)
            {
                case Drag.Max:
                    SetLimits(_minAlt, (float)Math.Round(Alt(e.Y, y0, y1, r)));
                    return;
                case Drag.Min:
                    SetLimits((float)Math.Round(Alt(e.Y, y0, y1, r)), _maxAlt);
                    return;
                case Drag.Pan:
                    var dx = (e.X - _dragFrom.X) / (double)r.Width * (_panX1 - _panX0);
                    var dy = (e.Y - _dragFrom.Y) / (float)r.Height * (_panY1 - _panY0);
                    _viewX0 = _panX0 - dx; _viewX1 = _panX1 - dx;
                    _viewY0 = _panY0 + dy; _viewY1 = _panY1 + dy;
                    Invalidate();
                    return;
                case Drag.Resize:
                    var d = new Point(Cursor.Position.X - _dragFrom.X, Cursor.Position.Y - _dragFrom.Y);
                    var nb = new Rectangle(_boundsFrom.X + d.X, _boundsFrom.Y + d.Y, _boundsFrom.Width - d.X, _boundsFrom.Height - d.Y);
                    if (nb.Width >= MinimumSize.Width && nb.Height >= MinimumSize.Height) Bounds = nb;
                    return;
            }

            var nearLine = Math.Abs(e.Y - Y(_maxAlt, y0, y1, r)) <= 4 || Math.Abs(e.Y - Y(_minAlt, y0, y1, r)) <= 4;
            Cursor = e.X < 14 && e.Y < HeaderH + 14 ? Cursors.SizeNWSE : nearLine ? Cursors.SizeNS : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            EndDrag();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            var r = PlotRect;
            AutoRange(out var x0, out var x1, out var y0, out var y1);
            var f = e.Delta > 0 ? 0.8 : 1.25;
            var km = Km(e.X, x0, x1, r);
            var alt = Alt(e.Y, y0, y1, r);
            _viewX0 = km - (km - x0) * f;
            _viewX1 = km + (x1 - km) * f;
            _viewY0 = (float)(alt - (alt - y0) * f);
            _viewY1 = (float)(alt + (y1 - alt) * f);
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Middle)
            {
                _viewX0 = _viewX1 = null;
                _viewY0 = _viewY1 = null;
                Invalidate();
            }
            else if (e.Button == MouseButtons.Left)
            {
                ResetBounds();
            }
        }

        // ---------------- placement ----------------

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null)
                Parent.Resize += (s, a) => KeepInsideParent();
        }

        void KeepInsideParent()
        {
            if (Parent == null || !Visible) return;
            if (!_userPlaced) { ResetBounds(false); return; }
            var pr = Parent.ClientRectangle;
            var b = Bounds;
            b.Width = Math.Min(b.Width, pr.Width);
            b.Height = Math.Min(b.Height, pr.Height);
            b.X = Math.Max(0, Math.Min(b.X, pr.Width - b.Width));
            b.Y = Math.Max(0, Math.Min(b.Y, pr.Height - b.Height));
            Bounds = b;
        }

        public void ResetBounds() => ResetBounds(true);

        void ResetBounds(bool save)
        {
            if (Parent == null) return;
            var h = Math.Max(MinimumSize.Height, Parent.ClientSize.Height / 3);
            // leave room for the zoom slider on the right of the map
            Bounds = new Rectangle(4, Parent.ClientSize.Height - h - 4, Math.Max(MinimumSize.Width, Parent.ClientSize.Width - 60), h);
            if (save)
            {
                _userPlaced = false;
                Settings.Instance.Remove("Custom_AltProfile_Bounds");
            }
        }

        void SaveBounds()
        {
            if (Parent == null) return;
            _userPlaced = true;
            Settings.Instance["Custom_AltProfile_Bounds"] = $"{Left},{Top},{Width},{Height}";
        }

        public void RestoreBounds()
        {
            var s = Settings.Instance.GetString("Custom_AltProfile_Bounds");
            var parts = s.Split(',').Select(p => int.TryParse(p, out var v) ? v : int.MinValue).ToArray();
            if (Parent != null && parts.Length == 4 && parts.All(v => v != int.MinValue))
            {
                var b = new Rectangle(parts[0], parts[1], parts[2], parts[3]);
                if (Parent.ClientRectangle.IntersectsWith(new Rectangle(b.X, b.Y, b.Width, HeaderH)))
                {
                    Bounds = b;
                    _userPlaced = true;
                    KeepInsideParent();
                    return;
                }
            }
            ResetBounds(false);
        }
    }
}
