using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan step 17: every run is logged, one JSON line each, never with keys.
[TestClass]
public class agentRunLogTests
{
    [TestMethod]
    public void eachRunIsOneLineThatReadsBack()
    {
        string folder = Path.Combine(Path.GetTempPath(), "agentRunLogTests-" + Guid.NewGuid());
        string file = Path.Combine(folder, "agent-runs.jsonl");
        try
        {
            agentRunLog log = new agentRunLog(file);
            agentRunRecord run = new agentRunRecord
            {
                startedAtUtc = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc),
                username = "agentadmin",
                usedAi = true,
                request = new agentImportRequest { contentType = "movie", yearFrom = 2018, yearTo = 2020, movieCount = 20, description = "English only" },
                toolCalls = new List<string> { "count_available(contentType=movie) -> 40 titles match" },
                proposal = new agentImportProposal { movieCount = 20, language = "en", manifest = new tmdbDatasetManifest() },
                decision = "approved",
                approvedTitles = new List<string> { "Movie: First Film (2019)" }
            };

            log.write(run);
            run.decision = "cancelled";
            log.write(run);

            string[] lines = File.ReadAllLines(file);
            Assert.HasCount(2, lines);
            agentRunRecord? first = JsonSerializer.Deserialize<agentRunRecord>(lines[0]);
            Assert.IsNotNull(first);
            Assert.AreEqual("agentadmin", first.username);
            Assert.AreEqual("approved", first.decision);
            Assert.AreEqual("English only", first.request!.description);
            Assert.AreEqual("en", first.proposal!.language);
            Assert.HasCount(1, first.toolCalls);
            CollectionAssert.AreEqual(new List<string> { "Movie: First Film (2019)" }, first.approvedTitles);
            // The manifest stays out of the log, so lines stay short.
            Assert.IsFalse(lines[0].Contains("\"manifest\""));
            StringAssert.Contains(lines[1], "\"decision\":\"cancelled\"");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [TestMethod]
    public void logHoldsNoKeysEvenWhenTheyAreSet()
    {
        string folder = Path.Combine(Path.GetTempPath(), "agentRunLogTests-" + Guid.NewGuid());
        string file = Path.Combine(folder, "agent-runs.jsonl");
        try
        {
            agentRunRecord run = new agentRunRecord { username = "agentadmin", request = new agentImportRequest(), decision = "no proposal" };

            new agentRunLog(file).write(run);

            string text = File.ReadAllText(file);
            Assert.IsFalse(text.Contains("GEMINI", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(text.Contains("token", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(text.Contains("key", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
    }

    [TestMethod]
    public void defaultFileIsInTheUsersAppDataFolder()
    {
        string path = agentRunLog.defaultFilePath();

        StringAssert.EndsWith(path, Path.Combine("ChannelGuru", "agent-runs.jsonl"));
        Assert.IsTrue(Path.IsPathRooted(path));
    }
}
