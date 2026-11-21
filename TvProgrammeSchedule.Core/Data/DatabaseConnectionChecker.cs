using Microsoft.Data.SqlClient;

namespace TvProgrammeSchedulingSystem.Data;

public class DatabaseConnectionChecker
{
    private readonly string _connectionString;

    public DatabaseConnectionChecker(string connectionString)
    {
        _connectionString = connectionString;
    }

    public string LastMessage { get; private set; } = string.Empty;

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