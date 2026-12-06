using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class broadcastArtworkReferenceTests
{
    [TestMethod]
    public void scheduleSnapshotKeepsArtworkAndGenre()
    {
        Schedule schedule = new Schedule
        {
            Programme = new Programme
            {
                ProgrammeId = 5, Title = "Example", imageSource = "custom", customImageId = 9,
                Genre = new Genre { GenreId = 2, Name = "Sports" }
            }
        };
        Schedule copy = ScheduleAvlTree.CopySchedule(schedule);
        Assert.IsNotNull(copy.Programme);
        Assert.AreEqual("custom", copy.Programme.imageSource);
        Assert.AreEqual(9, copy.Programme.customImageId.GetValueOrDefault());
        Assert.AreEqual("Sports", copy.Programme.Genre!.Name);
        Assert.AreNotSame(schedule.Programme, copy.Programme);
    }
}
