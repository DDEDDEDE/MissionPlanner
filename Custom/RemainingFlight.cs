#if !LIB
using System;
using System.Drawing;
using System.Windows.Forms;
using MissionPlanner.CustomGcs.AltProfile;

namespace MissionPlanner.CustomGcs
{
    internal sealed class RemainingFlight : Label
    {
        readonly AltProfileData _data;
        MAVState _vehicle;
        double _distanceAtConnect;
        double _usedAtConnect;
        double _timeAtConnect;
        double _previousDistance;

        internal static void Attach(Control map, AltProfileData data)
        {
            var label = new RemainingFlight(data);
            var host = map.Parent;
            host.Controls.Add(label);
            void Position()
            {
                label.Location = new Point(Math.Max(map.Left, map.Right - label.Width - 12), map.Top + 6);
                label.BringToFront();
            }
            label.SizeChanged += (s, e) => Position();
            map.SizeChanged += (s, e) => Position();
            host.Resize += (s, e) => Position();
            Position();
        }

        RemainingFlight(AltProfileData data)
        {
            _data = data;
            AutoSize = true;
            Padding = new Padding(5, 3, 5, 3);
            StyleLock.Lock(this, FloatingPanel.BodyBack, Color.White);
            FlightPanelCommands.Tick(this, RefreshEstimate);
        }

        void RefreshEstimate()
        {
            var vehicle = FlightPanelCommands.Connected?.MAV;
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
            if (state == null)
            {
                Visible = false;
                return;
            }
            var used = state.battery_usedmah - _usedAtConnect;
            var flightTime = state.timeInAir - _timeAtConnect;
            var remaining = Estimate(BatteryPanel.Value(vehicle, "BATT_CAPACITY"), state.battery_usedmah,
                state.battery_remaining, used, distance - _distanceAtConnect, flightTime);
            var home = state.HomeLocation;
            string homeDistance = home == null || (home.Lat == 0 && home.Lng == 0) ? "—" :
                (state.DistToHome / CurrentState.multiplierdist / 1000).ToString("0.0");
            Text = $"Left {Format(remaining.km)} km · {Format(remaining.minutes)} min   Home {homeDistance} km";
            Visible = true;
        }

        static string Format(double? value) => value?.ToString("0.0") ?? "—";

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
