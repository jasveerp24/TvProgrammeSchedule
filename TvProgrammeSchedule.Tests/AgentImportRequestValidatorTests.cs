using System.Collections.Generic;
using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class AgentImportRequestValidatorTests
{
    private static AgentImportRequest validBoth()
    {
        return new AgentImportRequest
        {
            contentType = "both",
            yearFrom = 2018,
            yearTo = 2020,
            movieGenreIds = new List<int> { 35 },
            seriesGenreIds = new List<int> { 18 },
            movieCount = 50,
            seriesCount = 5,
            episodesPerSeries = 6,
            description = "highly rated, English only"
        };
    }

    [TestMethod]
    public void acceptsValidRequests()
    {
        Assert.IsNull(AgentImportRequestValidator.validate(validBoth()));

        AgentImportRequest moviesOnly = validBoth();
        moviesOnly.contentType = "movie";
        moviesOnly.seriesCount = 0;
        Assert.IsNull(AgentImportRequestValidator.validate(moviesOnly));

        AgentImportRequest seriesOnly = validBoth();
        seriesOnly.contentType = "tv";
        seriesOnly.movieCount = 0;
        seriesOnly.seriesCount = 25;
        seriesOnly.episodesPerSeries = 12;   // 25 x 12 = 300, exactly the limit
        Assert.IsNull(AgentImportRequestValidator.validate(seriesOnly));
    }

    [TestMethod]
    public void rejectsInvalidYears()
    {
        AgentImportRequest request = validBoth();
        request.yearFrom = 2021;
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.yearFrom = 2009;
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.yearTo = DateTime.Today.Year + 1;
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));
    }

    [TestMethod]
    public void rejectsCountsOutsideTheLimits()
    {
        AgentImportRequest request = validBoth();
        request.movieCount = 201;
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.movieCount = 0;   // Both needs at least one movie
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.seriesCount = 30;
        request.episodesPerSeries = 12;   // 360 episodes
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.episodesPerSeries = 13;
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));
    }

    [TestMethod]
    public void rejectsCountsForATypeThatIsNotSelected()
    {
        AgentImportRequest request = validBoth();
        request.contentType = "movie";   // seriesCount is still 5
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));
    }

    [TestMethod]
    public void rejectsUnknownTypeNegativeGenreAndLongDescription()
    {
        AgentImportRequest request = validBoth();
        request.contentType = "films";
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.movieGenreIds = new List<int> { -1 };
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.seriesGenreIds = new List<int> { 18, 18 };
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.movieGenreIds = new List<int> { 35, 18, 16 };
        Assert.IsNull(AgentImportRequestValidator.validate(request));

        request = validBoth();
        request.description = new string('a', 301);
        Assert.IsNotNull(AgentImportRequestValidator.validate(request));
    }
}