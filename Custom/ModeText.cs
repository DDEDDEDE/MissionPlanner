using System;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// E12: flight-mode text shown by the custom GCS. A VTOL (Q_ENABLE &gt; 0) in Guided is shown as
    /// <c>Guided(Q:0)</c> / <c>Guided(Q:1)</c> from Q_GUIDED_MODE (0 = VTOL approach, 1 = fixed-wing approach).
    /// Display only: <c>cs.mode</c> itself is never changed.
    /// </summary>
    public static class ModeText
    {
        public static string For(string mode)
        {
            if (string.IsNullOrEmpty(mode) || !string.Equals(mode, "Guided", StringComparison.OrdinalIgnoreCase))
                return mode;
            try
            {
                var p = MainV2.comPort?.MAV?.param;
                if (p == null || !p.ContainsKey("Q_ENABLE") || p["Q_ENABLE"].Value <= 0 || !p.ContainsKey("Q_GUIDED_MODE"))
                    return mode;
                return mode + "(Q:" + (int)p["Q_GUIDED_MODE"].Value + ")";
            }
            catch
            {
                return mode;
            }
        }
    }
}
