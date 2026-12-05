using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class envFileTests
{
    [TestMethod]
    public void loadsNearestEnvFileWithoutOverwritingRealVariables()
    {
        string root = Path.Combine(Path.GetTempPath(), "envFileTest-" + Guid.NewGuid().ToString("N"));
        string start = Path.Combine(root, "bin", "Debug");
        string suffix = Guid.NewGuid().ToString("N");
        string loaded = "ENVTEST_LOADED_" + suffix;
        string existing = "ENVTEST_EXISTING_" + suffix;
        Directory.CreateDirectory(start);
        File.WriteAllLines(Path.Combine(root, ".env"), new[]
        {
            "# comment",
            "",
            loaded + "=abc=123",
            "BAD LINE",
            existing + "=fromfile"
        });
        Environment.SetEnvironmentVariable(existing, "real");
        try
        {
            envFile.load(start);
            Assert.AreEqual("abc=123", Environment.GetEnvironmentVariable(loaded));
            Assert.AreEqual("real", Environment.GetEnvironmentVariable(existing));
        }
        finally
        {
            Environment.SetEnvironmentVariable(loaded, null);
            Environment.SetEnvironmentVariable(existing, null);
            Directory.Delete(root, true);
        }
    }
}