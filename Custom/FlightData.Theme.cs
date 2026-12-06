#if !LIB
using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using MissionPlanner.CustomGcs;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    /// <summary>
    /// design-system/MASTER.md applied to the stock DATA layout. Colours come from CustomGCS.mpsystheme;
    /// this file covers what the theme file cannot reach: the HUD ground colour (reset by the "Ground
    /// Color" menu on load) and the action tab headers. Nothing here runs unless CustomGCS.mpsystheme is
    /// the selected theme.
    /// </summary>
    public partial class FlightData
    {
        internal const string GcsThemeFile = "CustomGCS.mpsystheme";
        static readonly Color GcsAccent = Color.FromArgb(0x22, 0xD3, 0xEE);
        static readonly Color GcsCard = Color.FromArgb(0x17, 0x20, 0x2B);
        static readonly Color GcsSurface = Color.FromArgb(0x11, 0x18, 0x21);
        static readonly Color GcsBorder = Color.FromArgb(0x26, 0x32, 0x41);
        static readonly Color GcsText = Color.FromArgb(0xE6, 0xED, 0xF3);
        static readonly Color GcsMuted = Color.FromArgb(0x94, 0xA3, 0xB8);
        Timer _gcsThemeTimer;

        internal static bool GcsThemeActive =>
            string.Equals(Settings.Instance["theme"], GcsThemeFile, StringComparison.OrdinalIgnoreCase);

        void InitGcsTheme()
        {
            if (!GcsThemeActive) return;

            UseGcsTabPainting(tabControlactions);

            // the "Ground Color" menu handler resets the HUD ground after the theme is applied
            _gcsThemeTimer = new Timer { Interval = 1000 };
            _gcsThemeTimer.Tick += (s, e) => ApplyGcsHudGround();
            _gcsThemeTimer.Start();
            Disposed += (s, e) => _gcsThemeTimer.Dispose();
            ApplyGcsHudGround();
        }

        void ApplyGcsHudGround()
        {
            if (!ScreenTheme.GcsColoursActive) return; // a stock-themed screen is showing
            if (hud1.groundColor1 != ThemeManager.HudGroundTop || hud1.groundColor2 != ThemeManager.HudGroundBot)
            {
                hud1.groundColor1 = ThemeManager.HudGroundTop;
                hud1.groundColor2 = ThemeManager.HudGroundBot;
            }
        }

        /// <summary>
        /// The native tab control paints light 3D edges that owner-draw cannot remove, and painting over them
        /// afterwards flickers on every click. With UserPaint (+ double buffering) the control skips its own
        /// painting and the whole header is drawn here in one buffered pass; clicks stay native.
        /// </summary>
        static void UseGcsTabPainting(TabControl tabs)
        {
            typeof(Control).GetMethod("SetStyle", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(tabs, new object[]
                {
                    ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true
                });
            tabs.Paint += (s, e) => PaintGcsTabs(e.Graphics, tabs);
            tabs.SelectedIndexChanged += (s, e) => tabs.Invalidate();
            tabs.Invalidate();
        }

        static void PaintGcsTabs(Graphics g, TabControl tabs)
        {
            using (var back = new SolidBrush(ThemeManager.BGColor))
                g.FillRectangle(back, tabs.ClientRectangle);
            if (tabs.TabCount == 0) return;

            // page frame in the Alt Profile header colour
            var page = tabs.DisplayRectangle;
            var outer = page;
            outer.Inflate(5, 5);
            using (var ring = new Region(outer))
            using (var frame = new SolidBrush(FloatingPanel.TitleBack))
            {
                ring.Exclude(page);
                g.FillRegion(frame, ring);
            }

            for (int i = 0; i < tabs.TabCount; i++)
                if (i != tabs.SelectedIndex) DrawGcsTabItem(g, tabs, i, false);
            if (tabs.SelectedIndex >= 0) DrawGcsTabItem(g, tabs, tabs.SelectedIndex, true);
        }

        static void DrawGcsTabItem(Graphics g, TabControl tabs, int index, bool selected)
        {
            var bounds = tabs.GetTabRect(index);
            if (selected) bounds.Inflate(2, 2);
            using (var back = new SolidBrush(selected ? GcsCard : GcsSurface))
                g.FillRectangle(back, bounds);
            using (var line = new Pen(selected ? FloatingPanel.TitleBack : GcsBorder))
                g.DrawRectangle(line, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
            if (selected)
                using (var accent = new SolidBrush(GcsAccent))
                    g.FillRectangle(accent, bounds.X + 1, bounds.Bottom - 3, bounds.Width - 2, 2);
            TextRenderer.DrawText(g, tabs.TabPages[index].Text, tabs.Font, bounds, selected ? GcsText : GcsMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
#endif
