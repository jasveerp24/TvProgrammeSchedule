using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class agentImportRequestValidatorTests
{
    private static agentImportRequest validBoth()
    {
        return new agentImportRequest
        {
            contentType = "both",
            yearFrom = 2018,
            yearTo = 2020,
            movieGenreId = 35,
            seriesGenreId = 18,
            movieCount = 50,
            seriesCount = 5,
            episodesPerSeries = 6,
            description = "highly rated, English only"
        };
    }

    [TestMethod]
    public void acceptsValidRequests()
    {
        Assert.IsNull(agentImportRequestValidator.validate(validBoth()));

        agentImportRequest moviesOnly = validBoth();
        moviesOnly.contentType = "movie";
        moviesOnly.seriesCount = 0;
        Assert.IsNull(agentImportRequestValidator.validate(moviesOnly));

        agentImportRequest seriesOnly = validBoth();
        seriesOnly.contentType = "tv";
        seriesOnly.movieCount = 0;
        seriesOnly.seriesCount = 25;
        seriesOnly.episodesPerSeries = 12;   // 25 x 12 = 300, exactly the limit
        Assert.IsNull(agentImportRequestValidator.validate(seriesOnly));
    }

    [TestMethod]
    public void rejectsInvalidYears()
    {
        agentImportRequest request = validBoth();
        request.yearFrom = 2021;
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.yearFrom = 2014;
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.yearTo = DateTime.Today.Year + 1;
        Assert.IsNotNull(agentImportRequestValidator.validate(request));
    }

    [TestMethod]
    public void rejectsCountsOutsideTheLimits()
    {
        agentImportRequest request = validBoth();
        request.movieCount = 201;
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.movieCount = 0;   // Both needs at least one movie
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.seriesCount = 30;
        request.episodesPerSeries = 12;   // 360 episodes
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.episodesPerSeries = 13;
        Assert.IsNotNull(agentImportRequestValidator.validate(request));
    }

    [TestMethod]
    public void rejectsCountsForATypeThatIsNotSelected()
    {
        agentImportRequest request = validBoth();
        request.contentType = "movie";   // seriesCount is still 5
        Assert.IsNotNull(agentImportRequestValidator.validate(request));
    }

    [TestMethod]
    public void rejectsUnknownTypeNegativeGenreAndLongDescription()
    {
        agentImportRequest request = validBoth();
        request.contentType = "films";
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.movieGenreId = -1;
        Assert.IsNotNull(agentImportRequestValidator.validate(request));

        request = validBoth();
        request.description = new string('a', 301);
        Assert.IsNotNull(agentImportRequestValidator.validate(request));
    }
}