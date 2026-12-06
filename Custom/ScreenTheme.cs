#if !LIB
using System.IO;
using System.Windows.Forms;
using MissionPlanner.GCSViews;
using MissionPlanner.Utilities;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// CustomGCS.mpsystheme styles only DATA and PLAN. When MainSwitcher shows any other screen (SETUP,
    /// CONFIG, SIMULATION, HELP) the global theme colours are switched to stock BurntKermit first, so that
    /// screen and anything it opens look like stock MP; they switch back when DATA or PLAN is shown again.
    /// Without the CustomGCS theme this is plain ThemeManager.ApplyThemeTo.
    /// </summary>
    internal static class ScreenTheme
    {
        const string StockTheme = "BurntKermit.mpsystheme";
        static ThemeColorTable _gcs, _stock;

        /// <summary>True unless a stock-themed screen is showing.</summary>
        internal static bool GcsColoursActive { get; private set; } = true;

        internal static void Apply(Control screen)
        {
            if (FlightData.GcsThemeActive)
            {
                bool gcs = screen is FlightData || screen is FlightPlanner;
                if (gcs != GcsColoursActive)
                {
                    if (_gcs == null) _gcs = ThemeManager.thmColor; // the loaded CustomGCS table
                    (gcs ? _gcs : Stock()).SetTheme();
                    GcsColoursActive = gcs;
                }
            }
            ThemeManager.ApplyThemeTo(screen);
        }

        static ThemeColorTable Stock()
        {
            if (_stock != null) return _stock;
            var file = Settings.GetRunningDirectory() + StockTheme;
            try
            {
                if (File.Exists(file)) _stock = ThemeManager.ReadFromXmlFile<ThemeColorTable>(file);
            }
            catch
            {
                _stock = null;
            }
            if (_stock == null)
            {
                _stock = new ThemeColorTable();
                _stock.InitColors(); // BurntKermit defaults
            }
            return _stock;
        }
    }
}
#endif
