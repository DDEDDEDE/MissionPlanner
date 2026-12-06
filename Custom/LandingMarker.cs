using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using GMap.NET;
using GMap.NET.WindowsForms;

namespace MissionPlanner.CustomGcs
{
    /// <summary>E11: single "LAND target" marker on the FlightData map.</summary>
    public static class LandingMarker
    {
        static GMapControl _map;
        static GMapOverlay _overlay;

        public static void Init(GMapControl map)
        {
            _map = map;
            _overlay = new GMapOverlay("custom_landing");
            map.Overlays.Add(_overlay);
        }

        public static void Set(double lat, double lng)
        {
            if (_overlay == null) return;
            void act()
            {
                _overlay.Markers.Clear();
                var m = new GMapMarkerLanding(new PointLatLng(lat, lng))
                {
                    ToolTipText = $"LAND 목표\n{lat:0.00000}, {lng:0.00000}\n{DateTime.Now:HH:mm:ss}",
                    ToolTipMode = MarkerTooltipMode.OnMouseOver
                };
                _overlay.Markers.Add(m);
            }
            if (_map != null && _map.InvokeRequired) _map.BeginInvoke((Action)act); else act();
        }

        public static void Clear()
        {
            if (_overlay == null) return;
            void act() => _overlay.Markers.Clear();
            if (_map != null && _map.InvokeRequired) _map.BeginInvoke((Action)act); else act();
        }
    }

    public class GMapMarkerLanding : GMapMarker
    {
        const int D = 32;

        public GMapMarkerLanding(PointLatLng p) : base(p)
        {
            Size = new Size(D, D + 14);
            Offset = new Point(-D / 2, -D / 2);
        }

        public override void OnRender(IGraphics g)
        {
            var x = LocalPosition.X;
            var y = LocalPosition.Y;
            using (var fill = new SolidBrush(Color.FromArgb(140, 255, 140, 0)))
            using (var edge = new Pen(Color.FromArgb(230, 255, 120, 0), 2))
            {
                g.FillEllipse(fill, x, y, D, D);
                g.DrawEllipse(edge, x, y, D, D);
            }
            // white downward arrow
            var cx = x + D / 2f;
            using (var arrow = new SolidBrush(Color.White))
            {
                g.FillRectangle(arrow, cx - 2.5f, y + 6, 5, 11);
                g.FillPolygon(arrow, new[] { new PointF(cx - 8, y + 16), new PointF(cx + 8, y + 16), new PointF(cx, y + 26) });
            }
            using (var f = new Font("Segoe UI", 8f, FontStyle.Bold))
            using (var tb = new SolidBrush(Color.FromArgb(255, 255, 80, 30)))
                g.DrawString("LAND", f, tb, x + 2, y + D);
        }
    }
}
