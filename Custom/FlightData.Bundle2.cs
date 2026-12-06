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
            // the battery bar covers the bottom of the map: keep the Alt Profile above it
            _altProfile.BottomReserve = battery.Height;
            ActionsPanel.Attach(this, map, _altProfile, commands);
            LimitsPanel.Attach(this, map, _altProfile, battery, commands);
            RemainingFlight.Attach(map, _altProfile.Data);
        }
    }
}
#endif
