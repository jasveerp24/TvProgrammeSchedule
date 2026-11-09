using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class AuthenticationServiceTests
    {
        [TestMethod]
        public void ViewerCannotManageUsers()
        {
            var viewer = new SessionContext("demo.viewer", "Demo Viewer", UserRole.Viewer);
            Assert.IsFalse(Permissions.CanManageUsers(viewer));
        }
        [TestMethod]
        public void SigningOutRemovesAccess()
        {
            var user = new SessionContext("demo.admin", "Admin", UserRole.Admin);
            user.SignOut();
            Assert.IsFalse(Permissions.CanView(user));
        }
    }
}
