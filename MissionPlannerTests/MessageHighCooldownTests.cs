using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.CustomGcs;

namespace MissionPlanner.Tests
{
    [TestClass]
    public class MessageHighCooldownTests
    {
        [TestMethod]
        public void SameMessageIsSuppressedWithinThirtySeconds()
        {
            long tick = 0;
            var cooldown = new MessageHighCooldown(() => tick);
            Assert.IsFalse(cooldown.ShouldSuppress("EKF variance"));
            tick = 29 * Stopwatch.Frequency;
            Assert.IsTrue(cooldown.ShouldSuppress("EKF variance"));
        }

        [TestMethod]
        public void DifferentMessagesHaveIndependentCooldowns()
        {
            long tick = 0;
            var cooldown = new MessageHighCooldown(() => tick);
            Assert.IsFalse(cooldown.ShouldSuppress("EKF variance"));
            tick = 15 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress("Compass variance"));
            Assert.IsTrue(cooldown.ShouldSuppress("EKF variance"));
            tick = 30 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress("EKF variance"));
            Assert.IsTrue(cooldown.ShouldSuppress("Compass variance"));
        }

        [TestMethod]
        public void SuppressedRepeatsDoNotExtendTheCooldown()
        {
            long tick = 0;
            var cooldown = new MessageHighCooldown(() => tick);
            Assert.IsFalse(cooldown.ShouldSuppress("Low battery"));
            tick = 29 * Stopwatch.Frequency;
            Assert.IsTrue(cooldown.ShouldSuppress("Low battery"));
            tick = 30 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress("Low battery"));
        }
    }
}
