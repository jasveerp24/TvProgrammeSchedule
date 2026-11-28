USE TvProgrammeSchedulingSystem;
GO

SELECT COL_LENGTH('dbo.programs', 'age_rating') AS oldAgeRatingColumn,
       COL_LENGTH('dbo.programs', 'audience_rating') AS programmeRatingColumn,
       COL_LENGTH('dbo.programs', 'vote_count') AS programmeVoteCountColumn,
       COL_LENGTH('dbo.series', 'audience_rating') AS seriesRatingColumn,
       COL_LENGTH('dbo.series', 'vote_count') AS seriesVoteCountColumn;

SELECT 'Movies' AS recordType, COUNT(*) AS total, COUNT(audience_rating) AS rated,
       COUNT(*) - COUNT(audience_rating) AS unrated
FROM dbo.programs WHERE external_source = 'tmdb' AND series_id IS NULL
UNION ALL
SELECT 'Episodes', COUNT(*), COUNT(audience_rating), COUNT(*) - COUNT(audience_rating)
FROM dbo.programs WHERE external_source = 'tmdb' AND series_id IS NOT NULL
UNION ALL
SELECT 'Series', COUNT(*), COUNT(audience_rating), COUNT(*) - COUNT(audience_rating)
FROM dbo.series WHERE external_source = 'tmdb';

SELECT program_id, title, duration_minutes, series_id, external_id, audience_rating, vote_count
FROM dbo.programs WHERE external_source = 'tmdb' ORDER BY audience_rating DESC, program_id;
SELECT series_id, series_name, start_date, end_date, external_id, audience_rating, vote_count
FROM dbo.series WHERE external_source = 'tmdb' ORDER BY audience_rating DESC, series_id;

SELECT 'programs' AS tableName, COUNT(*) AS rowCount FROM dbo.programs
UNION ALL SELECT 'series', COUNT(*) FROM dbo.series
UNION ALL SELECT 'schedule', COUNT(*) FROM dbo.schedule
UNION ALL SELECT 'channel_genres', COUNT(*) FROM dbo.channel_genres
UNION ALL SELECT 'seed_history', COUNT(*) FROM dbo.seed_history;

SELECT name, is_disabled, is_not_trusted FROM sys.check_constraints
WHERE name IN ('CK_programs_audience_rating', 'CK_series_audience_rating');
