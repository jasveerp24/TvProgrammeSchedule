using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class UserFacingErrorsTests
{
    [TestMethod]
    public void RawDatabaseMessagesAreReplacedWithGenericMessage()
    {
        var databaseError = new DbUpdateException(
            "SQL text that must never be shown", new InvalidOperationException("provider detail"));

        Assert.AreEqual(
            UserFacingErrors.DatabaseErrorMessage,
            UserFacingErrors.GetMessage(databaseError));
    }

    [TestMethod]
    public void WrappedDatabaseMessagesAreReplacedWithGenericMessage()
    {
        var databaseError = new DbUpdateException(
            "SQL text that must never be shown", new InvalidOperationException("provider detail"));
        var wrapped = new InvalidOperationException("outer exception", databaseError);

        Assert.AreEqual(
            UserFacingErrors.DatabaseErrorMessage,
            UserFacingErrors.GetMessage(wrapped));
    }

    [TestMethod]
    public void TrustedServiceMessageCanBeShownWhileKeepingDatabaseErrorForDiagnostics()
    {
        var databaseError = new DbUpdateException(
            "SQL text that must never be shown", new InvalidOperationException("provider detail"));
        var friendly = UserFacingErrors.CreateException(
            "Another genre already uses that name. Refresh and try again.", databaseError);

        Assert.AreEqual(typeof(ArgumentException), friendly.GetType());
        Assert.AreEqual(friendly.Message, UserFacingErrors.GetMessage(friendly));
    }

    [TestMethod]
    public void ValidationMessagesRemainVisible()
    {
        var validation = new ArgumentException("Genre name cannot be empty.");

        Assert.AreEqual(validation.Message, UserFacingErrors.GetMessage(validation));
    }
}
