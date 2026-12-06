using System.Globalization;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// Display units chosen in CONFIG &gt; Planner (Distance/Speed/Altitude Units). MainV2 keeps
    /// <see cref="CurrentState"/>'s static multipliers and unit names up to date, so reading them on
    /// every refresh follows a settings change without a restart. Inputs here are SI (m, m/s).
    /// </summary>
    internal static class DisplayUnits
    {
        const double MetresPerMile = 1609.344;

        static string Or(string unit, string fallback) => string.IsNullOrEmpty(unit) ? fallback : unit;

        public static string Distance => Or(CurrentState.DistanceUnit, "m");
        public static string Speed => Or(CurrentState.SpeedUnit, "m/s");
        public static string Altitude => Or(CurrentState.AltUnit, "m");

        public static double DistanceFromMetres(double metres) => metres * CurrentState.multiplierdist;

        /// <summary>Feet users get miles for long distances, everyone else km.</summary>
        static bool Imperial => Distance == "ft";

        public static string LongDistanceUnit => Imperial ? "mi" : "km";

        public static double LongDistanceFromMetres(double metres) => Imperial ? metres / MetresPerMile : metres / 1000;

        /// <summary>Short distances in the distance unit, from 1 km (1 mi) up in km (mi).</summary>
        public static string FormatDistance(double metres)
        {
            var ci = CultureInfo.InvariantCulture;
            if (metres >= (Imperial ? MetresPerMile : 1000))
                return LongDistanceFromMetres(metres).ToString("0.00", ci) + " " + LongDistanceUnit;
            return DistanceFromMetres(metres).ToString("0", ci) + " " + Distance;
        }
    }
}
