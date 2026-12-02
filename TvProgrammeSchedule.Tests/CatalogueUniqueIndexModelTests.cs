using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class CatalogueUniqueIndexModelTests
{
    [TestMethod]
    public void EfModelDeclaresChannelNameAndNumberAsUnique()
    {
        var options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(System.Guid.NewGuid().ToString())
            .Options;

        using var db = new TvScheduleContext(options);
        var entity = db.Model.FindEntityType(typeof(Channel))!;

        var nameIndex = entity.GetIndexes().Single(index =>
            index.Properties.Count == 1 && index.Properties[0].Name == nameof(Channel.Name));
        var numberIndex = entity.GetIndexes().Single(index =>
            index.Properties.Count == 1 && index.Properties[0].Name == nameof(Channel.ChannelNum));

        Assert.IsTrue(nameIndex.IsUnique);
        Assert.AreEqual("UQ_channels_name", nameIndex.GetDatabaseName());
        Assert.IsTrue(numberIndex.IsUnique);
        Assert.AreEqual("UQ_channels_num", numberIndex.GetDatabaseName());
    }

    [TestMethod]
    public void EfModelDeclaresGenreNameAsUnique()
    {
        var options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(System.Guid.NewGuid().ToString())
            .Options;

        using var db = new TvScheduleContext(options);
        var entity = db.Model.FindEntityType(typeof(Genre))!;
        var nameIndex = entity.GetIndexes().Single(index =>
            index.Properties.Count == 1 && index.Properties[0].Name == nameof(Genre.Name));

        Assert.IsTrue(nameIndex.IsUnique);
        Assert.AreEqual("UQ_genres_name", nameIndex.GetDatabaseName());
    }
}
