#if !LIB
using MissionPlanner.GCSViews;

namespace MissionPlanner.CustomGcs
{
    public static class MissionAltitude
    {
        /// <summary>Stage a uniform altitude shift in metres on the active PLAN mission.</summary>
        public static int MissionAltShift(int metres) => MissionAltShift(MainV2.instance?.FlightPlanner, metres);

        internal static int MissionAltShift(FlightPlanner planner, int metres) =>
            planner?.ShiftMissionAltitude(metres) ?? 0;
    }
}
#endif
