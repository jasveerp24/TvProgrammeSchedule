using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Data;

// The EF Core link between the C# model classes and the SQL Server tables.
public class TvScheduleContext : DbContext
{
    // Creates the context with the given database options, such as the connection string.
    public TvScheduleContext(DbContextOptions<TvScheduleContext> options)
        : base(options)
    {
    }

    // The uploaded images (dbo.custom_artwork).
    public DbSet<CustomArtwork> customArtworkRecords => Set<CustomArtwork>();

    // The record of installed catalogue datasets (dbo.seed_history).
    public DbSet<SeedHistory> seedHistoryRecords => Set<SeedHistory>();

    // The channel-to-genre assignments (dbo.channel_genres).
    public DbSet<ChannelGenre> ChannelGenres => Set<ChannelGenre>();

    // The genres (dbo.genres).
    public DbSet<Genre> Genres => Set<Genre>();

    // The channels (dbo.channels).
    public DbSet<Channel> Channels => Set<Channel>();

    // The series (dbo.series).
    public DbSet<Series> SeriesList => Set<Series>();

    // The films and episodes (dbo.programs).
    public DbSet<Programme> Programmes => Set<Programme>();

    // The user accounts (dbo.users).
    public DbSet<UserRecord> Users => Set<UserRecord>();
    
    // The scheduled broadcasts (dbo.schedule).
    public DbSet<Schedule> Schedules => Set<Schedule>();

