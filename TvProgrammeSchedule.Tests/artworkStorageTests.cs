using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.DataStructures;
using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.DataStructures;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;
using TvProgrammeSchedulingSystem.Services;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class artworkStorageTests
{
    private static readonly string passwordHash = PasswordHasher.HashPassword("Artwork-test-password");

    private static DbContextOptions<TvScheduleContext> createOptions()
    {
        return new DbContextOptionsBuilder<TvScheduleContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    }

    private static async Task<int> addGenreAsync(DbContextOptions<TvScheduleContext> options)
    {
        await using var database = new TvScheduleContext(options);
        var genre = new Genre { Name = "Drama" };
        database.Genres.Add(genre);
        await database.SaveChangesAsync();
        return genre.GenreId;
    }

    [TestMethod]
    public void acceptsValidReferenceTypes()
    {
        artworkReferences.validate(null, null, null);
        artworkReferences.validate("tmdb", "/example.jpg", null);
        artworkReferences.validate("default", "science-fiction", null);
        artworkReferences.validate("custom", null, 12);
    }

    [TestMethod]
    public void rejectsInvalidReferenceCombinations()
    {
        Assert.ThrowsExactly<ArgumentException>(() => artworkReferences.validate(null, "drama", null));
        Assert.ThrowsExactly<ArgumentException>(() => artworkReferences.validate("tmdb", "https://example.org/a.jpg", null));
        Assert.ThrowsExactly<ArgumentException>(() => artworkReferences.validate("tmdb", "/../a.jpg", null));
        Assert.ThrowsExactly<ArgumentException>(() => artworkReferences.validate("default", "../drama", null));
        Assert.ThrowsExactly<ArgumentException>(() => artworkReferences.validate("custom", null, 0));
        Assert.ThrowsExactly<ArgumentException>(() => artworkReferences.validate("custom", "drama", 12));
    }

    [TestMethod]
    public async Task programmeEditsPreserveArtworkUnlessExplicitlyChanged()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var service = new ProgrammeService(options);
        var programme = await service.AddAsync(new Programme
        {
            Title = "Example", GenreId = genreId, DurationMinutes = 40,
            imageSource = "tmdb", imagePath = "/example.jpg"
        });
        var changes = new Programme { Title = "Renamed", GenreId = genreId, DurationMinutes = 40 };
        Assert.IsTrue(await service.UpdateAsync(programme.ProgrammeId, changes));
        Assert.AreEqual("/example.jpg", (await service.GetByIdAsync(programme.ProgrammeId))!.imagePath);
        changes.imageSource = "default";
        changes.imagePath = "drama";
        Assert.IsTrue(await service.UpdateAsync(programme.ProgrammeId, changes, updateArtwork: true));
        Assert.AreEqual("drama", (await service.GetByIdAsync(programme.ProgrammeId))!.imagePath);
        changes.imageSource = null;
        changes.imagePath = null;
        Assert.IsTrue(await service.UpdateAsync(programme.ProgrammeId, changes, updateArtwork: true));
        await service.RefreshAsync();
        Assert.IsNull((await service.GetByIdAsync(programme.ProgrammeId))!.imageSource);
    }

    [TestMethod]
    public async Task seriesEditsPreserveGenreAndArtworkAndPermitExplicitClear()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var service = new SeriesService(options);
        var series = await service.AddAsync(new Series
        {
            SeriesName = "Example", primaryGenreId = genreId,
            imageSource = "default", imagePath = "drama"
        });
        var changes = new Series { SeriesName = "Renamed" };
        Assert.IsTrue(await service.UpdateAsync(series.SeriesId, changes));
        await service.RefreshAsync();
        var stored = (await service.GetByIdAsync(series.SeriesId))!;
        Assert.AreEqual(genreId, stored.primaryGenreId);
        Assert.AreEqual("drama", stored.imagePath);
        Assert.IsTrue(await service.UpdateAsync(series.SeriesId, changes, updateArtwork: true, updatePrimaryGenre: true));
        await service.RefreshAsync();
        stored = (await service.GetByIdAsync(series.SeriesId))!;
        Assert.IsNull(stored.imagePath);
        Assert.IsNull(stored.primaryGenreId);
    }

    [TestMethod]
    public async Task rejectsMissingCustomImageAndGenre()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var programmes = new ProgrammeService(options);
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await programmes.AddAsync(new Programme
        {
            Title = "Example", GenreId = genreId, DurationMinutes = 40, imageSource = "custom", customImageId = 999
        }));
        var series = new SeriesService(options);
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await series.AddAsync(new Series
        {
            SeriesName = "Example", primaryGenreId = 999
        }));
    }

    [TestMethod]
    public async Task preventsDeletingGenreUsedBySeries()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        await new SeriesService(options).AddAsync(new Series { SeriesName = "Example", primaryGenreId = genreId });
        var service = new GenreService(options);
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await service.DeleteAsync(genreId));
        await using var database = new TvScheduleContext(options);
        Assert.IsTrue(await database.Genres.AnyAsync(genre => genre.GenreId == genreId));
    }

    [TestMethod]
    public void catalogueCopiesRetainImageReferencesWithoutSharingRecords()
    {
        var series = new Series { SeriesId = 4, SeriesName = "Show", primaryGenreId = 1, imageSource = "tmdb", imagePath = "/series.jpg" };
        var programme = new Programme
        {
            ProgrammeId = 2, Title = "Episode", GenreId = 1, SeriesId = 4, Series = series,
            DurationMinutes = 40, SeasonNumber = 1, EpisodeNumber = 1, imageSource = "custom", customImageId = 7
        };
        series.Programmes.Add(programme);
        var tree = new ProgrammeAvlTree();
        Assert.IsTrue(tree.InsertProgramme(programme));
        var hashTable = new SeriesHashTable();
        hashTable.Insert(series);
        programme.customImageId = 99;
        series.imagePath = "/changed.jpg";
        var storedProgramme = tree.SearchProgramme(2)!;
        Assert.AreEqual(7, storedProgramme.customImageId);
        Assert.AreEqual("/series.jpg", storedProgramme.Series!.imagePath);
        Assert.AreEqual(1, storedProgramme.Series.primaryGenreId);
        var storedSeries = hashTable.FindById(4)!;
        Assert.AreEqual("/series.jpg", storedSeries.imagePath);
        Assert.AreEqual(7, storedSeries.Programmes.Single().customImageId);
        Assert.AreEqual(1, storedSeries.primaryGenreId);
    }

    [TestMethod]
    public async Task customImageStorageRoundTripsAndChecksPermissions()
    {
        var options = createOptions();
        var scheduler = createSession(UserRole.Scheduler);
        var storage = new customArtworkService(options, scheduler);
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a2ZkAAAAASUVORK5CYII=");
        int id = await storage.storeAsync(png, "image/png");
        var viewer = new customArtworkService(options, createSession(UserRole.Viewer));
        var saved = await viewer.getAsync(id);
        Assert.IsNotNull(saved);
        CollectionAssert.AreEqual(png, saved.imageData);
        Assert.AreEqual("image/png", saved.contentType);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await viewer.storeAsync(png, "image/png"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await storage.storeAsync(png, "image/jpeg"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await storage.storeAsync(new byte[customArtworkService.maximumImageBytes + 1], "image/png"));
        scheduler.Logout();
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await storage.getAsync(id));
    }

    [TestMethod]
    public async Task storesCustomReferenceSeparatelyFromImageBytes()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        await using var database = new TvScheduleContext(options);
        var image = new customArtwork { imageData = new byte[] { 1 }, contentType = "image/png", createdAtUtc = DateTime.UtcNow };
        database.customArtworkRecords.Add(image);
        await database.SaveChangesAsync();
        var service = new ProgrammeService(options);
        var programme = await service.AddAsync(new Programme
        {
            Title = "Custom", GenreId = genreId, DurationMinutes = 40, imageSource = "custom", customImageId = image.imageId
        });
        await service.RefreshAsync();
        Assert.AreEqual(image.imageId, (await service.GetByIdAsync(programme.ProgrammeId))!.customImageId);
        Assert.AreEqual(1, await database.customArtworkRecords.CountAsync());
    }

    [TestMethod]
    public void modelDeclaresRestrictiveArtworkAndSeriesGenreForeignKeys()
    {
        using var database = new TvScheduleContext(createOptions());
        var series = database.Model.FindEntityType(typeof(Series))!;
        var programme = database.Model.FindEntityType(typeof(Programme))!;
        Assert.IsTrue(series.GetForeignKeys().Any(key => key.Properties.Single().Name == nameof(Series.primaryGenreId) && key.DeleteBehavior == DeleteBehavior.Restrict));
        Assert.IsTrue(series.GetForeignKeys().Any(key => key.Properties.Single().Name == nameof(Series.customImageId) && key.PrincipalEntityType.ClrType == typeof(customArtwork) && key.DeleteBehavior == DeleteBehavior.Restrict));
        Assert.IsTrue(programme.GetForeignKeys().Any(key => key.Properties.Single().Name == nameof(Programme.customImageId) && key.PrincipalEntityType.ClrType == typeof(customArtwork) && key.DeleteBehavior == DeleteBehavior.Restrict));
    }

    private static AuthenticationService createSession(UserRole role)
    {
        var session = new AuthenticationService(new artworkTestRepository(new User(1, "artwork", passwordHash, role)));
        Assert.IsTrue(session.Login("artwork", "Artwork-test-password"));
        return session;
    }

    private sealed class artworkTestRepository : IUserRepository
    {
        private readonly User user;
        internal artworkTestRepository(User user) { this.user = user; }
        public User? GetByUsername(string username)
        {
            if (username == user.Username) return user;
            return null;
        }
    }
}
