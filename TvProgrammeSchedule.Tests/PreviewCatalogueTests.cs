using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Preview;
using TvProgrammeSchedule.Core.Preview.Data;
using TvProgrammeSchedule.Core.Preview.Models;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class PreviewCatalogueTests
{
    [TestMethod]
    public void SignedInUserLoadsOwnPreviewProfile()
    {
        SessionContext session = new SessionContext("realViewer", "realViewer", UserRole.Viewer);
        DemoDataStore previewData = new DemoDataStore(session.Username, session.Role);

        User profile = previewData.GetMyProfile(session);

        Assert.AreEqual("realViewer", profile.Username);
        Assert.AreEqual(UserRole.Viewer, profile.Role);
    }

    [TestMethod]
    public void ViewerCannotChangeProgrammeCatalogue()
    {
        SessionContext session = new SessionContext("viewer", "viewer", UserRole.Viewer);
        DemoDataStore previewData = new DemoDataStore(session.Username, session.Role);
        bool denied = false;

        try
        {
            previewData.SaveProgramme(session, new Programme
            {
                Title = "Unauthorised programme",
                Genre = "News",
                DurationMinutes = 30
            });
        }
        catch (UnauthorizedAccessException)
        {
            denied = true;
        }

        Assert.IsTrue(denied);
    }

    [TestMethod]
    public void UpdatingPreviewProfileDoesNotChangeUsernameOrRole()
    {
        SessionContext session = new SessionContext("signedInAdmin", "signedInAdmin", UserRole.Admin);
        DemoDataStore previewData = new DemoDataStore(session.Username, session.Role);
        previewData.UpdateMyProfile(session, "Preferred Display Name", "sample@example.com");

        User profile = previewData.GetMyProfile(session);

        Assert.AreEqual("signedInAdmin", profile.Username);
        Assert.AreEqual(UserRole.Admin, profile.Role);
        Assert.AreEqual("Preferred Display Name", profile.DisplayName);
        Assert.AreEqual("sample@example.com", profile.Email);
    }

    [TestMethod]
    public void LoggingOutRejectsPreviewDataAccess()
    {
        SessionContext session = new SessionContext("testAccount", "testAccount", UserRole.Admin);
        DemoDataStore previewData = new DemoDataStore(session.Username, session.Role);
        session.SignOut();
        bool denied = false;

        try
        {
            previewData.GetChannels(session);
        }
        catch (UnauthorizedAccessException)
        {
            denied = true;
        }

        Assert.IsTrue(denied);
    }
}
