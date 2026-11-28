-- Read-only checks after installing a dataset.
USE TvProgrammeSchedulingSystem;
GO
SELECT dataset_version, manifest_hash, completed_at_utc,
       movie_count, series_count, episode_count,
       added_movies, added_series, added_episodes
FROM dbo.seed_history
ORDER BY completed_at_utc;

SELECT 'TMDB movies' AS recordType, COUNT(*) AS total
FROM dbo.programs WHERE external_source = 'tmdb' AND series_id IS NULL
UNION ALL
SELECT 'TMDB episodes', COUNT(*) FROM dbo.programs
WHERE external_source = 'tmdb' AND series_id IS NOT NULL
UNION ALL
SELECT 'TMDB series', COUNT(*) FROM dbo.series WHERE external_source = 'tmdb'
UNION ALL
SELECT 'All schedules', COUNT(*) FROM dbo.schedule
UNION ALL
SELECT 'All channel-genre assignments', COUNT(*) FROM dbo.channel_genres;
