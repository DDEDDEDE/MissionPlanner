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
            Assert.IsFalse(cooldown.ShouldSuppress("Bad AHRS"));
            tick = 29 * Stopwatch.Frequency;
            Assert.IsTrue(cooldown.ShouldSuppress("Bad AHRS"));
        }

        [TestMethod]
        public void DifferentMessagesHaveIndependentCooldowns()
        {
            long tick = 0;
            var cooldown = new MessageHighCooldown(() => tick);
            Assert.IsFalse(cooldown.ShouldSuppress("Bad AHRS"));
            tick = 15 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress("Compass variance"));
            Assert.IsTrue(cooldown.ShouldSuppress("Bad AHRS"));
            tick = 30 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress("Bad AHRS"));
            Assert.IsTrue(cooldown.ShouldSuppress("Compass variance"));
        }

        [TestMethod]
        public void SuppressedRepeatsDoNotExtendTheCooldown()
        {
            long tick = 0;
            var cooldown = new MessageHighCooldown(() => tick);
            Assert.IsFalse(cooldown.ShouldSuppress("PreArm: Waiting for sensors"));
            tick = 29 * Stopwatch.Frequency;
            Assert.IsTrue(cooldown.ShouldSuppress("PreArm: Waiting for sensors"));
            tick = 30 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress("PreArm: Waiting for sensors"));
        }

        [DataTestMethod]
        [DataRow("Battery failsafe")]
        [DataRow("BATT WARN threshold invalid")]
        [DataRow("Crash detected")]
        [DataRow("EKF variance")]
        [DataRow("Terrain data missing")]
        [DataRow("Fence breach")]
        [DataRow("GPS unhealthy")]
        [DataRow("Land Here cancelled")]
        [DataRow("Script 재시작 실패")]
        public void SafetyWarningsBypassCooldown(string message)
        {
            long tick = 0;
            var cooldown = new MessageHighCooldown(() => tick);
            Assert.IsFalse(cooldown.ShouldSuppress(message));
            tick = 20 * Stopwatch.Frequency;
            Assert.IsFalse(cooldown.ShouldSuppress(message));
        }
    }
}
