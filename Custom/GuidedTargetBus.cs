using System;

namespace MissionPlanner.CustomGcs
{
    /// <summary>
    /// Raised whenever a custom feature sends a new GUIDED destination (E8 Actions, E11 Land Here, ...),
    /// so features that own a pending GUIDED target can cancel themselves.
    /// </summary>
    public static class GuidedTargetBus
    {
        public static event Action<object> TargetChanged;

        public static void Notify(object source)
        {
            TargetChanged?.Invoke(source);
        }
    }
}