    // Maps each model class to its table and columns, and repeats the database rules (keys, limits, checks) so EF
    // Core knows them.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomArtwork>(entity =>
        {
            entity.ToTable("custom_artwork", "dbo", table =>
                table.HasCheckConstraint("CK_custom_artwork_data", "DATALENGTH(image_data) BETWEEN 1 AND 5242880 AND content_type IN ('image/jpeg', 'image/png')"));
            entity.HasKey(image => image.imageId);
            entity.Property(image => image.imageId).HasColumnName("image_id");
            entity.Property(image => image.imageData).HasColumnName("image_data").HasColumnType("varbinary(max)").IsRequired();
            entity.Property(image => image.contentType).HasColumnName("content_type").HasMaxLength(50).IsUnicode(false).IsRequired();
            entity.Property(image => image.createdAtUtc).HasColumnName("created_at_utc").HasColumnType("datetime2(7)");
        });

        modelBuilder.Entity<SeedHistory>(entity =>
        {
            entity.ToTable("seed_history", "dbo");
            entity.HasKey(history => history.datasetVersion);
            entity.Property(history => history.datasetVersion).HasColumnName("dataset_version")
                .HasMaxLength(64).IsUnicode().UseCollation("Latin1_General_100_BIN2").ValueGeneratedNever();
            entity.Property(history => history.manifestHash).HasColumnName("manifest_hash")
                .HasMaxLength(64).IsUnicode(false).IsRequired();
            entity.Property(history => history.completedAtUtc).HasColumnName("completed_at_utc").HasColumnType("datetime2(7)");
            entity.Property(history => history.movieCount).HasColumnName("movie_count");
            entity.Property(history => history.seriesCount).HasColumnName("series_count");
            entity.Property(history => history.episodeCount).HasColumnName("episode_count");
            entity.Property(history => history.addedMovies).HasColumnName("added_movies");
            entity.Property(history => history.addedSeries).HasColumnName("added_series");
            entity.Property(history => history.addedEpisodes).HasColumnName("added_episodes");
        });

        modelBuilder.Entity<ChannelGenre>(entity =>
        {
            entity.ToTable("channel_genres", "dbo");
            entity.HasKey(link => new { link.ChannelId, link.GenreId });
            entity.Property(link => link.ChannelId).HasColumnName("channel_id");
            entity.Property(link => link.GenreId).HasColumnName("genre_id");
            // Removing a catalogue record removes its assignments, never the other catalogue.
            entity.HasOne(link => link.Channel).WithMany()
                .HasForeignKey(link => link.ChannelId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(link => link.Genre).WithMany()
                .HasForeignKey(link => link.GenreId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Genre>(entity =>
        {
            entity.ToTable("genres", "dbo");
            entity.HasKey(g => g.GenreId);

            entity.Property(g => g.GenreId).HasColumnName("genre_id");
            entity.Property(g => g.Name).HasColumnName("name").HasMaxLength(100).IsUnicode(false).IsRequired();
            entity.Property(g => g.Description).HasColumnName("description").HasMaxLength(255).IsUnicode(false);
            // Mirrors UQ_genres_name in TvProgrammeSchedulingSystem.sql.
            entity.HasIndex(g => g.Name).IsUnique().HasDatabaseName("UQ_genres_name");
        });

        modelBuilder.Entity<Channel>(entity =>
        {
            entity.ToTable("channels", "dbo");
            entity.HasKey(c => c.ChannelId);

            entity.Property(c => c.ChannelId).HasColumnName("channel_id");
            entity.Property(c => c.Name).HasColumnName("name").HasMaxLength(100).IsUnicode(false).IsRequired();
            entity.Property(c => c.ChannelNum).HasColumnName("channel_num");
            entity.Property(c => c.Timezone).HasColumnName("timezone").HasMaxLength(50).IsUnicode(false).IsRequired();
            // Mirrors UQ_channels_name and UQ_channels_num in the SQL schema.
            entity.HasIndex(c => c.Name).IsUnique().HasDatabaseName("UQ_channels_name");
            entity.HasIndex(c => c.ChannelNum).IsUnique().HasDatabaseName("UQ_channels_num");
        });

        modelBuilder.Entity<Series>(entity =>
        {
            entity.ToTable("series", "dbo", table =>
                table.HasCheckConstraint("CK_series_artwork", @"(image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'tmdb' AND image_path IS NOT NULL AND LEN(image_path) > 1 AND LEFT(image_path, 1) = '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'default' AND image_path IS NOT NULL AND LEN(image_path) > 0 AND LEFT(image_path, 1) <> '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'custom' AND image_path IS NULL AND custom_image_id IS NOT NULL AND custom_image_id > 0)"));
            entity.HasKey(s => s.SeriesId);

            entity.Property(s => s.SeriesId).HasColumnName("series_id");
            entity.Property(s => s.SeriesName).HasColumnName("series_name").HasMaxLength(150).IsUnicode().IsRequired();
            entity.Property(s => s.Description).HasColumnName("description").HasMaxLength(500).IsUnicode();
            entity.Property(s => s.StartDate).HasColumnName("start_date").HasColumnType("date");
            entity.Property(s => s.EndDate).HasColumnName("end_date").HasColumnType("date");
            entity.Property(s => s.ExternalSource).HasColumnName("external_source").HasMaxLength(20).IsUnicode(false);
            entity.Property(s => s.ExternalId).HasColumnName("external_id");
            entity.Property(s => s.OriginalFirstAirDate).HasColumnName("original_first_air_date").HasColumnType("date");
            entity.Property(s => s.AudienceRating).HasColumnName("audience_rating").HasPrecision(4, 2);
            entity.Property(s => s.VoteCount).HasColumnName("vote_count");
            entity.Property(s => s.imageSource).HasColumnName("image_source").HasMaxLength(20).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
            entity.Property(s => s.imagePath).HasColumnName("image_path").HasMaxLength(300).IsUnicode();
            entity.Property(s => s.customImageId).HasColumnName("custom_image_id");
            entity.HasOne(s => s.attachedArtwork).WithMany().HasForeignKey(s => s.customImageId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_series_custom_artwork");
            entity.HasIndex(s => s.customImageId).HasDatabaseName("IX_series_custom_image_id");
            entity.Property(s => s.primaryGenreId).HasColumnName("primary_genre_id");
            entity.HasOne(s => s.primaryGenre).WithMany().HasForeignKey(s => s.primaryGenreId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_series_primary_genre");
            entity.HasIndex(s => s.primaryGenreId).HasDatabaseName("IX_series_primary_genre_id");
        });

        modelBuilder.Entity<Programme>(entity =>
        {
            entity.ToTable("programs", "dbo", table =>
                table.HasCheckConstraint("CK_programs_artwork", @"(image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'tmdb' AND image_path IS NOT NULL AND LEN(image_path) > 1 AND LEFT(image_path, 1) = '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'default' AND image_path IS NOT NULL AND LEN(image_path) > 0 AND LEFT(image_path, 1) <> '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'custom' AND image_path IS NULL AND custom_image_id IS NOT NULL AND custom_image_id > 0)"));
            entity.HasKey(p => p.ProgrammeId);

            entity.Property(p => p.ProgrammeId).HasColumnName("program_id");
            entity.Property(p => p.Title).HasColumnName("title").HasMaxLength(150).IsUnicode().IsRequired();
            entity.Property(p => p.Description).HasColumnName("description").HasMaxLength(500).IsUnicode();
            entity.Property(p => p.AudienceRating).HasColumnName("audience_rating").HasPrecision(4, 2);
            entity.Property(p => p.VoteCount).HasColumnName("vote_count");
            entity.Property(p => p.imageSource).HasColumnName("image_source").HasMaxLength(20).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
            entity.Property(p => p.imagePath).HasColumnName("image_path").HasMaxLength(300).IsUnicode();
            entity.Property(p => p.customImageId).HasColumnName("custom_image_id");
            entity.HasOne(p => p.attachedArtwork).WithMany().HasForeignKey(p => p.customImageId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_programs_custom_artwork");
            entity.HasIndex(p => p.customImageId).HasDatabaseName("IX_programs_custom_image_id");
            entity.Property(p => p.GenreId).HasColumnName("genre_id");
            entity.Property(p => p.SeriesId).HasColumnName("series_id");
            entity.Property(p => p.EpisodeNumber).HasColumnName("episode_number");
            entity.Property(p => p.SeasonNumber).HasColumnName("season_number");
            entity.Property(p => p.DurationMinutes).HasColumnName("duration_minutes");
            entity.Property(p => p.ExternalSource).HasColumnName("external_source").HasMaxLength(20).IsUnicode(false);
            entity.Property(p => p.ExternalId).HasColumnName("external_id");
            entity.Property(p => p.OriginalReleaseDate).HasColumnName("original_release_date").HasColumnType("date");

            // Many programmes belong to one genre. Restrict mirrors the SQL foreign key.
            entity.HasOne(p => p.Genre)
                .WithMany(g => g.Programmes)
                .HasForeignKey(p => p.GenreId)
                .OnDelete(DeleteBehavior.Restrict);

            // A programme may belong to one series (series_id can be NULL)
            entity.HasOne(p => p.Series)
                .WithMany(s => s.Programmes)
                .HasForeignKey(p => p.SeriesId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UserRecord>(entity =>
        {
            entity.ToTable("users", "dbo");
            entity.HasKey(u => u.UserId);

            entity.Property(u => u.UserId).HasColumnName("userid");
            entity.Property(u => u.Username).HasColumnName("username").HasMaxLength(100).IsUnicode(false).IsRequired();
            // Concurrency token: a save fails if another app changed the password after it was read.
            entity.Property(u => u.Password).HasColumnName("password").HasMaxLength(255).IsUnicode(false).IsRequired().IsConcurrencyToken();
            entity.Property(u => u.Role).HasColumnName("role").HasMaxLength(50).IsUnicode(false).IsRequired();
            entity.Property(u => u.Active).HasColumnName("active");
            entity.Property(u => u.CreationDate).HasColumnName("creation_date");
        });

        modelBuilder.Entity<Schedule>(entity =>
        {
            entity.ToTable("schedule", "dbo");
            entity.HasKey(s => s.ScheduleId);

            entity.Property(s => s.ScheduleId).HasColumnName("schedule_id");
            entity.Property(s => s.ChannelId).HasColumnName("channel_id");
            entity.Property(s => s.ProgrammeId).HasColumnName("program_id");
            entity.Property(s => s.BroadcastDate).HasColumnName("broadcast_date").HasColumnType("date");
            entity.Property(s => s.StartTime).HasColumnName("start_time").HasColumnType("time");
            entity.Property(s => s.EndTime).HasColumnName("end_time").HasColumnType("time");
            entity.Property(s => s.CreatedBy).HasColumnName("created_by");

            // Many schedule slots belong to one channel
            entity.HasOne(s => s.Channel)
                .WithMany()
                .HasForeignKey(s => s.ChannelId)
                .OnDelete(DeleteBehavior.Restrict);

            // Many schedule slots can show the same programme
            entity.HasOne(s => s.Programme)
                .WithMany()
                .HasForeignKey(s => s.ProgrammeId)
                .OnDelete(DeleteBehavior.Restrict);

            // Many schedule slots can be created by the same user
            entity.HasOne(s => s.Creator)
                .WithMany()
                .HasForeignKey(s => s.CreatedBy)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
