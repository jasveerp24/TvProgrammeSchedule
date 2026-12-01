using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

// These tests use SQL Server because EF's InMemory provider does not implement unique
// database constraints. Configure TVSCHEDULE_TEST_SQLSERVER to a dedicated test database.
[TestClass]
[DoNotParallelize]
public class ChannelGenreDuplicateIntegrationTests
{
    private DbContextOptions<TvScheduleContext> options = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        string? connectionString =
            Environment.GetEnvironmentVariable("TVSCHEDULE_TEST_SQLSERVER");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Inconclusive(
                "Set TVSCHEDULE_TEST_SQLSERVER to a dedicated SQL Server test database " +
                "to run duplicate-constraint integration tests.");
        }

        options = new DbContextOptionsBuilder<TvScheduleContext>()
            .UseSqlServer(connectionString!)
            .Options;

        await using var db = new TvScheduleContext(options);
        await db.Database.EnsureCreatedAsync();
    }

    [TestMethod]
    public async Task DuplicateChannelNameReturnsFriendlyMessage()
    {
        string name = TestName("Channel");
        int firstNumber = TestNumber();

        try
        {
            var service = new ChannelService(options);
            await service.AddAsync(name, firstNumber, "UTC+4");

            ArgumentException error = await CaptureArgumentException(() =>
                service.AddAsync(name.ToUpperInvariant(), firstNumber + 1, "UTC+4"));

            Assert.AreEqual("Another channel already uses that name.", error.Message);
        }
        finally
        {
            await RemoveChannelAsync(name);
        }
    }

    [TestMethod]
    public async Task DuplicateChannelNumberReturnsFriendlyMessage()
    {
        string firstName = TestName("ChannelA");
        string secondName = TestName("ChannelB");
        int number = TestNumber();

        try
        {
            var service = new ChannelService(options);
            await service.AddAsync(firstName, number, "UTC+4");

            ArgumentException error = await CaptureArgumentException(() =>
                service.AddAsync(secondName, number, "UTC+4"));

            Assert.AreEqual("Another channel already uses that channel number.", error.Message);
        }
        finally
        {
            await RemoveChannelAsync(firstName);
            await RemoveChannelAsync(secondName);
        }
    }

    [TestMethod]
    public async Task DuplicateGenreNameReturnsFriendlyMessage()
    {
        string name = TestName("Genre");

        try
        {
            var service = new GenreService(options);
            await service.AddAsync(name, "First entry");

            ArgumentException error = await CaptureArgumentException(() =>
                service.AddAsync(name.ToUpperInvariant(), "Duplicate entry"));

            Assert.AreEqual("Another genre already uses that name.", error.Message);
        }
        finally
        {
            await RemoveGenreAsync(name);
        }
    }

    [TestMethod]
    public async Task ConcurrentDuplicateChannelCreationOnlySavesOneRecord()
    {
        string name = TestName("ConcurrentChannel");
        int number = TestNumber();

        try
        {
            // Separate service instances have separate in-process locks, just like two app sessions.
            var first = new ChannelService(options);
            var second = new ChannelService(options);

            var outcomes = await Task.WhenAll(
                CaptureAsync(() => first.AddAsync(name, number, "UTC+4")),
                CaptureAsync(() => second.AddAsync(name, number, "UTC+4")));

            Assert.AreEqual(1, outcomes.Count(result => result.Value != null));
            Assert.AreEqual(1, outcomes.Count(result => result.Error != null));

            Exception failure = outcomes.Single(result => result.Error != null).Error!;
            Assert.IsInstanceOfType<ArgumentException>(failure);
            StringAssert.Contains(
                failure.Message, "Another channel already uses");

            await using var db = new TvScheduleContext(options);
            Assert.AreEqual(1, await db.Channels.CountAsync(channel => channel.Name == name));
        }
        finally
        {
            await RemoveChannelAsync(name);
        }
    }

    [TestMethod]
    public async Task ConcurrentDuplicateGenreCreationOnlySavesOneRecord()
    {
        string name = TestName("ConcurrentGenre");

        try
        {
            var first = new GenreService(options);
            var second = new GenreService(options);

            var outcomes = await Task.WhenAll(
                CaptureAsync(() => first.AddAsync(name, null)),
                CaptureAsync(() => second.AddAsync(name, null)));

            Assert.AreEqual(1, outcomes.Count(result => result.Value != null));
            Assert.AreEqual(1, outcomes.Count(result => result.Error != null));

            Exception failure = outcomes.Single(result => result.Error != null).Error!;
            Assert.IsInstanceOfType<ArgumentException>(failure);
            StringAssert.Contains(failure.Message, "Another genre already uses that name");

            await using var db = new TvScheduleContext(options);
            Assert.AreEqual(1, await db.Genres.CountAsync(genre => genre.Name == name));
        }
        finally
        {
            await RemoveGenreAsync(name);
        }
    }

    private async Task RemoveChannelAsync(string name)
    {
        await using var db = new TvScheduleContext(options);
        var records = await db.Channels.Where(channel => channel.Name == name).ToListAsync();
        db.Channels.RemoveRange(records);
        await db.SaveChangesAsync();
    }

    private async Task RemoveGenreAsync(string name)
    {
        await using var db = new TvScheduleContext(options);
        var records = await db.Genres.Where(genre => genre.Name == name).ToListAsync();
        db.Genres.RemoveRange(records);
        await db.SaveChangesAsync();
    }

    private static string TestName(string prefix) =>
        prefix + "_" + Guid.NewGuid().ToString("N");

    private static int TestNumber() =>
        Random.Shared.Next(1_000_000, int.MaxValue);

    private static async Task<ArgumentException> CaptureArgumentException<T>(Func<Task<T>> action)
    {
        try
        {
            await action();
        }
        catch (ArgumentException error)
        {
            return error;
        }

        Assert.Fail("Expected a duplicate record to be rejected.");
        throw new InvalidOperationException("Unreachable after Assert.Fail.");
    }

    private static async Task<(T? Value, Exception? Error)> CaptureAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return (await action(), null);
        }
        catch (Exception error)
        {
            return (default, error);
        }
    }
}
