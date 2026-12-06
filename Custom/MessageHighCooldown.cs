#if !LIB
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MissionPlanner.CustomGcs
{
    public sealed class MessageHighCooldown
    {
        static readonly ConditionalWeakTable<CurrentState, MessageHighCooldown> Vehicles =
            new ConditionalWeakTable<CurrentState, MessageHighCooldown>();
        static readonly long CooldownTicks = 30 * Stopwatch.Frequency;
        static readonly string[] SafetyTerms =
        {
            "failsafe", "fail safe", "fail-safe", "battery", "batt ", "crash", "ekf", "terrain",
            "fence", "gps", "Land Here", "Script 재시작", "배터리"
        };
        readonly Func<long> _timestamp;
        readonly Queue<KeyValuePair<string, long>> _recent = new Queue<KeyValuePair<string, long>>();
        readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);

        /// <param name="timestamp">Monotonic time in Stopwatch ticks.</param>
        public MessageHighCooldown(Func<long> timestamp)
        {
            _timestamp = timestamp ?? throw new ArgumentNullException(nameof(timestamp));
        }

        internal static void Register() => MessageHighFilter.Suppress = (vehicle, message) =>
            Vehicles.GetValue(vehicle, _ => new MessageHighCooldown(Stopwatch.GetTimestamp)).ShouldSuppress(message);

        public bool ShouldSuppress(string message)
        {
            if (string.IsNullOrEmpty(message) ||
                SafetyTerms.Any(term => message.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            lock (_recent)
            {
                long now = _timestamp();
                while (_recent.Count > 0 && now - _recent.Peek().Value >= CooldownTicks)
                    _seen.Remove(_recent.Dequeue().Key);

                if (!_seen.Add(message)) return true;
                _recent.Enqueue(new KeyValuePair<string, long>(message, now));
                return false;
            }
        }
    }
}
#endif
