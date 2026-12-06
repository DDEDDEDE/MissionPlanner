using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E7: heading-up compass card. The card rotates with <see cref="Heading"/>, the aircraft symbol
    /// stays pointing up, and an "H" marker on the ring shows the bearing to home.
    /// N is red, S is blue. Below the card: home distance and the E14 remaining range/time,
    /// in the CONFIG &gt; Planner distance unit.
    /// </summary>
    public class CompassView : UserControl
    {
        public static readonly Color NorthColor = Color.FromArgb(230, 60, 60);
        public static readonly Color SouthColor = Color.FromArgb(70, 150, 255);
        public static readonly Color HomeColor = Color.FromArgb(60, 210, 90);
        public static readonly Color CardColor = Color.FromArgb(200, 210, 215);
        public static readonly Color AircraftColor = Color.FromArgb(255, 210, 40);

        float _heading;
        float? _homeBearing;
        float? _homeDistance;
        string _remaining;
        bool _valid;

        /// <summary>Text band above the card (heading) and one line below it (home, remaining).</summary>
        const int TextBand = 18, LineBand = 17, Lubber = 10;

        /// <summary>Smallest body that shows the card and both text lines without clipping.</summary>
        public static readonly Size MinimumContent = new Size(160, TextBand + Lubber + 70 + 2 * LineBand + 6);

        public CompassView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = FloatingPanel.BodyBack;
            ForeColor = CardColor;
            StyleLock.Lock(this, FloatingPanel.BodyBack, CardColor);
        }

        /// <summary>Vehicle heading in degrees (0 = north).</summary>
        public float Heading => _heading;

        /// <summary>Update all values at once; repaints only when something visible changed.</summary>
        public void SetState(bool valid, float heading, float? homeBearing, float? homeDistance, string remaining = null)
        {
            heading = Norm(heading);
            if (homeBearing.HasValue) homeBearing = Norm(homeBearing.Value);
            // compared with the last drawn state, so slow drift still repaints once it adds up
            var changed = valid != _valid
                          || AngDiff(heading, _heading) > 0.2f
                          || homeBearing.HasValue != _homeBearing.HasValue
                          || (homeBearing.HasValue && AngDiff(homeBearing.Value, _homeBearing.Value) > 0.2f)
                          || (homeDistance.HasValue != _homeDistance.HasValue)
                          || (homeDistance.HasValue && Math.Abs(homeDistance.Value - _homeDistance.Value) >= 1f)
                          || remaining != _remaining
                          || _unitsDrawn != DisplayUnits.Distance;
            if (!changed) return;
            _remaining = remaining;
            _valid = valid;
            _heading = heading;
            _homeBearing = homeBearing;
            _homeDistance = homeDistance;
            Invalidate();
        }

        /// <summary>Smallest angle between two bearings (359 vs 1 = 2).</summary>
        static float AngDiff(float a, float b)
        {
            var d = Math.Abs(a - b) % 360f;
            return d > 180f ? 360f - d : d;
        }

        static float Norm(float deg)
        {
            deg %= 360f;
            return deg < 0 ? deg + 360f : deg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);

            const int textBand = TextBand, lubber = Lubber; // heading text and fixed triangle above the ring
            const int bottomBand = 2 * LineBand + 2;          // home distance, remaining flight
            _unitsDrawn = DisplayUnits.Distance;
            var size = Math.Min(ClientSize.Width - 8, ClientSize.Height - textBand - bottomBand - lubber - 4);
            if (size < 40) return;
            var r = size / 2f;
            var cx = ClientSize.Width / 2f;
            var cy = textBand + lubber + r + (ClientSize.Height - textBand - bottomBand - lubber - size) / 2f;

            using (var ring = new Pen(Color.FromArgb(90, 110, 115), 1.5f))
            using (var face = new SolidBrush(Color.FromArgb(22, 26, 30)))
            {
                g.FillEllipse(face, cx - r, cy - r, 2 * r, 2 * r);
                g.DrawEllipse(ring, cx - r, cy - r, 2 * r, 2 * r);
            }

            var dim = !_valid;
            var cardColor = dim ? Color.FromArgb(110, 120, 125) : CardColor;

            // ticks every 10 deg, long every 30 deg
            using (var tick = new Pen(cardColor, 1f))
            using (var tickLong = new Pen(cardColor, 2f))
            {
                for (int b = 0; b < 360; b += 10)
                {
                    var len = b % 30 == 0 ? r * 0.14f : r * 0.07f;
                    var p1 = Polar(cx, cy, r - 1, b - _heading);
                    var p2 = Polar(cx, cy, r - 1 - len, b - _heading);
                    g.DrawLine(b % 30 == 0 ? tickLong : tick, p1, p2);
                }
            }

            // cardinal letters and numbers (upright text placed on the rotating card)
            var fontSize = Math.Max(7f, r * 0.17f);
            using (var bold = new Font("Segoe UI", fontSize, FontStyle.Bold))
            using (var small = new Font("Segoe UI", fontSize * 0.72f))
            {
                for (int b = 0; b < 360; b += 30)
                {
                    string text;
                    Color c = cardColor;
                    Font f = small;
                    switch (b)
                    {
                        case 0: text = "N"; c = dim ? cardColor : NorthColor; f = bold; break;
                        case 90: text = "E"; f = bold; break;
                        case 180: text = "S"; c = dim ? cardColor : SouthColor; f = bold; break;
                        case 270: text = "W"; f = bold; break;
                        default: text = (b / 10).ToString(CultureInfo.InvariantCulture); break;
                    }
                    var p = Polar(cx, cy, r * 0.70f, b - _heading);
                    DrawCentered(g, text, f, c, p);
                }
            }

            // home marker on the ring
            if (_valid && _homeBearing.HasValue)
            {
                var hp = Polar(cx, cy, r * 0.88f, _homeBearing.Value - _heading);
                var hr = Math.Max(6f, r * 0.11f);
                using (var hb = new SolidBrush(HomeColor))
                using (var hf = new Font("Segoe UI", hr * 0.95f, FontStyle.Bold))
                {
                    g.FillEllipse(hb, hp.X - hr, hp.Y - hr, 2 * hr, 2 * hr);
                    DrawCentered(g, "H", hf, Color.Black, hp);
                }
            }

            // fixed lubber line and aircraft symbol
            using (var ac = new SolidBrush(dim ? cardColor : AircraftColor))
            {
                g.FillPolygon(ac, new[]
                {
                    new PointF(cx, cy - r - 1), new PointF(cx - 5, cy - r - 9), new PointF(cx + 5, cy - r - 9)
                });
                var s = r * 0.32f;
                g.FillPolygon(ac, new[]
                {
                    new PointF(cx, cy - s), new PointF(cx + s * 0.55f, cy + s * 0.75f),
                    new PointF(cx, cy + s * 0.40f), new PointF(cx - s * 0.55f, cy + s * 0.75f)
                });
            }

            // numeric heading on top, home distance at the bottom
            using (var f = new Font("Segoe UI", 9f, FontStyle.Bold))
            {
                var hdg = _valid ? _heading.ToString("000", CultureInfo.InvariantCulture) + "°" : "---";
                DrawCentered(g, hdg, f, dim ? cardColor : Color.White, new PointF(cx, cy - r - lubber - textBand / 2f));
                if (_valid && _homeDistance.HasValue)
                    DrawFitted(g, "H " + DisplayUnits.FormatDistance(_homeDistance.Value), f, HomeColor,
                        new PointF(cx, cy + r + LineBand / 2f + 1));
                if (!string.IsNullOrEmpty(_remaining))
                    DrawFitted(g, _remaining, f, dim ? cardColor : Color.White,
                        new PointF(cx, cy + r + LineBand * 1.5f + 1));
            }
        }

        /// <summary>Point at <paramref name="radius"/> from centre, <paramref name="deg"/> clockwise from up.</summary>
        static PointF Polar(float cx, float cy, float radius, float deg)
        {
            var a = deg * Math.PI / 180.0;
            return new PointF(cx + (float)(radius * Math.Sin(a)), cy - (float)(radius * Math.Cos(a)));
        }

        string _unitsDrawn;

        /// <summary>Like <see cref="DrawCentered"/>, but shrinks the font so a narrow window does not cut the text.</summary>
        void DrawFitted(Graphics g, string text, Font f, Color c, PointF p)
        {
            var room = ClientSize.Width - 4f;
            var width = g.MeasureString(text, f).Width;
            if (width <= room)
            {
                DrawCentered(g, text, f, c, p);
                return;
            }
            using (var smaller = new Font(f.FontFamily, Math.Max(6f, f.Size * room / width), f.Style))
                DrawCentered(g, text, smaller, c, p);
        }

        static void DrawCentered(Graphics g, string text, Font f, Color c, PointF p)
        {
            var sz = g.MeasureString(text, f);
            using (var b = new SolidBrush(c))
                g.DrawString(text, f, b, p.X - sz.Width / 2f, p.Y - sz.Height / 2f);
        }
    }
}
