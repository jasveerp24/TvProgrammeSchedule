using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// The titles shown before Approve and written to the run log.
[TestClass]
public class agentTitleListTests
{
    [TestMethod]
    public void listsEachMovieAndSeriesWithItsEpisodes()
    {
        tmdbDatasetPreview preview = new tmdbDatasetPreview();
        preview.movies.Add(new tmdbMovieDetails { id = 1, title = "First Film", releaseDate = "2019-06-01" });
        preview.movies.Add(new tmdbMovieDetails { id = 2, title = "Second Film", releaseDate = null });
        preview.series.Add(new tmdbSeriesPreview
        {
            series = new tmdbSeriesDetails { id = 3, name = "A Drama", firstAirDate = "2020-03-01" },
            episodes = new List<tmdbEpisode>
            {
                new tmdbEpisode { id = 31, seasonNumber = 1, episodeNumber = 1, name = "Pilot" },
                new tmdbEpisode { id = 32, seasonNumber = 1, episodeNumber = 2, name = "Next" }
            }
        });

        List<string> lines = agentTitleList.describe(preview);

        CollectionAssert.AreEqual(new List<string>
        {
            "Movie: First Film (2019)",
            "Movie: Second Film",
            "Series: A Drama (2020), 2 episodes: S1E1 Pilot, S1E2 Next"
        }, lines);
    }

    [TestMethod]
    public void noSelectionGivesAnEmptyList()
    {
        Assert.IsEmpty(agentTitleList.describe(null));
    }
}
