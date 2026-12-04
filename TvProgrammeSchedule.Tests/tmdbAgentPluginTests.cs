using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan step 5: the dummy tools, tested without any network call.
[TestClass]
public class tmdbAgentPluginTests
{
    private static TmdbAgentPlugin newPlugin()
    {
        agentImportRequest request = new agentImportRequest
        {
            contentType = "both",
            yearFrom = 2018,
            yearTo = 2024,
            movieCount = 30,
            seriesCount = 5,
            episodesPerSeries = 6
        };
        return new TmdbAgentPlugin(request);
    }

    [TestMethod]
    public void pluginRegistersBothToolsByName()
    {
        KernelPlugin tools = KernelPluginFactory.CreateFromObject(newPlugin(), "catalogue");

        Assert.AreEqual(2, tools.FunctionCount);
        Assert.IsTrue(tools.Contains("count_available"));
        Assert.IsTrue(tools.Contains("propose_import"));
    }

    [TestMethod]
    public async Task proposalWithinTheFormIsRecorded()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string result = await plugin.proposeImportAsync(26, 5, 7, 0, "en", "family friendly");

        StringAssert.StartsWith(result, "Proposal recorded");
        Assert.IsNotNull(plugin.proposal);
        Assert.AreEqual(26, plugin.proposal.movieCount);
        Assert.AreEqual(7, plugin.proposal.minimumRating);
        Assert.AreEqual("en", plugin.proposal.language);
        Assert.AreEqual("family friendly", plugin.proposal.notApplied);
    }

    [TestMethod]
    public async Task countAboveTheFormIsRejected()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string result = await plugin.proposeImportAsync(31, 5);

        StringAssert.StartsWith(result, "Rejected");
        Assert.IsNull(plugin.proposal);
    }

    [TestMethod]
    public async Task invalidFiltersAreRejected()
    {
        TmdbAgentPlugin plugin = newPlugin();

        string badRating = await plugin.countAvailableAsync("movie", 2018, 2024, 0, 11, 0, "");
        string badVotes = await plugin.countAvailableAsync("movie", 2018, 2024, 0, 7, -1, "");
        string badLanguage = await plugin.proposeImportAsync(10, 2, 7, 0, "English");

        StringAssert.StartsWith(badRating, "Rejected");
        StringAssert.StartsWith(badVotes, "Rejected");
        StringAssert.StartsWith(badLanguage, "Rejected");
        Assert.IsNull(plugin.proposal);
    }

    [TestMethod]
    public async Task validCountReturnsTheDummyNumbers()
    {
        string result = await newPlugin().countAvailableAsync("movie", 2018, 2024, 28, 7, 0, "en");

        StringAssert.Contains(result, "26 are not yet in our database");
    }
}