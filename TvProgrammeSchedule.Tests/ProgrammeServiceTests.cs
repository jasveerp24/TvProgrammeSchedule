using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core;
using TvProgrammeSchedule.Core.Data;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class ProgrammeServiceTests
    {
        [TestMethod]
        public void ViewerCanSearchDemoProgrammes()
        {
            var user = new SessionContext("demo.viewer", "Demo Viewer", UserRole.Viewer);
            Assert.IsTrue(new DemoDataStore().GetProgrammes(user).Count > 0);
        }
    }
}
