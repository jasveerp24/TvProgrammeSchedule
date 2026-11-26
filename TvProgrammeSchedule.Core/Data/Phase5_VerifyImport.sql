-- Phase 5 verification only. These SELECT statements do not modify the database.
USE TvProgrammeSchedulingSystem;
GO

-- Imported record counts, separated by film, episode and series.
SELECT
    (SELECT COUNT(*) FROM dbo.programs WHERE external_source = 'tmdb' AND series_id IS NULL) AS tmdbMovies,
    (SELECT COUNT(*) FROM dbo.programs WHERE external_source = 'tmdb' AND series_id IS NOT NULL) AS tmdbEpisodes,
    (SELECT COUNT(*) FROM dbo.series WHERE external_source = 'tmdb') AS tmdbSeries;

-- Check local IDs and genre relationships for the imported programmes.
SELECT TOP (50)
    p.program_id, p.title, p.external_id AS tmdbId,
    g.name AS channelGuruGenre, p.duration_minutes,
    p.original_release_date, p.series_id
FROM dbo.programs AS p
JOIN dbo.genres AS g ON p.genre_id = g.genre_id
WHERE p.external_source = 'tmdb'
ORDER BY p.program_id;

-- Imported series have no invented supplier licence windows.
SELECT series_id, series_name, external_id AS tmdbId,
    original_first_air_date, start_date, end_date
FROM dbo.series
WHERE external_source = 'tmdb'
ORDER BY series_id;

-- Verify episode-to-series relationships.
SELECT TOP (50)
    p.program_id, p.title, s.series_name,
    p.season_number, p.episode_number, p.external_id AS tmdbEpisodeId
FROM dbo.programs AS p
JOIN dbo.series AS s ON p.series_id = s.series_id
WHERE p.external_source = 'tmdb'
ORDER BY s.series_name, p.season_number, p.episode_number;

-- Every row in the following result should be absent.
SELECT p.program_id, p.title, p.duration_minutes
FROM dbo.programs AS p
WHERE p.external_source = 'tmdb'
  AND (p.duration_minutes NOT BETWEEN 1 AND 1439 OR p.original_release_date IS NULL);

-- Check for duplicate external identities. This should return zero rows.
SELECT external_source, external_id, CASE WHEN series_id IS NULL THEN 'movie' ELSE 'episode' END AS kind,
    COUNT(*) AS duplicateCount
FROM dbo.programs
WHERE external_source IS NOT NULL
GROUP BY external_source, external_id, CASE WHEN series_id IS NULL THEN 'movie' ELSE 'episode' END
HAVING COUNT(*) > 1;

-- Channel assignments must remain as before the import (compare with your backup counts).
SELECT COUNT(*) AS channelGenreAssignmentCount FROM dbo.channel_genres;

-- A newly imported genre may have no channel assignment; assignments are managed by the app.
SELECT g.genre_id, g.name, COUNT(cg.channel_id) AS assignedChannelCount
FROM dbo.genres AS g
LEFT JOIN dbo.channel_genres AS cg ON cg.genre_id = g.genre_id
WHERE EXISTS (SELECT 1 FROM dbo.programs AS p
              WHERE p.genre_id = g.genre_id AND p.external_source = 'tmdb')
GROUP BY g.genre_id, g.name
ORDER BY g.name;

-- Imported series whose episodes have invalid parent links should be absent.
SELECT p.program_id, p.series_id, p.title
FROM dbo.programs AS p
LEFT JOIN dbo.series AS s ON s.series_id = p.series_id
WHERE p.external_source = 'tmdb' AND p.series_id IS NOT NULL AND s.series_id IS NULL;
