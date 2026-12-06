#if !LIB
using MissionPlanner.CustomGcs;

namespace MissionPlanner.GCSViews
{
    public partial class FlightData
    {
        void InitDataBundle2()
        {
            var commands = new FlightPanelCommands();
            var map = gMapControl1;
            var battery = BatteryPanel.Attach(map, commands);
            ActionsPanel.Attach(this, map, _altProfile, commands);
            LimitsPanel.Attach(this, map, _altProfile, battery, commands);
            RemainingFlight.Attach(map, _altProfile.Data);
        }
    }
}
#endif
