-- Select the existing ChannelGuru database in SSMS before running this script.
-- Stops on the wrong database or an incomplete pre-Sprint-6 schema.
SET NOCOUNT ON;
-- The filtered indexes need this ON; sqlcmd turns it off by default.
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
IF @@TRANCOUNT <> 0
    THROW 50000, 'Run this upgrade without an existing transaction.', 1;
IF DB_NAME() IN ('master', 'model', 'msdb', 'tempdb')
    THROW 50000, 'Select your existing ChannelGuru database first.', 1;
IF OBJECT_ID('dbo.programs', 'U') IS NULL OR OBJECT_ID('dbo.series', 'U') IS NULL
    OR OBJECT_ID('dbo.genres', 'U') IS NULL OR OBJECT_ID('dbo.schedule', 'U') IS NULL
    OR OBJECT_ID('dbo.seed_history', 'U') IS NULL
    OR COL_LENGTH('dbo.programs', 'external_source') IS NULL
    OR COL_LENGTH('dbo.series', 'external_source') IS NULL
    THROW 50000, 'The expected ChannelGuru catalogue schema was not found.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID('dbo.custom_artwork', 'U') IS NULL
        EXEC(N'CREATE TABLE dbo.custom_artwork (
    image_id int IDENTITY PRIMARY KEY,
    image_data varbinary(max) NOT NULL,
    content_type varchar(50) NOT NULL,
    created_at_utc datetime2(7) NOT NULL,
    CONSTRAINT CK_custom_artwork_data CHECK (DATALENGTH(image_data) BETWEEN 1 AND 5242880 AND content_type IN (''image/jpeg'', ''image/png''))
);');
    IF COL_LENGTH('dbo.series', 'image_source') IS NULL
        ALTER TABLE dbo.series ADD image_source varchar(20) COLLATE Latin1_General_100_BIN2 NULL;
    IF COL_LENGTH('dbo.series', 'image_path') IS NULL
        ALTER TABLE dbo.series ADD image_path nvarchar(300) NULL;
    IF COL_LENGTH('dbo.series', 'custom_image_id') IS NULL
        ALTER TABLE dbo.series ADD custom_image_id int NULL;
    IF COL_LENGTH('dbo.series', 'primary_genre_id') IS NULL
        ALTER TABLE dbo.series ADD primary_genre_id int NULL;
    IF OBJECT_ID('dbo.FK_series_custom_artwork', 'F') IS NULL
        EXEC(N'ALTER TABLE dbo.series WITH CHECK ADD CONSTRAINT FK_series_custom_artwork FOREIGN KEY (custom_image_id) REFERENCES dbo.custom_artwork(image_id)');
    EXEC(N'ALTER TABLE dbo.series WITH CHECK CHECK CONSTRAINT FK_series_custom_artwork');
    IF OBJECT_ID('dbo.FK_series_primary_genre', 'F') IS NULL
        EXEC(N'ALTER TABLE dbo.series WITH CHECK ADD CONSTRAINT FK_series_primary_genre FOREIGN KEY (primary_genre_id) REFERENCES dbo.genres(genre_id)');
    EXEC(N'ALTER TABLE dbo.series WITH CHECK CHECK CONSTRAINT FK_series_primary_genre');
    IF OBJECT_ID('dbo.CK_series_artwork', 'C') IS NULL
        EXEC(N'ALTER TABLE dbo.series WITH CHECK ADD CONSTRAINT CK_series_artwork CHECK ((image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = ''tmdb'' AND image_path IS NOT NULL AND LEN(image_path) > 1 AND LEFT(image_path, 1) = ''/'' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = ''default'' AND image_path IS NOT NULL AND LEN(image_path) > 0 AND LEFT(image_path, 1) <> ''/'' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = ''custom'' AND image_path IS NULL AND custom_image_id IS NOT NULL AND custom_image_id > 0))');
    EXEC(N'ALTER TABLE dbo.series WITH CHECK CHECK CONSTRAINT CK_series_artwork');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.series') AND name = 'IX_series_custom_image_id')
        EXEC(N'CREATE INDEX IX_series_custom_image_id ON dbo.series(custom_image_id)');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.series') AND name = 'IX_series_primary_genre_id')
        EXEC(N'CREATE INDEX IX_series_primary_genre_id ON dbo.series(primary_genre_id)');
    IF COL_LENGTH('dbo.programs', 'image_source') IS NULL
        ALTER TABLE dbo.programs ADD image_source varchar(20) COLLATE Latin1_General_100_BIN2 NULL;
    IF COL_LENGTH('dbo.programs', 'image_path') IS NULL
        ALTER TABLE dbo.programs ADD image_path nvarchar(300) NULL;
    IF COL_LENGTH('dbo.programs', 'custom_image_id') IS NULL
        ALTER TABLE dbo.programs ADD custom_image_id int NULL;
    IF OBJECT_ID('dbo.FK_programs_custom_artwork', 'F') IS NULL
        EXEC(N'ALTER TABLE dbo.programs WITH CHECK ADD CONSTRAINT FK_programs_custom_artwork FOREIGN KEY (custom_image_id) REFERENCES dbo.custom_artwork(image_id)');
    EXEC(N'ALTER TABLE dbo.programs WITH CHECK CHECK CONSTRAINT FK_programs_custom_artwork');
    IF OBJECT_ID('dbo.CK_programs_artwork', 'C') IS NULL
        EXEC(N'ALTER TABLE dbo.programs WITH CHECK ADD CONSTRAINT CK_programs_artwork CHECK ((image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = ''tmdb'' AND image_path IS NOT NULL AND LEN(image_path) > 1 AND LEFT(image_path, 1) = ''/'' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = ''default'' AND image_path IS NOT NULL AND LEN(image_path) > 0 AND LEFT(image_path, 1) <> ''/'' AND custom_image_id IS NULL) OR
        (image_source IS NOT NULL AND image_source = ''custom'' AND image_path IS NULL AND custom_image_id IS NOT NULL AND custom_image_id > 0))');
    EXEC(N'ALTER TABLE dbo.programs WITH CHECK CHECK CONSTRAINT CK_programs_artwork');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.programs') AND name = 'IX_programs_custom_image_id')
        EXEC(N'CREATE INDEX IX_programs_custom_image_id ON dbo.programs(custom_image_id)');
    EXEC(N';WITH unanimousGenres AS
(
    SELECT series_id, MIN(genre_id) AS genre_id
    FROM dbo.programs
    WHERE series_id IS NOT NULL
    GROUP BY series_id
    HAVING COUNT(DISTINCT genre_id) = 1
)
UPDATE s SET primary_genre_id = g.genre_id
FROM dbo.series AS s
JOIN unanimousGenres AS g ON g.series_id = s.series_id
WHERE s.primary_genre_id IS NULL AND s.external_source = ''none'';');
    COMMIT TRANSACTION;
    PRINT 'Phase 9.2 image storage upgrade complete. Existing rows preserved.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
