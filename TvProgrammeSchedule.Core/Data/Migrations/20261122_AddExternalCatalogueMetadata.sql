-- Phase 4: additive catalogue metadata migration for the existing SQL Server database.
-- Does not DROP tables, remove rows, change identities or alter scheduling constraints.
-- Take a backup and execute in SSMS against the intended local database.
USE TvProgrammeSchedulingSystem;
GO

-- Required session settings for filtered unique indexes.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID('dbo.programs', 'U') IS NULL OR OBJECT_ID('dbo.series', 'U') IS NULL
    BEGIN
        THROW 51000, 'Expected the existing ChannelGuru programs and series tables.', 1;
    END;

    IF COL_LENGTH('dbo.programs', 'duration_minutes') IS NULL
    BEGIN
        THROW 51001, 'Apply the existing ChannelGuru duration schema before this migration.', 1;
    END;

    -- Preserve existing text while supporting international titles and descriptions.
    IF EXISTS (SELECT 1 FROM sys.columns c JOIN sys.types t ON c.user_type_id = t.user_type_id
               WHERE c.object_id = OBJECT_ID('dbo.programs') AND c.name = 'title' AND t.name = 'varchar')
        ALTER TABLE dbo.programs ALTER COLUMN title nvarchar(150) NOT NULL;

    IF EXISTS (SELECT 1 FROM sys.columns c JOIN sys.types t ON c.user_type_id = t.user_type_id
               WHERE c.object_id = OBJECT_ID('dbo.programs') AND c.name = 'description' AND t.name = 'varchar')
        ALTER TABLE dbo.programs ALTER COLUMN description nvarchar(500) NULL;

    IF EXISTS (SELECT 1 FROM sys.columns c JOIN sys.types t ON c.user_type_id = t.user_type_id
               WHERE c.object_id = OBJECT_ID('dbo.series') AND c.name = 'series_name' AND t.name = 'varchar')
        ALTER TABLE dbo.series ALTER COLUMN series_name nvarchar(150) NOT NULL;

    IF EXISTS (SELECT 1 FROM sys.columns c JOIN sys.types t ON c.user_type_id = t.user_type_id
               WHERE c.object_id = OBJECT_ID('dbo.series') AND c.name = 'description' AND t.name = 'varchar')
        ALTER TABLE dbo.series ALTER COLUMN description nvarchar(500) NULL;

    IF COL_LENGTH('dbo.programs', 'external_source') IS NULL
        ALTER TABLE dbo.programs ADD external_source varchar(20) NULL;

    IF COL_LENGTH('dbo.programs', 'external_id') IS NULL
        ALTER TABLE dbo.programs ADD external_id int NULL;

    IF COL_LENGTH('dbo.programs', 'original_release_date') IS NULL
        ALTER TABLE dbo.programs ADD original_release_date date NULL;

    IF COL_LENGTH('dbo.series', 'external_source') IS NULL
        ALTER TABLE dbo.series ADD external_source varchar(20) NULL;

    IF COL_LENGTH('dbo.series', 'external_id') IS NULL
        ALTER TABLE dbo.series ADD external_id int NULL;

    IF COL_LENGTH('dbo.series', 'original_first_air_date') IS NULL
        ALTER TABLE dbo.series ADD original_first_air_date date NULL;

    -- Run constraints in a separate compilation scope after adding their columns.
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
                   WHERE name = 'CK_programs_external_identity' AND parent_object_id = OBJECT_ID('dbo.programs'))
    BEGIN
        EXEC sys.sp_executesql N'
            ALTER TABLE dbo.programs ADD CONSTRAINT CK_programs_external_identity CHECK (
                (external_source IS NULL AND external_id IS NULL) OR
                (external_source IS NOT NULL AND external_id IS NOT NULL AND
                 LEN(LTRIM(RTRIM(external_source))) > 0 AND external_id > 0)
            );';
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
                   WHERE name = 'CK_series_external_identity' AND parent_object_id = OBJECT_ID('dbo.series'))
    BEGIN
        EXEC sys.sp_executesql N'
            ALTER TABLE dbo.series ADD CONSTRAINT CK_series_external_identity CHECK (
                (external_source IS NULL AND external_id IS NULL) OR
                (external_source IS NOT NULL AND external_id IS NOT NULL AND
                 LEN(LTRIM(RTRIM(external_source))) > 0 AND external_id > 0)
            );';
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE name = 'UQ_series_external_identity' AND object_id = OBJECT_ID('dbo.series'))
    BEGIN
        EXEC sys.sp_executesql N'
            CREATE UNIQUE INDEX UQ_series_external_identity
                ON dbo.series(external_source, external_id)
                WHERE external_source IS NOT NULL;';
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE name = 'UQ_programs_external_movies' AND object_id = OBJECT_ID('dbo.programs'))
    BEGIN
        EXEC sys.sp_executesql N'
            CREATE UNIQUE INDEX UQ_programs_external_movies
                ON dbo.programs(external_source, external_id)
                WHERE external_source IS NOT NULL AND series_id IS NULL;';
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes
                   WHERE name = 'UQ_programs_external_episodes' AND object_id = OBJECT_ID('dbo.programs'))
    BEGIN
        EXEC sys.sp_executesql N'
            CREATE UNIQUE INDEX UQ_programs_external_episodes
                ON dbo.programs(external_source, external_id)
                WHERE external_source IS NOT NULL AND series_id IS NOT NULL;';
    END;

    COMMIT TRANSACTION;
    PRINT 'ChannelGuru Phase 4 metadata migration completed.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
