using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class AuthenticationIntegrationTests
{
    private sealed class TestRepository : IUserRepository
    {
        public User Account { get; }
        public TestRepository(UserRole role)
        {
            Account = new User(1, "preetish", PasswordHasher.HashPassword("Test-only password"), role);
        }
        public User? GetByUsername(string username)
        {
            if (username == Account.Username)
            {
                return Account;
            }
            else
            {
                return null;
            }
        }
    }

    private static AuthenticationService SignIn(UserRole role)
    {
        var authentication = new AuthenticationService(new TestRepository(role));
        Assert.IsTrue(authentication.Login(" preetish ", "Test-only password"));
        return authentication;
    }

    [TestMethod]
    public void UserRoleValuesMatchDatabase()
    {
        Assert.AreEqual(0, (int)UserRole.Viewer);
        Assert.AreEqual(1, (int)UserRole.Scheduler);
        Assert.AreEqual(2, (int)UserRole.Admin);
    }

    [DataTestMethod]
    [DataRow(UserRole.Viewer, false, false)]
    [DataRow(UserRole.Scheduler, true, false)]
    [DataRow(UserRole.Admin, true, true)]
    public void AuthenticatedRoleDeterminesPermissions(UserRole role, bool manageProgramme, bool manageUsers)
    {
        var authentication = SignIn(role);
        Assert.IsTrue(Permissions.CanView(authentication));
        Assert.AreEqual(manageProgramme, Permissions.CanManageProgrammes(authentication));
        Assert.AreEqual(manageProgramme, Permissions.CanManageSchedule(authentication));
        Assert.AreEqual(manageUsers, Permissions.CanManageChannels(authentication));
        Assert.AreEqual(manageUsers, Permissions.CanManageUsers(authentication));
    }

    [TestMethod]
    public void LogoutRemovesEveryPermission()
    {
        var authentication = SignIn(UserRole.Admin);

        authentication.Logout();

        Assert.IsNull(authentication.CurrentUser);
        Assert.IsFalse(Permissions.CanView(authentication));
        Assert.IsFalse(Permissions.CanManageSchedule(authentication));
        Assert.IsFalse(Permissions.CanManageProgrammes(authentication));
        Assert.IsFalse(Permissions.CanManageChannels(authentication));
        Assert.IsFalse(Permissions.CanManageUsers(authentication));

        bool accessDenied = false;

        try
        {
            Permissions.Require(
                Permissions.CanView(authentication));
        }
        catch (UnauthorizedAccessException)
        {
            accessDenied = true;
        }

        Assert.IsTrue(
            accessDenied,
            "Dashboard access must be denied after logout.");
    }

    [TestMethod]
    public void FailedLoginClearsPreviousAuthentication()
    {
        var authentication = SignIn(UserRole.Admin);
        Assert.IsFalse(authentication.Login("preetish", "wrong password"));
        Assert.IsNull(authentication.CurrentUser);
        Assert.IsFalse(authentication.Login("unknown", "Test-only password"));
        Assert.IsFalse(authentication.Login(" ", "Test-only password"));
    }

    [TestMethod]
    public void PasswordHashUsesSaltAndRejectsInvalidValues()
    {
        string first = PasswordHasher.HashPassword("Test-only password");
        string second = PasswordHasher.HashPassword("Test-only password");
        Assert.AreNotEqual(first, second);
        Assert.IsTrue(PasswordHasher.VerifyPassword("Test-only password", first));
        Assert.IsFalse(PasswordHasher.VerifyPassword("wrong", first));
        Assert.IsFalse(PasswordHasher.VerifyPassword("Test-only password", "malformed"));
    }
}
