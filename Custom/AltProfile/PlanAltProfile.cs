#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MissionPlanner.CustomGcs.AltProfile
{
    internal sealed class PlanAltProfile : UserControl
    {
        static readonly Color WaypointColor = Color.FromArgb(255, 86, 75);
        readonly Panel _plot;
        AltProfileData _data = new AltProfileData();
        IReadOnlyDictionary<int, string> _labels = new Dictionary<int, string>();
        double _x0, _x1;
        float _y0, _y1;
        bool _manualView, _dragWarning, _pan;
        MissionPoint _dragPoint;
        float _startedAlt;
        Point _lastPointer;
        float? _warning;
        bool _terrainWarning;

        internal FlowLayoutPanel Toolbar { get; }
        internal event Action<int, float> WaypointShifted;
        internal event Action<float> WarningShifted;
        internal bool Interacting => _dragPoint != null || _dragWarning || _pan;

        internal PlanAltProfile(Action undo, Action redo)
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 26 };
            var title = new Label { Text = "Mission Alt Profile", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            var undoButton = new Button { Text = "Undo", Width = 54, Dock = DockStyle.Right };
            var redoButton = new Button { Text = "Redo", Width = 54, Dock = DockStyle.Right };
            undoButton.Click += (s, e) => undo();
            redoButton.Click += (s, e) => redo();
            header.Controls.Add(title);
            header.Controls.Add(undoButton);
            header.Controls.Add(redoButton);
            StyleLock.Lock(header, FloatingPanel.TitleBack, FloatingPanel.TitleFore);
            StyleLock.Lock(title, FloatingPanel.TitleBack, FloatingPanel.TitleFore);

            Toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Visible = false };
            _plot = new PlotPanel { Dock = DockStyle.Fill, TabStop = true };
            StyleLock.Lock(_plot, FloatingPanel.BodyBack, Color.White);
            _plot.Paint += (s, e) => PaintPlot(e.Graphics);
            _plot.MouseDown += OnPlotMouseDown;
            _plot.MouseMove += OnPlotMouseMove;
            _plot.MouseUp += OnPlotMouseUp;
            _plot.MouseWheel += OnPlotMouseWheel;
            _plot.MouseCaptureChanged += (s, e) =>
            {
                if (!_plot.Capture && Interacting) FinishDrag(false);
            };

            Controls.Add(_plot);
            Controls.Add(Toolbar);
            Controls.Add(header);
        }

        internal void SetProfile(AltProfileData data, IReadOnlyDictionary<int, string> labels)
        {
            if (Interacting) return;
            _data = data;
            _labels = labels;
            _plot.Invalidate();
        }

        internal void SetWarning(float? value, bool terrain)
        {
            if (_dragWarning) return;
            _warning = value;
            _terrainWarning = terrain;
            _plot.Invalidate();
        }

        Rectangle Plot => Rectangle.FromLTRB(44, 10, Math.Max(45, _plot.Width - 23), Math.Max(11, _plot.Height - 20));

        void AutoRange()
        {
            if (_manualView || Interacting) return;
            _x0 = 0;
            _x1 = Math.Max(.05, _data.MissionKm * 1.06);
            var heights = _data.Mission.Select(point => point.Alt).Concat(_data.Terrain.Select(point => point.Value));
            _y0 = Math.Min(0, heights.DefaultIfEmpty().Min());
            _y1 = Math.Max(20, heights.DefaultIfEmpty().Max());
            if (_warning.HasValue && (!_terrainWarning || _data.Terrain.Count > 0))
            {
                _y0 = Math.Min(_y0, _warning.Value + (_terrainWarning ? _data.Terrain.Min(point => point.Value) : 0));
                _y1 = Math.Max(_y1, _warning.Value + (_terrainWarning ? _data.Terrain.Max(point => point.Value) : 0));
            }
            var pad = Math.Max(2, (_y1 - _y0) * .12f);
            _y0 -= pad;
            _y1 += pad;
        }

        float X(double km) => AltProfileRenderer.X(km, _x0, _x1, Plot);
        float Y(double m) => AltProfileRenderer.Y(m, _y0, _y1, Plot);
        double Km(int px) => _x0 + (px - Plot.Left) * (_x1 - _x0) / Plot.Width;
        float Altitude(int py) => _y0 + (Plot.Bottom - py) * (_y1 - _y0) / Plot.Height;

        void PaintPlot(Graphics graphics)
        {
            AutoRange();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = Plot;
            AltProfileRenderer.DrawGrid(graphics, Font, bounds, _x0, _x1, _y0, _y1);
            var saved = graphics.Save();
            graphics.SetClip(bounds);
            AltProfileRenderer.DrawTerrain(graphics, _data, bounds, _x0, _x1, _y0, _y1);
            DrawWarning(graphics, bounds);
            AltProfileRenderer.DrawMission(graphics, _data, Font, bounds, _x0, _x1, _y0, _y1, WaypointColor,
                point => point.WpNo == 0 ? "Home" : _labels.TryGetValue(point.WpNo, out var label) ? label : "WP#" + point.WpNo);
            if (_data.Terrain.Count > 0)
            {
                var peak = _data.Terrain.OrderByDescending(sample => sample.Value).First();
                float peakX = X(peak.Key);
                if (peakX >= bounds.Left && peakX <= bounds.Right)
                {
                    var text = $"Max: {peak.Value:0} m";
                    graphics.DrawString(text, Font, Brushes.Wheat,
                        Math.Min(peakX, bounds.Right - graphics.MeasureString(text, Font).Width), Y(peak.Value) - 15);
                }
            }
            graphics.Restore(saved);
        }

        void DrawWarning(Graphics graphics, Rectangle bounds)
        {
            if (!_warning.HasValue) return;
            if (!_terrainWarning)
            {
                AltProfileRenderer.DrawLimit(graphics, Font, bounds, _warning.Value, WaypointColor, "Alt Warn", _y0, _y1);
                return;
            }
            if (_data.Terrain.Count < 2) return;
            using (var pen = new Pen(WaypointColor, 1.5f) { DashStyle = DashStyle.Dash })
                graphics.DrawLines(pen, _data.Terrain.Select(sample => new PointF(X(sample.Key), Y(sample.Value + _warning.Value))).ToArray());
            graphics.DrawString("Alt Warn", Font, Brushes.OrangeRed, bounds.Right - 70,
                Y(WarningAt(Km(bounds.Right))) - 14);
        }

        float WarningAt(double km) => _warning.GetValueOrDefault() +
            (_terrainWarning && _data.Terrain.Count > 0
                ? _data.Terrain.OrderBy(sample => Math.Abs(sample.Key - km)).First().Value : 0);

        void OnPlotMouseDown(object sender, MouseEventArgs e)
        {
            _plot.Focus();
            AutoRange();
            if (e.Button == MouseButtons.Middle)
            {
                _manualView = false;
                _plot.Invalidate();
                return;
            }
            if (!Plot.Contains(e.Location) || e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) return;
            _lastPointer = e.Location;
            if (e.Button == MouseButtons.Left)
            {
                _dragPoint = _data.Mission.Where(point => point.WpNo > 0 && _labels.ContainsKey(point.WpNo))
                    .OrderBy(point => Math.Abs(X(point.DistKm) - e.X) + Math.Abs(Y(point.Alt) - e.Y))
                    .FirstOrDefault(point => Math.Abs(X(point.DistKm) - e.X) <= 8 && Math.Abs(Y(point.Alt) - e.Y) <= 8);
                _dragWarning = _dragPoint == null && _warning.HasValue && (!_terrainWarning || _data.Terrain.Count > 0) &&
                    Math.Abs(Y(WarningAt(Km(e.X))) - e.Y) <= 5;
            }
            _pan = _dragPoint == null && !_dragWarning;
            _startedAlt = _dragPoint?.Alt ?? _warning.GetValueOrDefault();
            _plot.Capture = true;
        }

        void OnPlotMouseMove(object sender, MouseEventArgs e)
        {
            if (!Interacting) return;
            float shift = Altitude(e.Y) - Altitude(_lastPointer.Y);
            if (_dragPoint != null) _dragPoint.Alt += shift;
            else if (_dragWarning) _warning += shift;
            else
            {
                var dx = Km(_lastPointer.X) - Km(e.X);
                _x0 += dx;
                _x1 += dx;
                _y0 -= shift;
                _y1 -= shift;
                _manualView = true;
            }
            _lastPointer = e.Location;
            _plot.Invalidate();
        }

        void OnPlotMouseUp(object sender, MouseEventArgs e) => FinishDrag(true);

        void FinishDrag(bool commit)
        {
            var point = _dragPoint;
            var warning = _dragWarning;
            var delta = (point?.Alt ?? _warning.GetValueOrDefault()) - _startedAlt;
            if (point != null) point.Alt = _startedAlt;
            if (warning) _warning = _startedAlt;
            _dragPoint = null;
            _dragWarning = _pan = false;
            _plot.Capture = false;
            if (commit && Math.Abs(delta) > .001f)
            {
                if (point != null) WaypointShifted?.Invoke(point.WpNo, delta);
                else if (warning) WarningShifted?.Invoke(delta);
            }
            _plot.Invalidate();
        }

        void OnPlotMouseWheel(object sender, MouseEventArgs e)
        {
            if (Interacting || !Plot.Contains(e.Location)) return;
            AutoRange();
            var zoom = Math.Pow(1.2, -e.Delta / 120.0);
            if ((_x1 - _x0) * zoom < .002 || (_x1 - _x0) * zoom > 100000) return;
            var km = Km(e.X);
            var alt = Altitude(e.Y);
            _x0 = km + (_x0 - km) * zoom;
            _x1 = km + (_x1 - km) * zoom;
            _y0 = alt + (float)((_y0 - alt) * zoom);
            _y1 = alt + (float)((_y1 - alt) * zoom);
            _manualView = true;
            _plot.Invalidate();
        }

        sealed class PlotPanel : Panel
        {
            internal PlotPanel()
            {
                SetStyle(ControlStyles.Selectable, true);
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }
    }
}
#endif
