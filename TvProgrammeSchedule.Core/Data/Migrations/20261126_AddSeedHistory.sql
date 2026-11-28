-- Adds version tracking without changing existing catalogue records.
USE TvProgrammeSchedulingSystem;
GO
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'dbo.seed_history', N'U') IS NULL
    BEGIN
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
    END;
    COMMIT TRANSACTION;
    PRINT 'ChannelGuru seed history migration completed.';
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
