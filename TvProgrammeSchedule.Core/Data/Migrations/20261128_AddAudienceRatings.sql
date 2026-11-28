USE TvProgrammeSchedulingSystem;
GO
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;

    IF COL_LENGTH('dbo.programs', 'audience_rating') IS NULL
        ALTER TABLE dbo.programs ADD audience_rating decimal(4,2) NULL;
    IF COL_LENGTH('dbo.programs', 'vote_count') IS NULL
        ALTER TABLE dbo.programs ADD vote_count int NULL;
    IF COL_LENGTH('dbo.series', 'audience_rating') IS NULL
        ALTER TABLE dbo.series ADD audience_rating decimal(4,2) NULL;
    IF COL_LENGTH('dbo.series', 'vote_count') IS NULL
        ALTER TABLE dbo.series ADD vote_count int NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID('dbo.programs') AND name = 'CK_programs_audience_rating')
        EXEC sys.sp_executesql N'ALTER TABLE dbo.programs WITH CHECK ADD CONSTRAINT CK_programs_audience_rating CHECK (
            (vote_count IS NULL OR vote_count >= 0) AND
            (audience_rating IS NULL OR (audience_rating BETWEEN 0 AND 10 AND vote_count IS NOT NULL AND vote_count > 0)))';
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID('dbo.series') AND name = 'CK_series_audience_rating')
        EXEC sys.sp_executesql N'ALTER TABLE dbo.series WITH CHECK ADD CONSTRAINT CK_series_audience_rating CHECK (
            (vote_count IS NULL OR vote_count >= 0) AND
            (audience_rating IS NULL OR (audience_rating BETWEEN 0 AND 10 AND vote_count IS NOT NULL AND vote_count > 0)))';

    -- The team approved removal. Back up the old age-rating data before running this script.
    IF COL_LENGTH('dbo.programs', 'age_rating') IS NOT NULL
        ALTER TABLE dbo.programs DROP COLUMN age_rating;

    COMMIT TRANSACTION;
    PRINT 'ChannelGuru audience rating migration completed.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
