using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace TvProgrammeSchedule.Tests;

[TestClass]
[DoNotParallelize]
public class ArtworkSqlUpgradeTests
{
    [TestMethod]
    public async Task upgradePreservesExistingRecordsAndCanRunTwice()
    {
        string? testServer = Environment.GetEnvironmentVariable("TVSCHEDULE_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(testServer))
        {
            Assert.Inconclusive("Set TVSCHEDULE_TEST_SQLSERVER to a SQL Server test connection.");
            return;
        }

        string upgrade = findUpgradeScript();
        string databaseName = "ChannelGuruArtworkTest_" + Guid.NewGuid().ToString("N");
        var builder = new SqlConnectionStringBuilder(testServer) { InitialCatalog = "master" };
        await using var master = new SqlConnection(builder.ConnectionString);
        await master.OpenAsync();
        await executeAsync(master, $"CREATE DATABASE [{databaseName}]");
        try
        {
            builder.InitialCatalog = databaseName;
            await using var database = new SqlConnection(builder.ConnectionString);
            await database.OpenAsync();
            // Minimal pre-upgrade tables, including manual and imported rows with existing relationships.
            await executeAsync(database, @"
CREATE TABLE dbo.genres (genre_id int PRIMARY KEY);
CREATE TABLE dbo.series (series_id int PRIMARY KEY, external_source varchar(20) NULL);
CREATE TABLE dbo.programs (program_id int PRIMARY KEY, external_source varchar(20) NULL,
    genre_id int REFERENCES dbo.genres(genre_id), series_id int NULL REFERENCES dbo.series(series_id));
CREATE TABLE dbo.schedule (schedule_id int PRIMARY KEY, program_id int REFERENCES dbo.programs(program_id));
CREATE TABLE dbo.seed_history (dataset_version nvarchar(64) PRIMARY KEY);
INSERT dbo.genres VALUES (1);
INSERT dbo.series VALUES (1, NULL), (2, 'tmdb');
INSERT dbo.programs VALUES (1, NULL, 1, 1), (2, 'tmdb', 1, 2);
INSERT dbo.schedule VALUES (1, 1), (2, 2);
INSERT dbo.seed_history VALUES ('previous-import');");
            await executeAsync(database, upgrade);
            await executeAsync(database, upgrade);
            Assert.AreEqual(2, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.programs"));
            Assert.AreEqual(2, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.series"));
            Assert.AreEqual(2, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.schedule"));
            Assert.AreEqual(1, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.seed_history"));
            Assert.AreEqual(2, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.programs WHERE image_source IS NULL AND image_path IS NULL AND custom_image_id IS NULL"));
            await executeAsync(database, "UPDATE dbo.programs SET image_source = 'tmdb', image_path = '/example.jpg' WHERE program_id = 2");
            Assert.AreEqual(1, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.series WHERE series_id = 2 AND primary_genre_id = 1"));
            Assert.AreEqual(1, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.series WHERE series_id = 1 AND primary_genre_id IS NULL"));
            await executeAsync(database, "UPDATE dbo.series SET primary_genre_id = 1 WHERE series_id = 1");
            await Assert.ThrowsExactlyAsync<SqlException>(async () => await executeAsync(database,
                "UPDATE dbo.programs SET image_source = 'custom', image_path = NULL, custom_image_id = 999 WHERE program_id = 1"));
            await Assert.ThrowsExactlyAsync<SqlException>(async () => await executeAsync(database,
                "UPDATE dbo.programs SET image_source = 'tmdb' WHERE program_id = 1"));
            await Assert.ThrowsExactlyAsync<SqlException>(async () => await executeAsync(database,
                "UPDATE dbo.series SET primary_genre_id = 999 WHERE series_id = 1"));
            await executeAsync(database, upgrade);
            Assert.AreEqual(1, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.programs WHERE image_path = '/example.jpg'"));
            Assert.AreEqual(2, await scalarAsync(database, "SELECT COUNT(*) FROM dbo.series WHERE primary_genre_id = 1"));
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await executeAsync(master, $"ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{databaseName}];");
        }
    }

    private static async Task executeAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> scalarAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static string findUpgradeScript()
    {
        DirectoryInfo? folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null)
        {
            string path = Path.Combine(folder.FullName, "TvProgrammeSchedule.Core", "Data", "Phase9ImageStorageUpgrade.sql");
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }
            folder = folder.Parent;
        }
        throw new FileNotFoundException("Phase 9 image storage upgrade script not found.");
    }
}
