using System;
using System.Collections.Generic;
using System.Drawing;
using GMap.NET;
using GMap.NET.WindowsForms;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E10: vehicle info box drawn below-left of the vehicle (manual V1.6.3 §16, CHANGELOG 1.5.3):
    /// <code>
    /// #001
    /// GCS255
    /// Auto/Wp14(99m) &amp; 20.1m/s      (Guided: Guided(Q:1)(120m) &amp; 20.1m/s)
    /// 99.9m
    /// </code>
    /// Green, or red while out of the Alt Profile band. A VSI mini panel sits to the right:
    /// ▲ LimeGreen (&gt; 0.3 m/s), ▼ OrangeRed (&lt; -0.3 m/s), ● Gray, absolute value in the
    /// CONFIG &gt; Planner speed unit. Text values are given already converted to the display units.
    /// </summary>
    public class GMapMarkerInfoBox : GMapMarker
    {
        const int VsiMinWidth = 34;
        const int LineH = 14, Pad = 4, GapY = 22;

        public static readonly Color OkBack = Color.FromArgb(190, 20, 160, 40);
        public static readonly Color WarnBack = Color.FromArgb(190, 210, 40, 40);
        public static readonly Color VsiBack = Color.FromArgb(190, 25, 70, 45);

        static readonly Font TextFont = new Font("Segoe UI", 8f, FontStyle.Bold);
        static readonly Font VsiFont = new Font("Segoe UI", 7f, FontStyle.Bold);

        string[] _lines = new string[0];
        float _climb, _climbShown;
        string _climbUnit = "m/s";
        int _vsiWidth = VsiMinWidth;
        bool _warn;
        int _boxWidth = 160;
        int _textWidth;

        static readonly Graphics Measure = Graphics.FromImage(new Bitmap(1, 1));

        public GMapMarkerInfoBox(PointLatLng p) : base(p)
        {
            IsHitTestVisible = false;
            Layout();
        }

        /// <summary>Minimum width of the text box (px, without the VSI panel); user-resizable.
        /// The box grows past it when a line (e.g. a long Guided line) would otherwise be cut.</summary>
        public int BoxWidth
        {
            get => _boxWidth;
            set { _boxWidth = Math.Max(90, Math.Min(600, value)); Layout(); }
        }

        /// <summary>Drawn width: <see cref="BoxWidth"/> or the longest line, whichever is wider.</summary>
        public int DrawWidth => Math.Max(_boxWidth, _textWidth);

        internal IReadOnlyList<string> Lines => _lines;

        int BoxHeight => Pad * 2 + LineH * Math.Max(1, _lines.Length);

        /// <summary>Box rectangle in map control coordinates.</summary>
        public Rectangle BoxRect => new Rectangle(LocalPosition.X, LocalPosition.Y, DrawWidth, BoxHeight);

        void Layout()
        {
            var w = DrawWidth;
            Size = new Size(w + 2 + _vsiWidth, BoxHeight);
            // box top-left: left of and below the vehicle icon
            Offset = new Point(-(w * 3 / 4), GapY);
        }

        /// <summary>Returns true when anything visible changed. <paramref name="climbMs"/> (m/s) picks
        /// the VSI symbol; <paramref name="climbShown"/> is the same rate in <paramref name="climbUnit"/>.</summary>
        public bool Update(PointLatLng pos, string[] lines, float climbMs, float climbShown, string climbUnit, bool warn)
        {
            var changed = Position != pos || warn != _warn || Math.Abs(climbMs - _climb) >= 0.05f ||
                          Math.Abs(climbShown - _climbShown) >= 0.05f || climbUnit != _climbUnit ||
                          lines.Length != _lines.Length;
            if (!changed)
                for (int i = 0; i < lines.Length; i++)
                    if (lines[i] != _lines[i]) { changed = true; break; }
            if (!changed) return false;

            var tw = 0f;
            lock (Measure)
                foreach (var l in lines)
                    tw = Math.Max(tw, Measure.MeasureString(l, TextFont).Width);
            var textWidth = (int)Math.Ceiling(tw) + Pad * 2;
            float vw;
            lock (Measure)
                vw = Math.Max(Measure.MeasureString(climbUnit, VsiFont).Width,
                    Measure.MeasureString(Math.Abs(climbShown).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture), VsiFont).Width);
            var vsiWidth = Math.Max(VsiMinWidth, (int)Math.Ceiling(vw) + 6);
            var relayout = lines.Length != _lines.Length || textWidth != _textWidth || vsiWidth != _vsiWidth;
            _vsiWidth = vsiWidth;
            _climbShown = climbShown;
            _climbUnit = climbUnit;
            _textWidth = textWidth;
            _lines = lines;
            _climb = climbMs;
            _warn = warn;
            Position = pos;
            if (relayout) Layout();
            return true;
        }

        public override void OnRender(IGraphics g)
        {
            var x = LocalPosition.X;
            var y = LocalPosition.Y;
            var h = BoxHeight;
            var bw = DrawWidth;

            using (var back = new SolidBrush(_warn ? WarnBack : OkBack))
            using (var edge = new Pen(Color.FromArgb(220, 255, 255, 255), 1))
            {
                g.FillRectangle(back, x, y, bw, h);
                g.DrawRectangle(edge, x, y, bw, h);
            }
            using (var fore = new SolidBrush(Color.White))
            {
                for (int i = 0; i < _lines.Length; i++)
                    g.DrawString(_lines[i], TextFont, fore,
                        new RectangleF(x + Pad, y + Pad + i * LineH, bw - Pad, LineH + 2));
            }

            // VSI mini panel
            var vx = x + bw + 2;
            using (var back = new SolidBrush(VsiBack))
                g.FillRectangle(back, vx, y, _vsiWidth, h);

            Color c;
            string sym;
            if (_climb > 0.3f) { c = Color.LimeGreen; sym = "▲"; }
            else if (_climb < -0.3f) { c = Color.OrangeRed; sym = "▼"; }
            else { c = Color.Gray; sym = "●"; }

            var cx = vx + _vsiWidth / 2f;
            using (var b = new SolidBrush(c))
            using (var symFont = new Font("Segoe UI Symbol", 11f, FontStyle.Bold))
            {
                var ss = g.MeasureString(sym, symFont);
                g.DrawString(sym, symFont, b, cx - ss.Width / 2, y + 2);
            }
            using (var b = new SolidBrush(Color.FromArgb(120, 200, 255)))
            {
                var v = Math.Abs(_climbShown).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                var vs = g.MeasureString(v, VsiFont);
                g.DrawString(v, VsiFont, b, cx - vs.Width / 2, y + h - 2 * LineH + 2);
                var us = g.MeasureString(_climbUnit, VsiFont);
                g.DrawString(_climbUnit, VsiFont, b, cx - us.Width / 2, y + h - LineH + 1);
            }
        }
    }
}
