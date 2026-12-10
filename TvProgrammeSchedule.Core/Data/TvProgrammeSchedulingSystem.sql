-- ChannelGuru: creates the TvProgrammeSchedulingSystem database, its tables and sample data.
-- Run once on a new install. It stops without changing anything if the tables already exist.
-- Tommy is a shared demo Admin account for coursework testing only.
IF DB_ID('TvProgrammeSchedulingSystem') IS NULL
    CREATE DATABASE TvProgrammeSchedulingSystem;
GO
USE TvProgrammeSchedulingSystem;
GO
-- The filtered (WHERE) indexes below need this ON; sqlcmd turns it off by default.
SET QUOTED_IDENTIFIER ON;
-- If any statement fails, everything below is undone.
SET XACT_ABORT ON;

IF DB_NAME() <> 'TvProgrammeSchedulingSystem' OR EXISTS (SELECT 1 FROM sys.tables)
    THROW 50000, 'Run this only on a new, empty TvProgrammeSchedulingSystem database.', 1;

BEGIN TRANSACTION;

CREATE TABLE dbo.channels (
    channel_id  int IDENTITY PRIMARY KEY,
    name        varchar(100) NOT NULL CONSTRAINT UQ_channels_name UNIQUE,
    channel_num int          NOT NULL CONSTRAINT UQ_channels_num  UNIQUE,
    timezone    varchar(50)  NOT NULL
);

CREATE TABLE dbo.genres (
    genre_id    int IDENTITY PRIMARY KEY,
    name        varchar(100) NOT NULL CONSTRAINT UQ_genres_name UNIQUE,
    description varchar(255) NULL
);

CREATE TABLE dbo.custom_artwork (
    image_id int IDENTITY PRIMARY KEY,
    image_data varbinary(max) NOT NULL,
    content_type varchar(50) NOT NULL,
    created_at_utc datetime2(7) NOT NULL,
    CONSTRAINT CK_custom_artwork_data CHECK (DATALENGTH(image_data) BETWEEN 1 AND 5242880 AND content_type IN ('image/jpeg', 'image/png'))
);

-- start_date/end_date = the supplier's licence window; "active" is calculated from it, not stored
CREATE TABLE dbo.series (
    series_id   int IDENTITY PRIMARY KEY,
    series_name nvarchar(150) NOT NULL,
    description nvarchar(500) NULL,
    start_date  date NULL,
    end_date    date NULL,
    external_source varchar(20) NULL,
    external_id int NULL,
    original_first_air_date date NULL,
    audience_rating decimal(4,2) NULL,
    vote_count int NULL,
    image_source varchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    image_path nvarchar(300) NULL,
    custom_image_id int NULL,
    primary_genre_id int NULL,
    CONSTRAINT FK_series_custom_artwork FOREIGN KEY (custom_image_id) REFERENCES dbo.custom_artwork(image_id),
    CONSTRAINT FK_series_primary_genre FOREIGN KEY (primary_genre_id) REFERENCES dbo.genres(genre_id),
    CONSTRAINT CK_series_artwork CHECK (
        (image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'tmdb' AND image_path IS NOT NULL AND LEN(image_path) > 1 AND LEFT(image_path, 1) = '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'default' AND image_path IS NOT NULL AND LEN(image_path) > 0 AND LEFT(image_path, 1) <> '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'custom' AND image_path IS NULL AND custom_image_id IS NOT NULL AND custom_image_id > 0)
    ),
    CONSTRAINT CK_series_audience_rating CHECK (
        (vote_count IS NULL OR vote_count >= 0) AND
        (audience_rating IS NULL OR (audience_rating BETWEEN 0 AND 10 AND vote_count IS NOT NULL AND vote_count > 0))
    ),
    CONSTRAINT CK_series_external_identity CHECK (
        (external_source IS NULL AND external_id IS NULL) OR
        (external_source IS NOT NULL AND external_id IS NOT NULL AND
         LEN(LTRIM(RTRIM(external_source))) > 0 AND external_id > 0)
    ),
    CONSTRAINT CK_series_dates CHECK (start_date IS NULL OR end_date IS NULL OR end_date >= start_date)
);
CREATE INDEX IX_series_custom_image_id ON dbo.series(custom_image_id);
CREATE INDEX IX_series_primary_genre_id ON dbo.series(primary_genre_id);

-- Prevent a provider's series being imported twice.
CREATE UNIQUE INDEX UQ_series_external_identity
    ON dbo.series(external_source, external_id)
    WHERE external_source IS NOT NULL;

