namespace MissionPlanner
{
    using System;

    /// <summary>Optional filter for high-priority messages originating in the ground station.</summary>
    public static class MessageHighFilter
    {
        public static Func<CurrentState, string, bool> Suppress { get; set; }
    }
}
