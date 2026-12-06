#if !LIB
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.CustomGcs
{
    internal sealed partial class Map3DHost
    {
        static double AltUnits => CurrentState.multiplieralt == 0 ? 1 : CurrentState.multiplieralt;
        static double Geoid => Settings.Instance.GetDouble("Map3DGeoid", 25);
        static bool Terrain => !string.IsNullOrWhiteSpace(Map3DView.IonToken);

        void SendVehicles()
        {
            var selected = MainV2.comPort.MAV;
            var ports = MainV2.Comports.ToArray().Concat(new[] { MainV2.comPort }).Distinct();
            var all = ports.Select((port, index) => new { Port = port, Index = index + 1 })
                .Where(v => v.Port.BaseStream.IsOpen || v.Port.logreadmode)
                .SelectMany(v => v.Port.MAVlist.ToArray()
                    .Where(m => m.cs.lat != 0 || m.cs.lng != 0)
                    .Select(m => new { v.Port, v.Index, Mav = m, Id = $"{m.sysid}-{m.compid}" }))
                .ToArray();
            var duplicates = all.GroupBy(v => v.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            var terrain = Terrain;
            var geoid = terrain ? Geoid : 0;
            _vehicles.Clear();
            string current = null;
            var list = all.Select(v =>
            {
                var mav = v.Mav;
                var cs = mav.cs;
                var id = duplicates.Contains(v.Id) ? $"{v.Id}@{v.Index}" : v.Id;
                _vehicles.Add(id, (v.Port, mav));
                var sel = ReferenceEquals(mav, selected);
                if (sel) current = id;
                return new
                {
                    id, name = duplicates.Contains(v.Id) ? $"#{mav.sysid}(P{v.Index})" : $"#{mav.sysid}",
                    port = v.Index, log = v.Port.logreadmode, sel, vkind = VehicleKind(mav),
                    lat = cs.lat, lng = cs.lng, homeLat = cs.HomeLocation.Lat, homeLng = cs.HomeLocation.Lng,
                    h = terrain ? cs.altasl / AltUnits + geoid : cs.alt / AltUnits, alt = cs.alt / AltUnits,
                    yaw = cs.yaw, pitch = cs.pitch, roll = cs.roll, mode = cs.mode, armed = cs.armed,
                    flown = cs.timeInAir > 0, wpno = (int)cs.wpno, navBrg = cs.nav_bearing,
                    tgtBrg = cs.target_bearing, gc = cs.groundcourse, gs = cs.groundspeed,
                    vz = cs.climbrate, vn = cs.vx, ve = cs.vy, vd = cs.vz, color = Colors[mav.sysid % Colors.Length]
                };
            }).ToArray();
            var json = Newtonsoft.Json.JsonConvert.SerializeObject(list);
            var ts = _clock.Elapsed.TotalMilliseconds;
            if (!_sent.TryGetValue("vehicles", out var previous) || previous != json || _tick % 20 == 1)
            {
                _view.SendJson(FormattableString.Invariant($"{{\"type\":\"vehicles\",\"ts\":{ts:0.###},\"list\":{json}}}"));
                _sent["vehicles"] = json;
            }
            SendChanged("follow", new { type = "follow", id = _follow ? current : null });
            var guided = selected.GuidedMode;
            if (current != null && (guided.x != 0 || guided.y != 0) &&
                string.Equals(selected.cs.mode, "Guided", StringComparison.OrdinalIgnoreCase))
            {
                var alt = RelativeAltitude(selected, guided.z, guided.frame);
                SendChanged("target", new
                {
                    type = "target", id = current, lat = guided.x / 1e7, lng = guided.y / 1e7,
                    alt, under = VehicleKind(selected) == "sub", text = $"Guided 목표 #{selected.sysid} {alt:0.0} m"
                });
            }
            else
                SendChanged("target", new { type = "targetClear" });
        }

        static double RelativeAltitude(MAVState mav, float alt, byte frame) =>
            frame == (byte)MAVLink.MAV_FRAME.GLOBAL || frame == (byte)MAVLink.MAV_FRAME.GLOBAL_INT
                ? alt - (mav.cs.altasl - mav.cs.alt) / AltUnits : alt;

        static string VehicleKind(MAVState mav)
        {
            var type = (int)mav.aptype;
            if (type >= 19 && type <= 25) return "vtol";
            switch (type)
            {
                case 1:
                    return mav.param.ContainsKey("Q_ENABLE") && (float)mav.param["Q_ENABLE"] > 0 ? "vtol" : "plane";
                case 10: return "rover";
                case 11: return "boat";
                case 12: return "sub";
                case 13: return "hexa";
                case 14: return "octa";
                default: return "quad";
            }
        }

        void SendMission()
        {
            var mission = _mission().Where(p => p != null && (p.Lat != 0 || p.Lng != 0)).ToArray();
            var homeAlt = mission.FirstOrDefault(p => p.Tag == "H")?.Alt ?? 0;
            var terrain = Terrain;
            var geoid = terrain ? Geoid : 0;
            var points = mission.Select(p => new
            {
                seq = p.Tag, lat = p.Lat, lng = p.Lng, h = terrain ? p.Alt + geoid : p.Alt - homeAlt,
                ground = terrain ? homeAlt + geoid : 0, dot = p.Tag2 == "dot"
            }).ToArray();
            var param = MainV2.comPort.MAV.param;
            var radius = param.ContainsKey("WPNAV_RADIUS") ? (float)param["WPNAV_RADIUS"] / 100.0 :
                param.ContainsKey("WP_RADIUS") ? (float)param["WP_RADIUS"] :
                Settings.Instance.GetDouble("TXT_WPRad") / Math.Max(0.001, CurrentState.multiplierdist);
            SendChanged("mission", new { type = "mission", points, wpRad = radius });
        }

        void SendZones()
        {
            var mav = MainV2.comPort.MAV;
            var home = mav.cs.HomeLocation;
            var bottom = Terrain ? home.Alt / AltUnits + Geoid : 0;
            var zones = new List<object>();
            var fence = mav.fencepoints.OrderBy(p => p.Key).Select(p => (Locationwp)p.Value).ToArray();
            var fenceTop = bottom + Parameter(mav, "FENCE_ALT_MAX", 120);
            for (var i = 0; i < fence.Length; i++)
            {
                var point = fence[i];
                var command = (MAVLink.MAV_CMD)point.id;
                var inclusion = command == MAVLink.MAV_CMD.FENCE_POLYGON_VERTEX_INCLUSION ||
                    command == MAVLink.MAV_CMD.FENCE_CIRCLE_INCLUSION;
                var kind = inclusion ? "fence-in" : "fence-out";
                if (command == MAVLink.MAV_CMD.FENCE_POLYGON_VERTEX_INCLUSION ||
                    command == MAVLink.MAV_CMD.FENCE_POLYGON_VERTEX_EXCLUSION)
                {
                    var count = (int)point.p1;
                    if (count < 3 || count > fence.Length - i) continue;
                    var vertices = fence.Skip(i).Take(count).ToArray();
                    if (vertices.Any(vertex => vertex.id != point.id)) continue;
                    zones.Add(new { kind, poly = vertices.Select(p => new[] { p.lng, p.lat }).ToArray(), bottom, top = fenceTop });
                    i += count - 1;
                }
                else if ((command == MAVLink.MAV_CMD.FENCE_CIRCLE_INCLUSION ||
                    command == MAVLink.MAV_CMD.FENCE_CIRCLE_EXCLUSION) && point.p1 > 0)
                {
                    zones.Add(new { kind, circle = new { point.lat, point.lng, r = point.p1 }, bottom, top = fenceTop });
                }
            }
            if (Parameter(mav, "FENCE_ENABLE", 0) > 0 && ((int)Parameter(mav, "FENCE_TYPE", 0) & 2) != 0 &&
                (home.Lat != 0 || home.Lng != 0))
                zones.Add(new { kind = "fence-in", circle = new { lat = home.Lat, lng = home.Lng, r = Parameter(mav, "FENCE_RADIUS", 300) }, bottom, top = fenceTop });

            if (_noFly != null)
            {
                var top = bottom + Settings.Instance.GetDouble("Map3DNoFlyHeight", 150);
                zones.AddRange(_noFly.Polygons.ToArray().Where(p => p.Points.Count >= 3).Take(500)
                    .Select(p => new { kind = "nofly", poly = p.Points.Select(pt => new[] { pt.Lng, pt.Lat }).ToArray(), bottom, top }));
            }
            SendChanged("zones", new { type = "zones", zones });
        }

        static double Parameter(MAVState mav, string name, double fallback) =>
            mav.param.ContainsKey(name) ? (float)mav.param[name] : fallback;

        void ShowPick(JObject message)
        {
            var lat = (double?)message["lat"] ?? double.NaN;
            var lng = (double?)message["lng"] ?? double.NaN;
            if (!(lat >= -90 && lat <= 90 && lng >= -180 && lng <= 180) || (lat == 0 && lng == 0)) return;
            var port = MainV2.comPort;
            var mav = port.MAV;
            var sysid = mav.sysid;
            var compid = mav.compid;
            var altitude = mav.GuidedMode.z != 0 ? RelativeAltitude(mav, mav.GuidedMode.z, mav.GuidedMode.frame) :
                mav.cs.armed && mav.cs.alt / AltUnits > 1 ? mav.cs.alt / AltUnits :
                Settings.Instance.GetDouble("guided_alt") / AltUnits;
            bool Current() => Active && ReferenceEquals(port, MainV2.comPort) && port.sysidcurrent == sysid &&
                port.compidcurrent == compid && ReferenceEquals(port.MAV, mav) && port.BaseStream.IsOpen &&
                !port.logreadmode && !port.giveComport;
            _pickMenu.Close();
            foreach (var item in _pickMenu.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
            _view.Send(new { type = "pick", lat, lng, alt = altitude, text = FormattableString.Invariant($"{lat:0.0000000}, {lng:0.0000000}") });
            _pickMenu.Items.Add("지도 중심 이동", null, (s, e) =>
                _view.Send(new { type = "flyTo", lat, lng, h = CameraHeight() }));
            var fly = _pickMenu.Items.Add("Fly to Here", null, (s, e) =>
            {
                var input = altitude.ToString("0.0", CultureInfo.CurrentCulture);
                if (!Current() || InputBox.Show("Fly to Here", $"FC #{sysid} · {lat:0.0000000}, {lng:0.0000000}\n상대 고도(m)를 입력하세요.",
                        ref input) != DialogResult.OK ||
                    !float.TryParse(input, NumberStyles.Float, CultureInfo.CurrentCulture, out var metres) ||
                    float.IsNaN(metres) || float.IsInfinity(metres) || metres == 0 || !Current()) return;
                if (MessageBox.Show(_host.FindForm(), $"FC #{sysid} · {compid}\n{lat:0.0000000}, {lng:0.0000000}\n상대 고도 {metres:0.0} m로 이동하겠습니까?",
                        "Fly to Here", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes ||
                    !Current()) return;
                GuidedTargetBus.Notify(this);
                if (!Current()) return;
                var target = new Locationwp { lat = lat, lng = lng, alt = metres, frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT };
                port.setGuidedModeWP(sysid, compid, target);
            });
            fly.Enabled = lat != 0 && lng != 0 && Current();
            int x = Math.Max(0, Math.Min((int?)message["x"] ?? 0, _view.ClientSize.Width - 1));
            int y = Math.Max(0, Math.Min((int?)message["y"] ?? 0, _view.ClientSize.Height - 1));
            _pickMenu.Show(_view, new Point(x, y));
        }
    }
}
#endif
