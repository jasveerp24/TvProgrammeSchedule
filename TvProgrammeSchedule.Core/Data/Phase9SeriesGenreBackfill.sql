-- Optional data-only correction for databases already upgraded in Phase 9.2.
-- The filtered indexes need this ON; sqlcmd turns it off by default.
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
IF @@TRANCOUNT <> 0
    THROW 50000, 'Run this correction without an existing transaction.', 1;
IF DB_NAME() IN ('master', 'model', 'msdb', 'tempdb') OR COL_LENGTH('dbo.series','primary_genre_id') IS NULL
    THROW 50000, 'Select the upgraded ChannelGuru database first.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
;WITH unanimousGenres AS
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
WHERE s.primary_genre_id IS NULL AND s.external_source = 'tmdb';
    SELECT @@ROWCOUNT AS series_updated;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
