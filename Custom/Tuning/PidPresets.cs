#if !LIB
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.CustomGcs
{
    internal static class PidPresets
    {
        static readonly JObject Table = ReadTable();

        internal static IEnumerable<int> Sizes => Table["rate"].Select(row => (int)row["prop"]);

        internal static Dictionary<string, double> Calculate(string prefix, double inches, double kg)
        {
            var rate = Nearest("rate", inches);
            var yaw = Nearest("yaw", inches);
            var angle = Nearest("angle", inches);
            var accel = Nearest("accel", inches);
            var gyro = Nearest("gyro", inches);
            var band = Table["weight"].Last(row => kg >= (double)row["from"]);
            double factor = Midpoint(band);
            var values = new Dictionary<string, double>
            {
                ["INS_GYRO_FILTER"] = Midpoint(gyro),
                [prefix + "ANG_RLL_P"] = Midpoint(angle),
                [prefix + "ANG_PIT_P"] = Midpoint(angle),
                [prefix + "ANG_YAW_P"] = (double)angle["yaw"],
                [prefix + "ACCEL_R_MAX"] = System.Math.Round((double)accel["rp"] * factor),
                [prefix + "ACCEL_P_MAX"] = System.Math.Round((double)accel["rp"] * factor),
                [prefix + "ACCEL_Y_MAX"] = System.Math.Round((double)accel["yaw"] * factor)
            };
            foreach (var axis in new[] { "RLL", "PIT", "YAW" })
            {
                var data = axis == "YAW" ? yaw : rate;
                foreach (var key in new[] { "p", "i", "d", "imax", "flte", "fltd" })
                {
                    if (data[key] != null)
                        values[prefix + "RAT_" + axis + "_" + key.ToUpperInvariant()] =
                            (double)data[key] * (key == "p" || key == "i" || key == "d" ? factor : 1);
                }
            }

            return values;
        }

        static JToken Nearest(string name, double prop) =>
            Table[name].OrderBy(row => System.Math.Abs((double)row["prop"] - prop)).First();

        static double Midpoint(JToken row) => ((double)row["min"] + (double)row["max"]) / 2;

        static JObject ReadTable()
        {
            using (var stream = typeof(PidPresets).Assembly.GetManifestResourceStream("MissionPlanner.CustomGcs.pid_table.json"))
            using (var reader = new StreamReader(stream))
                return JObject.Parse(reader.ReadToEnd());
        }
    }
}
#endif
