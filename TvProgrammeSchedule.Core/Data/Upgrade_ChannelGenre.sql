-- Run against the same instance/database as appsettings.json. Safe to run again.
USE TvProgrammeSchedulingSystem;
GO
SET XACT_ABORT ON;
GO
IF OBJECT_ID(N'dbo.channels', N'U') IS NULL OR OBJECT_ID(N'dbo.genres', N'U') IS NULL
    THROW 50001, 'Create the existing application tables before running this upgrade.', 1;
GO
IF OBJECT_ID(N'dbo.channel_genres', N'U') IS NULL
BEGIN
    BEGIN TRANSACTION;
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
    COMMIT TRANSACTION;
END;
GO
