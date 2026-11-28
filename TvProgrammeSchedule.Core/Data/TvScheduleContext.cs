using Microsoft.EntityFrameworkCore;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Data;

public class TvScheduleContext : DbContext
{
    public TvScheduleContext(
        DbContextOptions<TvScheduleContext> options)
        : base(options)
    {
    }

    public DbSet<ChannelGenre> ChannelGenres => Set<ChannelGenre>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<Channel> Channels => Set<Channel>();
    public DbSet<Series> SeriesList => Set<Series>();
    public DbSet<Programme> Programmes => Set<Programme>();
    public DbSet<UserRecord> Users => Set<UserRecord>();
    public DbSet<Schedule> Schedules => Set<Schedule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ChannelGenre>(entity =>
        {
            entity.ToTable("channel_genres", "dbo");

            entity.HasKey(link => new
            {
                link.ChannelId,
                link.GenreId
            });

            entity.Property(link => link.ChannelId)
                .HasColumnName("channel_id");

            entity.Property(link => link.GenreId)
                .HasColumnName("genre_id");

            entity.HasOne(link => link.Channel)
                .WithMany()
                .HasForeignKey(link => link.ChannelId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(link => link.Genre)
                .WithMany()
                .HasForeignKey(link => link.GenreId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Genre>(entity =>
        {
            entity.ToTable("genres", "dbo");
            entity.HasKey(genre => genre.GenreId);

            entity.Property(genre => genre.GenreId)
                .HasColumnName("genre_id");

            entity.Property(genre => genre.Name)
                .HasColumnName("name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(genre => genre.Description)
                .HasColumnName("description")
                .HasMaxLength(255);
        });

        modelBuilder.Entity<Channel>(entity =>
        {
            entity.ToTable("channels", "dbo");
            entity.HasKey(channel => channel.ChannelId);

            entity.Property(channel => channel.ChannelId)
                .HasColumnName("channel_id");

            entity.Property(channel => channel.Name)
                .HasColumnName("name")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(channel => channel.ChannelNum)
                .HasColumnName("channel_num");

            entity.Property(channel => channel.Timezone)
                .HasColumnName("timezone")
                .HasMaxLength(50)
                .IsRequired();
        });

        modelBuilder.Entity<Series>(entity =>
        {
            entity.ToTable("series", "dbo");
            entity.HasKey(series => series.SeriesId);

            entity.Property(series => series.SeriesId)
                .HasColumnName("series_id");

            entity.Property(series => series.SeriesName)
                .HasColumnName("series_name")
                .IsRequired();

            entity.Property(series => series.Description)
                .HasColumnName("description");

            entity.Property(series => series.StartDate)
                .HasColumnName("start_date");

            entity.Property(series => series.EndDate)
                .HasColumnName("end_date");
        });

        modelBuilder.Entity<Programme>(entity =>
        {
            entity.ToTable("programs", "dbo");
            entity.HasKey(programme => programme.ProgrammeId);

            entity.Property(programme => programme.ProgrammeId)
                .HasColumnName("program_id");

            entity.Property(programme => programme.Title)
                .HasColumnName("title")
                .IsRequired();

            entity.Property(programme => programme.Description)
                .HasColumnName("description");

            entity.Property(programme => programme.AgeRating)
                .HasColumnName("age_rating");

            entity.Property(programme => programme.GenreId)
                .HasColumnName("genre_id");

            entity.Property(programme => programme.SeriesId)
                .HasColumnName("series_id");

            entity.Property(programme => programme.EpisodeNumber)
                .HasColumnName("episode_number");

            entity.Property(programme => programme.SeasonNumber)
                .HasColumnName("season_number");

            entity.Property(programme => programme.DurationMinutes)
                .HasColumnName("duration_minutes");

            entity.HasOne(programme => programme.Genre)
                .WithMany(genre => genre.Programmes)
                .HasForeignKey(programme => programme.GenreId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(programme => programme.Series)
                .WithMany(series => series.Programmes)
                .HasForeignKey(programme => programme.SeriesId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UserRecord>(entity =>
        {
            entity.ToTable("users", "dbo");
            entity.HasKey(user => user.UserId);

            entity.Property(user => user.UserId)
                .HasColumnName("userid");

            entity.Property(user => user.Username)
                .HasColumnName("username")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(user => user.Password)
                .HasColumnName("password")
                .HasMaxLength(255)
                .IsRequired()
                .IsConcurrencyToken();

            entity.Property(user => user.Role)
                .HasColumnName("role")
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(user => user.Active)
                .HasColumnName("active");

            entity.Property(user => user.CreationDate)
                .HasColumnName("creation_date");
        });

        modelBuilder.Entity<Schedule>(entity =>
        {
            entity.ToTable("schedule", "dbo");
            entity.HasKey(schedule => schedule.ScheduleId);

            entity.Property(schedule => schedule.ScheduleId)
                .HasColumnName("schedule_id");

            entity.Property(schedule => schedule.ChannelId)
                .HasColumnName("channel_id");

            entity.Property(schedule => schedule.ProgrammeId)
                .HasColumnName("program_id");

            entity.Property(schedule => schedule.BroadcastDate)
                .HasColumnName("broadcast_date")
                .HasColumnType("date");

            entity.Property(schedule => schedule.StartTime)
                .HasColumnName("start_time")
                .HasColumnType("time");

            entity.Property(schedule => schedule.EndTime)
                .HasColumnName("end_time")
                .HasColumnType("time");

            entity.Property(schedule => schedule.CreatedBy)
                .HasColumnName("created_by");

            entity.HasOne(schedule => schedule.Channel)
                .WithMany()
                .HasForeignKey(schedule => schedule.ChannelId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(schedule => schedule.Programme)
                .WithMany()
                .HasForeignKey(schedule => schedule.ProgrammeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(schedule => schedule.Creator)
                .WithMany()
                .HasForeignKey(schedule => schedule.CreatedBy)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
