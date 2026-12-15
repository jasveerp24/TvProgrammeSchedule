using Microsoft.Data.SqlClient;

namespace TvProgrammeSchedulingSystem.Data;

// Tests whether the app can open a connection to SQL Server, and keeps a message describing the result.
public class DatabaseConnectionChecker
{
    // The connection string to test.
    private readonly string _connectionString;

    // Creates a checker for the given connection string.
    public DatabaseConnectionChecker(string connectionString)
    {
        _connectionString = connectionString;
    }

    // A message for the user: either which server and database connected, or why the connection failed.
    public string LastMessage { get; private set; } = string.Empty;

    // Tries to open the connection and returns true on success. Always closes the connection afterwards.
    public async Task<bool> CanConnectAsync()
    {
        var conn = new SqlConnection(_connectionString);

        try
        {
            await conn.OpenAsync();
            LastMessage = $"Connected to {conn.DataSource}, database {conn.Database}.";
            return true;
        }
        catch (SqlException ex)
        {
            LastMessage = $"Connection failed: {ex.Message}";
            return false;
        }
        finally
        {
            
            await conn.CloseAsync();
        }
    }
}
