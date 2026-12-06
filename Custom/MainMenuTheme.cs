#if !LIB
using System;
using System.Drawing;
using System.Windows.Forms;
using MissionPlanner.GCSViews;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// CustomGCS.mpsystheme: dark top menu bar. The stock icon set paints light_icon_background.png behind
    /// the bar and every item, and MainMenu_ItemClicked puts it back on each screen switch, so the images
    /// are swapped for a solid dark image again after clicks and whenever the bar repaints with one present.
    /// </summary>
    internal static class MainMenuTheme
    {
        static readonly Color Bar = Color.FromArgb(0x0B, 0x0F, 0x14);
        // a solid image rather than null: with no image the menu renderer falls back to its light gradient
        static readonly Bitmap BarImage = Solid(Bar);

        static Bitmap Solid(Color c)
        {
            var bmp = new Bitmap(8, 8);
            using (var g = Graphics.FromImage(bmp)) g.Clear(c);
            return bmp;
        }

        internal static void Attach(MainV2 owner)
        {
            if (!FlightData.GcsThemeActive) return;
            var menu = owner.MainMenu;
            menu.ItemClicked += (s, e) => menu.BeginInvoke((Action)(() => Apply(menu)));
            menu.Paint += (s, e) => { if (HasImage(menu)) menu.BeginInvoke((Action)(() => Apply(menu))); };
            Apply(menu);
        }

        static bool HasImage(ToolStrip menu)
        {
            if (menu.BackgroundImage != BarImage) return true;
            foreach (ToolStripItem item in menu.Items)
                if (item.BackgroundImage != null && item.BackgroundImage != BarImage) return true;
            return false;
        }

        static void Apply(ToolStrip menu)
        {
            if (menu.IsDisposed) return;
            if (menu.BackgroundImage != BarImage) menu.BackgroundImage = BarImage;
            menu.BackColor = Bar;
            foreach (ToolStripItem item in menu.Items)
                if (item.BackgroundImage != null && item.BackgroundImage != BarImage) item.BackgroundImage = BarImage;
        }
    }
}
#endif
