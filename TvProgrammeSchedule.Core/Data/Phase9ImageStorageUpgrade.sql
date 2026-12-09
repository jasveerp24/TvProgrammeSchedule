SELECT DB_NAME() AS currentDatabase;
SELECT name FROM sys.databases WHERE name LIKE 'TvProgramme%';
SELECT COUNT(*) AS tableCount FROM sys.tables;