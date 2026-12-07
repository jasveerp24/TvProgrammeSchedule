using System;
using System.Collections.Generic;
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
public class ArtworkStorageTests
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
        ArtworkReferences.validate(null, null, null);
        ArtworkReferences.validate("tmdb", "/example.jpg", null);
        ArtworkReferences.validate("default", "science-fiction", null);
        ArtworkReferences.validate("custom", null, 12);
    }

    [TestMethod]
    public void rejectsInvalidReferenceCombinations()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkReferences.validate(null, "drama", null));
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkReferences.validate("tmdb", "https://example.org/a.jpg", null));
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkReferences.validate("tmdb", "/../a.jpg", null));
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkReferences.validate("default", "../drama", null));
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkReferences.validate("custom", null, 0));
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkReferences.validate("custom", "drama", 12));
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
        var storage = new CustomArtworkService(options, scheduler);
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a2ZkAAAAASUVORK5CYII=");
        int id = await storage.storeAsync(png, "image/png");
        var viewer = new CustomArtworkService(options, createSession(UserRole.Viewer));
        var saved = await viewer.getAsync(id);
        Assert.IsNotNull(saved);
        CollectionAssert.AreEqual(png, saved.imageData);
        Assert.AreEqual("image/png", saved.contentType);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await viewer.storeAsync(png, "image/png"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await storage.storeAsync(png, "image/jpeg"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await storage.storeAsync(new byte[CustomArtworkService.maximumImageBytes + 1], "image/png"));
        scheduler.Logout();
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await storage.getAsync(id));
    }

    [TestMethod]
    public async Task storesCustomReferenceSeparatelyFromImageBytes()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        await using var database = new TvScheduleContext(options);
        var image = new CustomArtwork { imageData = new byte[] { 1 }, contentType = "image/png", createdAtUtc = DateTime.UtcNow };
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
        Assert.IsTrue(series.GetForeignKeys().Any(key => key.Properties.Single().Name == nameof(Series.customImageId) && key.PrincipalEntityType.ClrType == typeof(CustomArtwork) && key.DeleteBehavior == DeleteBehavior.Restrict));
        Assert.IsTrue(programme.GetForeignKeys().Any(key => key.Properties.Single().Name == nameof(Programme.customImageId) && key.PrincipalEntityType.ClrType == typeof(CustomArtwork) && key.DeleteBehavior == DeleteBehavior.Restrict));
    }

    [TestMethod]
    public void genreMappingsCoverProviderGenresAndUnknownNames()
    {
        Assert.AreEqual("sports", GenreArtwork.getKey(" SPORTS "));
        Assert.AreEqual("science-fiction", GenreArtwork.getKey("Science Fiction"));
        Assert.AreEqual("sci-fi-fantasy", GenreArtwork.getKey("Sci-Fi & Fantasy"));
        Assert.AreEqual("war-politics", GenreArtwork.getKey("War & Politics"));
        Assert.AreEqual("action-adventure", GenreArtwork.getKey("Action & Adventure"));
        Assert.AreEqual("general", GenreArtwork.getKey("Local custom genre"));
        Assert.AreEqual("general", GenreArtwork.getKey(null));
    }

    [TestMethod]
    public async Task manualRecordsReceiveGenreArtworkAndDefaultChangesWithGenre()
    {
        var options = createOptions();
        int dramaId = await addGenreAsync(options);
        int sportsId;
        await using (var database = new TvScheduleContext(options))
        {
            Genre sports = new Genre { Name = "Sports" };
            database.Genres.Add(sports);
            await database.SaveChangesAsync();
            sportsId = sports.GenreId;
        }
        var programmeService = new ProgrammeService(options);
        var seriesService = new SeriesService(options);
        var programme = await programmeService.AddAsync(new Programme { Title = "Manual", GenreId = dramaId, DurationMinutes = 45 });
        var series = await seriesService.AddAsync(new Series { SeriesName = "Manual", primaryGenreId = dramaId });
        Assert.AreEqual("default", programme.imageSource);
        Assert.AreEqual("drama", programme.imagePath);
        Assert.AreEqual("drama", series.imagePath);
        Assert.IsTrue(await programmeService.UpdateAsync(programme.ProgrammeId, new Programme { Title = "Manual", GenreId = sportsId, DurationMinutes = 45 }));
        Assert.IsTrue(await seriesService.UpdateAsync(series.SeriesId, new Series { SeriesName = "Manual", primaryGenreId = sportsId }, updatePrimaryGenre: true));
        await programmeService.RefreshAsync();
        await seriesService.RefreshAsync();
        Assert.AreEqual("sports", (await programmeService.GetByIdAsync(programme.ProgrammeId))!.imagePath);
        Assert.AreEqual("sports", (await seriesService.GetByIdAsync(series.SeriesId))!.imagePath);
        Assert.AreEqual("general", (await seriesService.AddAsync(new Series { SeriesName = "No genre" })).imagePath);
    }

    [TestMethod]
    public async Task customArtworkAttachesOnSaveAndSurvivesOrdinaryEdits()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var session = createSession(UserRole.Scheduler);
        var programmeService = new ProgrammeService(options);
        var seriesService = new SeriesService(options);
        byte[] bytes = validJpeg();
        var programme = await programmeService.AddAsync(new Programme { Title = "Custom", GenreId = genreId, DurationMinutes = 40 }, bytes, session);
        var series = await seriesService.AddAsync(new Series { SeriesName = "Custom", primaryGenreId = genreId }, bytes, session);
        Assert.AreEqual("custom", programme.imageSource);
        Assert.IsTrue(programme.customImageId > 0);
        Assert.AreEqual("custom", series.imageSource);
        Assert.IsTrue(series.customImageId > 0);
        Assert.IsTrue(await programmeService.UpdateAsync(programme.ProgrammeId, new Programme { Title = "Renamed", GenreId = genreId, DurationMinutes = 40 }));
        Assert.IsTrue(await seriesService.UpdateAsync(series.SeriesId, new Series { SeriesName = "Renamed" }));
        await using var database = new TvScheduleContext(options);
        Assert.AreEqual(2, await database.customArtworkRecords.CountAsync());
        Assert.AreEqual(programme.customImageId, (await database.Programmes.SingleAsync()).customImageId);
        Assert.AreEqual(series.customImageId, (await database.SeriesList.SingleAsync()).customImageId);
        var stored = await new CustomArtworkService(options, session).getAsync(programme.customImageId!.Value);
        CollectionAssert.AreEqual(bytes, stored!.imageData);
    }

    [TestMethod]
    public async Task customImageCanBeReplacedAndRestoredToDefault()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var session = createSession(UserRole.Admin);
        var service = new ProgrammeService(options);
        var seriesService = new SeriesService(options);
        var programme = await service.AddAsync(new Programme { Title = "Manual", GenreId = genreId, DurationMinutes = 40 });
        var series = await seriesService.AddAsync(new Series { SeriesName = "Manual", primaryGenreId = genreId });
        var changes = new Programme { Title = "Manual", GenreId = genreId, DurationMinutes = 40 };
        var seriesChanges = new Series { SeriesName = "Manual", primaryGenreId = genreId };
        Assert.IsTrue(await service.UpdateAsync(programme.ProgrammeId, changes, true, validJpeg(), session));
        Assert.IsTrue(await seriesService.UpdateAsync(series.SeriesId, seriesChanges, true, false, validJpeg(), session));
        await service.RefreshAsync();
        await seriesService.RefreshAsync();
        Assert.AreEqual("custom", (await service.GetByIdAsync(programme.ProgrammeId))!.imageSource);
        Assert.AreEqual("custom", (await seriesService.GetByIdAsync(series.SeriesId))!.imageSource);
        changes.imageSource = "default";
        changes.imagePath = "drama";
        seriesChanges.imageSource = "default";
        seriesChanges.imagePath = "drama";
        Assert.IsTrue(await service.UpdateAsync(programme.ProgrammeId, changes, true));
        Assert.IsTrue(await seriesService.UpdateAsync(series.SeriesId, seriesChanges, true));
        await service.RefreshAsync();
        await seriesService.RefreshAsync();
        Assert.IsNull((await service.GetByIdAsync(programme.ProgrammeId))!.customImageId);
        Assert.IsNull((await seriesService.GetByIdAsync(series.SeriesId))!.customImageId);
        // Both uploads are no longer used, so they are deleted.
        await using var database = new TvScheduleContext(options);
        Assert.AreEqual(0, await database.customArtworkRecords.CountAsync());
    }

    [TestMethod]
    public async Task replacingACustomImageDeletesTheOldOne()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var session = createSession(UserRole.Admin);
        var service = new ProgrammeService(options);
        var seriesService = new SeriesService(options);
        var programme = await service.AddAsync(new Programme { Title = "Manual", GenreId = genreId, DurationMinutes = 40 }, validJpeg(), session);
        var series = await seriesService.AddAsync(new Series { SeriesName = "Manual", primaryGenreId = genreId }, validJpeg(), session);
        int oldProgrammeImage = programme.customImageId!.Value;
        int oldSeriesImage = series.customImageId!.Value;

        var changes = new Programme { Title = "Manual", GenreId = genreId, DurationMinutes = 40 };
        var seriesChanges = new Series { SeriesName = "Manual", primaryGenreId = genreId };
        Assert.IsTrue(await service.UpdateAsync(programme.ProgrammeId, changes, true, validJpeg(), session));
        Assert.IsTrue(await seriesService.UpdateAsync(series.SeriesId, seriesChanges, true, false, validJpeg(), session));

        await using var database = new TvScheduleContext(options);
        List<int> remaining = await database.customArtworkRecords.Select(image => image.imageId).ToListAsync();
        Assert.AreEqual(2, remaining.Count);
        Assert.IsFalse(remaining.Contains(oldProgrammeImage));
        Assert.IsFalse(remaining.Contains(oldSeriesImage));
    }

    [TestMethod]
    public async Task deletingARecordDeletesItsCustomImage()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var session = createSession(UserRole.Admin);
        var service = new ProgrammeService(options);
        var seriesService = new SeriesService(options);
        var programme = await service.AddAsync(new Programme { Title = "Manual", GenreId = genreId, DurationMinutes = 40 }, validJpeg(), session);
        var series = await seriesService.AddAsync(new Series { SeriesName = "Manual", primaryGenreId = genreId }, validJpeg(), session);

        Assert.IsTrue(await service.DeleteAsync(programme.ProgrammeId));
        Assert.IsTrue(await seriesService.DeleteAsync(series.SeriesId));

        await using var database = new TvScheduleContext(options);
        Assert.AreEqual(0, await database.customArtworkRecords.CountAsync());
    }

    [TestMethod]
    public async Task sharedCustomImageIsKeptWhileAnotherRecordUsesIt()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var session = createSession(UserRole.Admin);
        var service = new ProgrammeService(options);
        var first = await service.AddAsync(new Programme { Title = "First", GenreId = genreId, DurationMinutes = 40 }, validJpeg(), session);
        var second = await service.AddAsync(new Programme { Title = "Second", GenreId = genreId, DurationMinutes = 40 });
        var useSameImage = new Programme { Title = "Second", GenreId = genreId, DurationMinutes = 40, imageSource = "custom", customImageId = first.customImageId };
        Assert.IsTrue(await service.UpdateAsync(second.ProgrammeId, useSameImage, true));

        Assert.IsTrue(await service.DeleteAsync(first.ProgrammeId));

        await using var database = new TvScheduleContext(options);
        Assert.AreEqual(1, await database.customArtworkRecords.CountAsync());
    }

    [TestMethod]
    public async Task failedUploadOrInvalidRecordDoesNotStoreUnattachedImage()
    {
        var options = createOptions();
        int genreId = await addGenreAsync(options);
        var service = new ProgrammeService(options);
        var scheduler = createSession(UserRole.Scheduler);
        var viewer = createSession(UserRole.Viewer);
        var record = new Programme { Title = "Manual", GenreId = genreId, DurationMinutes = 40 };
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(async () => await service.AddAsync(record, validJpeg(), viewer));
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await service.AddAsync(record, new byte[] { 255, 216, 255, 217 }, scheduler));
        record.GenreId = 999;
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await service.AddAsync(record, validJpeg(), scheduler));
        await using var database = new TvScheduleContext(options);
        Assert.AreEqual(0, await database.customArtworkRecords.CountAsync());
        Assert.AreEqual(0, await database.Programmes.CountAsync());
    }

    [TestMethod]
    public void imageDimensionsAreCheckedBeforeDecoding()
    {
        Assert.AreEqual((2, 2), ArtworkImageInfo.getDimensions(validJpeg()));
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a2ZkAAAAASUVORK5CYII=");
        Assert.AreEqual((1, 1), ArtworkImageInfo.getDimensions(png));
        png[16] = 127;
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkImageInfo.getDimensions(png));
        Assert.ThrowsExactly<ArgumentException>(() => ArtworkImageInfo.getDimensions(new byte[] { 255, 216, 255, 217 }));
    }

    private static byte[] validJpeg()
    {
        return Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAYEBQYFBAYGBQYHBwYIChAKCgkJChQODwwQFxQYGBcUFhYaHSUfGhsjHBYWICwgIyYnKSopGR8tMC0oMCUoKSj/2wBDAQcHBwoIChMKChMoGhYaKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCgoKCj/wAARCAACAAIDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDzKiiivoD58//Z");
    }

    private static AuthenticationService createSession(UserRole role)
    {
        var session = new AuthenticationService(new ArtworkTestRepository(new User(1, "artwork", passwordHash, role)));
        Assert.IsTrue(session.Login("artwork", "Artwork-test-password"));
        return session;
    }

    private sealed class ArtworkTestRepository : IUserRepository
    {
        private readonly User user;
        internal ArtworkTestRepository(User user) { this.user = user; }
        public User? GetByUsername(string username)
        {
            if (username == user.Username) return user;
            return null;
        }
    }
}
