using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace MissionPlanner.CustomGcs.AltProfile
{
    internal static class AltProfileRenderer
    {
        static readonly Color ColGrid = Color.FromArgb(60, 255, 255, 255);
        internal static readonly Color ColTerrain = Color.FromArgb(150, 120, 85, 50);
        internal static readonly Color ColMission = Color.FromArgb(0, 200, 255);

        internal static float X(double km, double x0, double x1, Rectangle r) => (float)(r.Left + (km - x0) / (x1 - x0) * r.Width);
        internal static float Y(double alt, float y0, float y1, Rectangle r) => (float)(r.Bottom - (alt - y0) / (y1 - y0) * r.Height);

        internal static void DrawGrid(Graphics g, Font font, Rectangle r, double x0, double x1, float y0, float y1)
        {
            using (var pen = new Pen(ColGrid))
            using (var br = new SolidBrush(Color.FromArgb(200, 220, 220, 220)))
            {
                var ystep = NiceStep((y1 - y0) / 5);
                for (var a = Math.Ceiling(y0 / ystep) * ystep; a <= y1; a += ystep)
                {
                    var y = Y(a, y0, y1, r);
                    g.DrawLine(pen, r.Left, y, r.Right, y);
                    g.DrawString(a.ToString("0") + "m", font, br, 2, y - 7);
                }
                var xstep = NiceStep((x1 - x0) / 6);
                for (var k = Math.Ceiling(x0 / xstep) * xstep; k <= x1; k += xstep)
                {
                    var x = X(k, x0, x1, r);
                    g.DrawLine(pen, x, r.Top, x, r.Bottom);
                    g.DrawString(k.ToString(xstep < 0.1 ? "0.00" : "0.0") + "km", font, br, x - 14, r.Bottom + 2);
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

        internal static void DrawTerrain(Graphics g, AltProfileData data, Rectangle r, double x0, double x1, float y0, float y1)
        {
            if (data.Terrain.Count < 2) return;
            var pts = data.Terrain.Select(t => new PointF(X(t.Key, x0, x1, r), Y(t.Value, y0, y1, r))).ToList();
            pts.Insert(0, new PointF(pts[0].X, r.Bottom));
            pts.Add(new PointF(pts[pts.Count - 1].X, r.Bottom));
            using (var br = new SolidBrush(ColTerrain))
                g.FillPolygon(br, pts.ToArray());
        }

        internal static void DrawMission(Graphics g, AltProfileData data, Font font, Rectangle r, double x0, double x1, float y0, float y1,
            Color? color = null, Func<MissionPoint, string> labelFor = null)
        {
            if (data.Mission.Count < 2) return;
            var pts = data.Mission.Select(m => new PointF(X(m.DistKm, x0, x1, r), Y(m.Alt, y0, y1, r))).ToArray();
            using (var pen = new Pen(Color.FromArgb(170, color ?? ColMission), 1.5f) { DashStyle = DashStyle.Dash })
                g.DrawLines(pen, pts);
            using (var br = new SolidBrush(color ?? ColMission))
            using (var tb = new SolidBrush(Color.White))
            {
                for (int i = 0; i < pts.Length; i++)
                {
                    g.FillEllipse(br, pts[i].X - 3, pts[i].Y - 3, 6, 6);
                    var point = data.Mission[i];
                    var label = labelFor?.Invoke(point) ?? (point.WpNo == 0 ? "H" : point.WpNo.ToString());
                    g.DrawString(label, font, tb, pts[i].X - 4, pts[i].Y - 16);
                }
            }
        }

        internal static void DrawLimit(Graphics g, Font font, Rectangle r, float alt, Color col, string text, float y0, float y1)
        {
            var y = Y(alt, y0, y1, r);
            if (y < r.Top - 1 || y > r.Bottom + 1) return;
            using (var pen = new Pen(col, 1.5f) { DashStyle = DashStyle.Dash })
                g.DrawLine(pen, r.Left, y, r.Right, y);
            using (var br = new SolidBrush(col))
                g.DrawString(text, font, br, r.Right - 70, y - 14);
        }
    }
}
