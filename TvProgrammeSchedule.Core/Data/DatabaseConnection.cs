using System;
using Microsoft.Data.SqlClient;

namespace TvProgrammeSchedulingSystem.Data
{
    public static class DatabaseConnection
    {
        public static SqlConnection CreateConnection()
        {
            string? connectionString =
                Environment.GetEnvironmentVariable(
                    "TVSCHEDULE_CONNECTION_STRING");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "The TVSCHEDULE_CONNECTION_STRING " +
                    "environment variable is not configured.");
            }

            return new SqlConnection(connectionString);
        }
    }
}