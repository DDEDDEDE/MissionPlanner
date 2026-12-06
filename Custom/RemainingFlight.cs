#if !LIB
using System;
using MissionPlanner.CustomGcs.AltProfile;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E14: remaining range and time from the battery used since this vehicle was first seen.
    /// No control of its own: the Compass window (E7) shows it under the home distance.
    /// </summary>
    internal sealed class RemainingFlight
    {
        readonly AltProfileData _data;
        MAVState _vehicle;
        double _distanceAtConnect;
        double _usedAtConnect;
        double _timeAtConnect;
        double _previousDistance;

        internal RemainingFlight(AltProfileData data)
        {
            _data = data;
        }

        /// <summary>Call on every refresh, also while nothing shows it, so the baseline keeps up.
        /// Returns remaining metres and minutes (null = not known yet).</summary>
        internal (double? metres, double? minutes) Sample(MAVState vehicle)
        {
            var state = vehicle?.cs;
            double distance = _data.DistTraveledM;
            if (!ReferenceEquals(vehicle, _vehicle) || distance < _previousDistance ||
                (state != null && (state.battery_usedmah < _usedAtConnect || state.timeInAir < _timeAtConnect)))
            {
                _vehicle = vehicle;
                _distanceAtConnect = distance;
                _usedAtConnect = state?.battery_usedmah ?? 0;
                _timeAtConnect = state?.timeInAir ?? 0;
            }
            _previousDistance = distance;
            if (state == null) return (null, null);
            var remaining = Estimate(BatteryPanel.Value(vehicle, "BATT_CAPACITY"), state.battery_usedmah,
                state.battery_remaining, state.battery_usedmah - _usedAtConnect, distance - _distanceAtConnect,
                state.timeInAir - _timeAtConnect);
            return (remaining.km * 1000, remaining.minutes);
        }

        /// <summary>"Left 12.3 km · 15.2 min" in the CONFIG &gt; Planner distance unit (km or mi).</summary>
        internal static string Text((double? metres, double? minutes) remaining) =>
            $"Left {Format(remaining.metres.HasValue ? DisplayUnits.LongDistanceFromMetres(remaining.metres.Value) : (double?)null)} " +
            $"{DisplayUnits.LongDistanceUnit} · {Format(remaining.minutes)} min";

        static string Format(double? value) => value?.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) ?? "—";

        internal static (double? km, double? minutes) Estimate(double capacity, double totalUsed, int percent,
            double sampledUsed, double metres, double seconds)
        {
            if (!(sampledUsed > 0) || !(totalUsed >= 0)) return (null, null);
            double remaining;
            if (capacity > 0) remaining = Math.Max(0, capacity - totalUsed);
            else if (percent >= 0 && percent < 100) remaining = totalUsed * percent / (100 - percent);
            else return (null, null);
            double? km = metres > 10 ? (double?)(remaining / (sampledUsed / (metres / 1000))) : null;
            double? minutes = seconds > 0 ? (double?)(remaining / (sampledUsed / (seconds / 60))) : null;
            return (km, minutes);
        }
    }
}
#endif
