using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core;
using TvProgrammeSchedule.Core.Data;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class ChannelServiceTests
    {
        [TestMethod]
        public void ViewerCannotModifyChannels()
        {
            var user = new SessionContext("demo.viewer", "Demo Viewer", UserRole.Viewer);
            Assert.ThrowsException<System.UnauthorizedAccessException>(() =>
                new DemoDataStore().DeleteChannel(user, 1));
        }
    }
}
