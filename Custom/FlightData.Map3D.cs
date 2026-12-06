#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using MissionPlanner.ArduPilot;
using MissionPlanner.CustomGcs;
using MissionPlanner.Utilities;

namespace MissionPlanner.GCSViews
{
    public partial class FlightData
    {
        MAVState _map3DMissionVehicle;
        MAVLink.mavlink_mission_item_int_t[] _map3DMissionItems;
        PointLatLngAlt _map3DMissionHome;
        double _map3DMissionAltUnits;
        IEnumerable<PointLatLngAlt> _map3DMissionPoints = Array.Empty<PointLatLngAlt>();

        void InitMap3D()
        {
            var panel = splitContainer1.Panel2;
            _ = new Map3DHost(panel, gMapControl1, ReadMap3DMission, TRK_zoom, () =>
            {
                var cs = MainV2.comPort.MAV.cs;
                var show = (_chkInfoBox?.Checked ?? false) && LinkOpen && (cs.lat != 0 || cs.lng != 0);
                return new
                {
                    show, lines = show ? _infoBox?.Lines : null,
                    x = panel.ClientSize.Width - 55, y = gMapControl1.Top + 30
                };
            }, show =>
            {
                if (_chkInfoBox != null) _chkInfoBox.Checked = show;
            });
        }

        IEnumerable<PointLatLngAlt> ReadMap3DMission()
        {
            var mav = MainV2.comPort.MAV;
            var wps = mav.wps.OrderBy(wp => wp.Key).Select(wp => wp.Value).ToArray();
            var position = mav.cs.HomeLocation;
            if (position.Lat == 0 && position.Lng == 0) position = mav.cs.PlannedHomeLocation;
            var units = CurrentState.multiplieralt == 0 ? 1 : CurrentState.multiplieralt;
            var home = new PointLatLngAlt(position.Lat, position.Lng, position.Alt / units, "H");
            if (ReferenceEquals(mav, _map3DMissionVehicle) && _map3DMissionAltUnits == units &&
                _map3DMissionHome.Lat == home.Lat && _map3DMissionHome.Lng == home.Lng &&
                _map3DMissionHome.Alt == home.Alt && _map3DMissionItems.SequenceEqual(wps))
                return _map3DMissionPoints;

            var mission = new WPOverlay();
            using (mission.overlay)
            {
                if (wps.Length > 0)
                    mission.CreateOverlay(home, wps.Skip(1).Select(item => (Locationwp)item).ToList(), 0, 0, units);
            }
            _map3DMissionVehicle = mav;
            _map3DMissionItems = wps;
            _map3DMissionHome = home;
            _map3DMissionAltUnits = units;
            return _map3DMissionPoints = mission.pointlist;
        }
    }
}
#endif
