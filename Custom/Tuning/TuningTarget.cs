#if !LIB
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace MissionPlanner.CustomGcs
{
    internal sealed class TuningTarget
    {
        readonly MAVLinkInterface _port;

        TuningTarget(MAVLinkInterface port)
        {
            _port = port;
            Vehicle = port.MAV;
        }

        public MAVState Vehicle { get; }

        public static bool Connected => MainV2.comPort?.BaseStream?.IsOpen == true;

        public static TuningTarget Capture() => Connected ? new TuningTarget(MainV2.comPort) : null;

        public bool CanWrite => Connected && ReferenceEquals(_port, MainV2.comPort) &&
                                ReferenceEquals(Vehicle, _port.MAV) && !Vehicle.cs.armed;

        public bool Has(string name) => Vehicle.param.ContainsKey(name);

        public double Value(string name) => Vehicle.param[name].Value;

        public async Task WriteAsync(IEnumerable<KeyValuePair<string, double>> changes)
        {
            var applied = new List<string>();
            foreach (var change in changes)
            {
                try
                {
                    if (!CanWrite)
                        throw new InvalidOperationException("FC 연결, 선택 기체 및 시동 해제 상태를 확인하세요.");
                    if (!await _port.setParamAsync(Vehicle.sysid, Vehicle.compid, change.Key, change.Value) ||
                        (float)Value(change.Key) != (float)change.Value)
                        throw new InvalidOperationException("FC 응답에서 요청한 값을 확인하지 못했습니다.");
                    applied.Add(change.Key);
                }
                catch (Exception ex)
                {
                    var written = applied.Count == 0 ? "없음" : string.Join(", ", applied);
                    throw new InvalidOperationException(
                        $"{change.Key} 쓰기 중단. 적용 확인된 항목: {written}. 값을 다시 읽어 확인하세요.\n{ex.Message}", ex);
                }
            }
        }

        public static string Describe(IEnumerable<KeyValuePair<string, double>> changes) =>
            string.Join("\n", changes.Select(
                pair => $"{pair.Key} = {((float)pair.Value).ToString("G8", CultureInfo.InvariantCulture)}"));
    }
}
#endif
