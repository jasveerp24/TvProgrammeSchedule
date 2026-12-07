using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Api;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// The titles shown before Approve and written to the run log.
[TestClass]
public class AgentTitleListTests
{
    [TestMethod]
    public void listsEachMovieAndSeriesWithItsEpisodes()
    {
        TmdbDatasetPreview preview = new TmdbDatasetPreview();
        preview.movies.Add(new TmdbMovieDetails { id = 1, title = "First Film", releaseDate = "2019-06-01" });
        preview.movies.Add(new TmdbMovieDetails { id = 2, title = "Second Film", releaseDate = null });
        preview.series.Add(new TmdbSeriesPreview
        {
            series = new TmdbSeriesDetails { id = 3, name = "A Drama", firstAirDate = "2020-03-01" },
            episodes = new List<TmdbEpisode>
            {
                new TmdbEpisode { id = 31, seasonNumber = 1, episodeNumber = 1, name = "Pilot" },
                new TmdbEpisode { id = 32, seasonNumber = 1, episodeNumber = 2, name = "Next" }
            }
        });

        List<string> lines = AgentTitleList.describe(preview);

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
        Assert.IsEmpty(AgentTitleList.describe(null));
    }
}
