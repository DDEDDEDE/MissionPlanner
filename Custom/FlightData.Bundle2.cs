#if !LIB
using System.Windows.Forms;
using MissionPlanner.CustomGcs;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    public partial class FlightData
    {
        const string BatteryTabName = "tabCustomBattery";
        RemainingFlight _remainingFlight;

        void InitDataBundle2()
        {
            var commands = new FlightPanelCommands();
            var map = gMapControl1;
            var battery = AddBatteryTab(commands);
            ActionsPanel.Attach(this, map, _altProfile, commands);
            LimitsPanel.Attach(this, map, _altProfile, battery, commands);
            _remainingFlight = new RemainingFlight(_altProfile.Data); // E14: shown in the Compass window
        }

        /// <summary>E13: "Battery" tab right after Messages in the lower-left tab control.</summary>
        BatteryPanel AddBatteryTab(FlightPanelCommands commands)
        {
            var battery = new BatteryPanel(commands);
            var page = new TabPage("Battery") { Name = BatteryTabName, UseVisualStyleBackColor = false };
            page.Controls.Add(battery);
            StyleLock.Lock(page, FloatingPanel.BodyBack, System.Drawing.Color.White);

            // TabListOriginal is the master list MP rebuilds the tabs from (Customize / saved order)
            var original = TabListOriginal.IndexOf(tabPagemessages);
            TabListOriginal.Insert(original < 0 ? TabListOriginal.Count : original + 1, page);
            var shown = tabControlactions.TabPages.IndexOf(tabPagemessages);
            if (shown < 0) tabControlactions.TabPages.Add(page);
            else tabControlactions.TabPages.Insert(shown + 1, page);

            // a saved tab list (from Customize) predates this tab: add it once after Messages; after
            // that the user's own choice in Customize wins
            var tabs = Settings.Instance["tabcontrolactions"];
            if (!string.IsNullOrEmpty(tabs) && !Settings.Instance.GetBoolean("Custom_BatteryTab_Added", false))
            {
                var key = tabPagemessages.Name + ";";
                if (!tabs.Contains(BatteryTabName + ";"))
                    tabs = tabs.Contains(key) ? tabs.Replace(key, key + BatteryTabName + ";") : tabs + BatteryTabName + ";";
                Settings.Instance["tabcontrolactions"] = tabs;
            }
            Settings.Instance["Custom_BatteryTab_Added"] = "True";
            return battery;
        }
    }
}
#endif
