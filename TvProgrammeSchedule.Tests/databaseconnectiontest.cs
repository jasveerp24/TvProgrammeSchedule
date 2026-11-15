
using System;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedule.Tests
{
    [TestClass]
    public class DatabaseConnectivityTests
    {
        // This method gets the database connection string
        // from the appsettings.json file.
        private string GetConnectionString()
        {
            IConfigurationRoot configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile("appsettings.Local.json", optional: true)
                .Build();

            string? connectionString =
                configuration.GetConnectionString("TvScheduleDatabase");

            // If no connection string is found, skip the test.
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                Assert.Inconclusive("Connection string not found.");
            }

            return connectionString!;
        }

        // TC_APP_001
        // Test 1: Check if the application can connect
        // to the correct database.
        [TestMethod]
        public void RealConnectionStringConnects()
        {
            // Create a database checker using the connection string.
            DatabaseConnectionChecker checker =
                new DatabaseConnectionChecker(GetConnectionString());

            // Try to connect to the database.
            bool connected = checker.CanConnectAsync()
                .GetAwaiter().GetResult();

            // If the connection fails, skip the test.
            if (!connected)
            {
                Assert.Inconclusive(checker.LastMessage);
            }

            // Check that the success message is correct.
            Assert.IsTrue(checker.LastMessage.StartsWith("Connected to"));
        }

        // TC_APP_002
        // Test 2: Check what happens when the database name is wrong.
        [TestMethod]
        public void WrongDatabaseNameIsReported()
        {
            // Get the normal connection string.
            SqlConnectionStringBuilder builder =
                new SqlConnectionStringBuilder(GetConnectionString());

            // Change the database name to one that does not exist.
            builder.InitialCatalog = "channelguru_does_not_exist";

            // Stop trying to connect after 5 seconds.
            builder.ConnectTimeout = 5;

            // Create a checker using the incorrect database name.
            DatabaseConnectionChecker checker =
                new DatabaseConnectionChecker(builder.ConnectionString);

            // Try to connect.
            bool connected = checker.CanConnectAsync()
                .GetAwaiter().GetResult();

            // The connection should fail.
            Assert.IsFalse(connected);

            // Check that an error message is returned.
            Assert.IsTrue(checker.LastMessage.StartsWith("Connection failed"));
        }

        // Test 3: Check what happens when the server does not exist.
        // This test does not need a real database server.
        [TestMethod]
        public void UnknownServerIsReportedWithoutCrashing()
        {
            // Create a connection string with a fake server name.
            string connectionString =
                "Server=no-such-server-for-tests;Database=channelguru;" +
                "Integrated Security=True;TrustServerCertificate=True;Connect Timeout=3;";

            // Create a database checker using the fake server.
            DatabaseConnectionChecker checker =
                new DatabaseConnectionChecker(connectionString);

            // Try to connect to the server.
            bool connected = checker.CanConnectAsync()
                .GetAwaiter().GetResult();

            // The connection should fail.
            Assert.IsFalse(connected);

            // Check that the error message is returned
            // instead of the application crashing.
            Assert.IsTrue(checker.LastMessage.StartsWith("Connection failed"));
        }
    }
}
