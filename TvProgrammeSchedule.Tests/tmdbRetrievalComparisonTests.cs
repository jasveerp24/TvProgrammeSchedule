using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class tmdbRetrievalComparisonTests
{
    [TestMethod]
    public void identicalPreviewsMatchExactly()
    {
        var result = tmdbRetrievalComparison.compare(createPreview(), createPreview());
        Assert.IsTrue(result.exactMatch);
        Assert.IsTrue(result.identitiesAndOrderMatch);
        Assert.AreEqual(0, result.voteDifferences.Count);
        Assert.AreEqual(0, result.otherDifferences.Count);
        Assert.IsFalse(result.onlyVotesDiffer);
    }

    [TestMethod]
    public void changedVotesAreReportedWithoutHidingStrictMismatch()
    {
        var first = createPreview();
        var second = createPreview();
        second.movies[0].voteCount = 101;
        second.series[0].series.voteAverage = 7.6m;
        second.series[0].episodes[0].voteAverage = 8.1m;
        var result = tmdbRetrievalComparison.compare(first, second);
        Assert.IsTrue(result.identitiesAndOrderMatch);
        Assert.IsFalse(result.exactMatch);
        Assert.IsTrue(result.onlyVotesDiffer);
        Assert.AreEqual(3, result.voteDifferences.Count);
        Assert.AreEqual(0, result.otherDifferences.Count);
        CollectionAssert.Contains(result.voteDifferences, "Movie 1: vote_count");
    }

    [TestMethod]
    public void changedRuntimeIsNotClassifiedAsOnlyVotes()
    {
        var first = createPreview();
        var second = createPreview();
        second.movies[0].runtime = 100;
        second.movies[0].voteCount = 101;
        var result = tmdbRetrievalComparison.compare(first, second);
        Assert.IsTrue(result.identitiesAndOrderMatch);
        Assert.IsFalse(result.exactMatch);
        Assert.IsFalse(result.onlyVotesDiffer);
        CollectionAssert.Contains(result.otherDifferences, "Movie 1: runtime");
    }

    [TestMethod]
    public void changedOrderAndEpisodePositionAreDetected()
    {
        var first = createPreview();
        var second = createPreview();
        second.movies.Reverse();
        second.series[0].episodes[0].episodeNumber = 2;
        var result = tmdbRetrievalComparison.compare(first, second);
        Assert.IsFalse(result.identitiesAndOrderMatch);
        Assert.IsFalse(result.exactMatch);
        Assert.IsFalse(result.onlyVotesDiffer);
        Assert.AreEqual(3, result.otherDifferences.Count);
    }

    private static tmdbDatasetPreview createPreview()
    {
        tmdbDatasetPreview preview = new();
        preview.movies.Add(new tmdbMovieDetails { id = 1, title = "First", runtime = 90, voteAverage = 8m, voteCount = 100 });
        preview.movies.Add(new tmdbMovieDetails { id = 2, title = "Second", runtime = 95 });
        tmdbSeriesPreview selected = new() { series = new tmdbSeriesDetails { id = 10, name = "Series", voteAverage = 7.5m, voteCount = 50 } };
        selected.episodes.Add(new tmdbEpisode { id = 100, seasonNumber = 1, episodeNumber = 1, voteAverage = 8m, voteCount = 20 });
        preview.series.Add(selected);
        return preview;
    }
}