-- Passwords are PBKDF2-SHA256 hashes in the format PBKDF2-SHA256-v1$600000$salt$hash
CREATE TABLE dbo.users (
    userid        int IDENTITY PRIMARY KEY,
    username      varchar(100) NOT NULL CONSTRAINT UQ_users_username UNIQUE,
    password      varchar(255) NOT NULL,
    role          varchar(50)  NOT NULL CONSTRAINT CK_users_role CHECK (role IN ('Viewer', 'Scheduler', 'Admin')),
    creation_date datetime     NOT NULL CONSTRAINT DF_users_creation_date DEFAULT GETDATE(),
    active        bit          NOT NULL CONSTRAINT DF_users_active DEFAULT 1
);

-- A film has series_id NULL; an episode points to its series. Air dates live only in dbo.schedule.
CREATE TABLE dbo.programs (
    program_id     int IDENTITY PRIMARY KEY,
    title          nvarchar(150) NOT NULL,
    description    nvarchar(500) NULL,
    genre_id       int NOT NULL CONSTRAINT FK_programs_genres REFERENCES dbo.genres(genre_id),
    series_id      int NULL     CONSTRAINT FK_programs_series REFERENCES dbo.series(series_id),
    episode_number int NULL,
    season_number  int NULL,
    -- Running time of the film or episode; a broadcast's end time is its start time plus this
    duration_minutes int NOT NULL,
    external_source varchar(20) NULL,
    external_id int NULL,
    original_release_date date NULL,
    audience_rating decimal(4,2) NULL,
    vote_count int NULL,
    image_source varchar(20) COLLATE Latin1_General_100_BIN2 NULL,
    image_path nvarchar(300) NULL,
    custom_image_id int NULL,
    CONSTRAINT FK_programs_custom_artwork FOREIGN KEY (custom_image_id) REFERENCES dbo.custom_artwork(image_id),
    CONSTRAINT CK_programs_artwork CHECK (
        (image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'tmdb' AND image_path IS NOT NULL AND LEN(image_path) > 1 AND LEFT(image_path, 1) = '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'default' AND image_path IS NOT NULL AND LEN(image_path) > 0 AND LEFT(image_path, 1) <> '/' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = 'custom' AND image_path IS NULL AND custom_image_id IS NOT NULL AND custom_image_id > 0)
    ),
    CONSTRAINT CK_programs_audience_rating CHECK (
        (vote_count IS NULL OR vote_count >= 0) AND
        (audience_rating IS NULL OR (audience_rating BETWEEN 0 AND 10 AND vote_count IS NOT NULL AND vote_count > 0))
    ),
    CONSTRAINT CK_programs_external_identity CHECK (
        (external_source IS NULL AND external_id IS NULL) OR
        (external_source IS NOT NULL AND external_id IS NOT NULL AND
         LEN(LTRIM(RTRIM(external_source))) > 0 AND external_id > 0)
    ),
    CONSTRAINT CK_programs_duration        CHECK (duration_minutes BETWEEN 1 AND 1439),
    CONSTRAINT CK_programs_numbers         CHECK (episode_number >= 1 AND season_number >= 1),
    CONSTRAINT CK_programs_film_no_episode CHECK (series_id IS NOT NULL OR (episode_number IS NULL AND season_number IS NULL))
);
CREATE INDEX IX_programs_custom_image_id ON dbo.programs(custom_image_id);
-- Movie IDs and episode IDs belong to different TMDB namespaces.
-- A programme with no series is a film; otherwise it is an episode.
CREATE UNIQUE INDEX UQ_programs_external_movies
    ON dbo.programs(external_source, external_id)
    WHERE external_source IS NOT NULL AND series_id IS NULL;
CREATE UNIQUE INDEX UQ_programs_external_episodes
    ON dbo.programs(external_source, external_id)
    WHERE external_source IS NOT NULL AND series_id IS NOT NULL;
CREATE INDEX IX_programs_genre_id  ON dbo.programs(genre_id);
CREATE INDEX IX_programs_series_id ON dbo.programs(series_id);
-- Same episode can't be added twice to a series. Filtered, because films (all NULLs) would otherwise clash.
CREATE UNIQUE INDEX UQ_programs_episode ON dbo.programs(series_id, season_number, episode_number)
    WHERE series_id IS NOT NULL;

-- Overlaps and the series licence window are checked in ScheduleService (they need other rows/tables).
CREATE TABLE dbo.schedule (
    schedule_id    int IDENTITY PRIMARY KEY,
    channel_id     int  NOT NULL CONSTRAINT FK_schedule_channels REFERENCES dbo.channels(channel_id),
    program_id     int  NOT NULL CONSTRAINT FK_schedule_programs REFERENCES dbo.programs(program_id),
    broadcast_date date NOT NULL,
    start_time     time NOT NULL,
    end_time       time NOT NULL,
    created_by     int  NOT NULL CONSTRAINT FK_schedule_users REFERENCES dbo.users(userid),
    CONSTRAINT UQ_schedule_slot  UNIQUE (channel_id, broadcast_date, start_time),
    -- end_time before start_time = the broadcast runs past midnight and ends the next day (24/7 scheduling)
    CONSTRAINT CK_schedule_times CHECK (end_time <> start_time)
);

CREATE TABLE dbo.channel_genres (
    channel_id int NOT NULL,
    genre_id int NOT NULL,
    CONSTRAINT PK_channel_genres PRIMARY KEY (channel_id, genre_id),
    CONSTRAINT FK_channel_genres_channels FOREIGN KEY (channel_id)
        REFERENCES dbo.channels(channel_id) ON DELETE CASCADE,
    CONSTRAINT FK_channel_genres_genres FOREIGN KEY (genre_id)
        REFERENCES dbo.genres(genre_id) ON DELETE CASCADE
);
CREATE INDEX IX_channel_genres_genre_id ON dbo.channel_genres(genre_id);

CREATE TABLE dbo.seed_history (
    dataset_version nvarchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    manifest_hash varchar(64) NOT NULL,
    completed_at_utc datetime2(7) NOT NULL,
    movie_count int NOT NULL,
    series_count int NOT NULL,
    episode_count int NOT NULL,
    added_movies int NOT NULL,
    added_series int NOT NULL,
    added_episodes int NOT NULL,
    CONSTRAINT PK_seed_history PRIMARY KEY (dataset_version),
    CONSTRAINT CK_seed_history_counts CHECK (
        movie_count >= 0 AND series_count >= 0 AND episode_count >= 0 AND
        added_movies BETWEEN 0 AND movie_count AND
        added_series BETWEEN 0 AND series_count AND
        added_episodes BETWEEN 0 AND episode_count
    )
);

-- Sample data, parents first
SET IDENTITY_INSERT dbo.channels ON;
INSERT dbo.channels (channel_id, name, channel_num, timezone) VALUES (3, 'MBC6', 6, 'UTC+6');
SET IDENTITY_INSERT dbo.channels OFF;

SET IDENTITY_INSERT dbo.genres ON;
INSERT dbo.genres (genre_id, name, description) VALUES
    (1, 'Action', 'Fast-paced stories built around conflict and stunts'),
    (2, 'Crime',  'Stories about criminals, detectives and the law');
SET IDENTITY_INSERT dbo.genres OFF;

SET IDENTITY_INSERT dbo.series ON;
INSERT dbo.series (series_id, series_name, description, start_date, end_date) VALUES
    (2, 'Breaking Bad', 'A chemistry teacher turns to crime', '2026-11-12', '2026-12-12'),
    (3, 'The Office',   'Workplace comedy',                   '2025-08-11', '2026-12-10');
SET IDENTITY_INSERT dbo.series OFF;

SET IDENTITY_INSERT dbo.users ON;
INSERT dbo.users (userid, username, password, role, creation_date, active) VALUES
    (6, 'Tommy', 'PBKDF2-SHA256-v1$600000$ugaQxHHDQA8MvmR9dqE2wA==$Zs6BokwjPEW39J3mAoOg2ynH+qY7PXUEAJ6RObL7Hj4=', 'Admin', '2026-11-12T15:05:03.830', 1);
SET IDENTITY_INSERT dbo.users OFF;

SET IDENTITY_INSERT dbo.programs ON;
INSERT dbo.programs (program_id, title, description, genre_id, series_id, episode_number, season_number, duration_minutes) VALUES
    (3, 'Pilot',             'Walter makes a life-changing decision', 2, 2,    1,    1,    58),
    (4, 'Cat''s in the Bag', 'Walter and Jesse deal with the fallout', 2, 2,    2,    1,    48),
    (5, 'The Batman',        'Batman investigates a serial killer', 1, NULL, NULL, NULL, 170);
SET IDENTITY_INSERT dbo.programs OFF;

SET IDENTITY_INSERT dbo.schedule ON;
INSERT dbo.schedule (schedule_id, channel_id, program_id, broadcast_date, start_time, end_time, created_by) VALUES
    (1, 3, 3, '2026-11-20', '20:00', '20:58', 6),
    (2, 3, 4, '2026-11-27', '20:00', '20:48', 6),
    (3, 3, 5, '2026-11-20', '23:00', '01:50', 6);  -- 2h50, runs past midnight into 21 Nov
SET IDENTITY_INSERT dbo.schedule OFF;

COMMIT TRANSACTION;
PRINT 'ChannelGuru database created. Sign in as the Tommy demo Admin.';
GO
