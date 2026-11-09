using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core;
using TvProgrammeSchedule.Core.Data;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class ScheduleServiceTests
    {
        [TestMethod]
        public void DemoHasScheduledBroadcasts()
        {
            var user = new SessionContext("demo.viewer", "Demo Viewer", UserRole.Viewer);
            Assert.IsTrue(new DemoDataStore().GetSchedules(user).Count > 0);
        }
    }
}
