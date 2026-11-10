using System;
using System.Data;
using Microsoft.Data.SqlClient;
using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Data
{
    public class UserRepository : IUserRepository
    {
        public User CreateUser(
            string username,
            string passwordHash,
            UserRole role)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                throw new ArgumentException(
                    "Username cannot be empty.", nameof(username));
            }

            username = username.Trim();

            if (username.Length > 50)
            {
                throw new ArgumentException(
                    "Username cannot exceed 50 characters.",
                    nameof(username));
            }

            if (string.IsNullOrWhiteSpace(passwordHash) ||
                passwordHash.Length > 512)
            {
                throw new ArgumentException(
                    "Password hash is missing or too long.",
                    nameof(passwordHash));
            }

            if (!Enum.IsDefined(typeof(UserRole), role))
            {
                throw new ArgumentException(
                    "Invalid user role.", nameof(role));
            }

            const string sql = """
                INSERT INTO dbo.Users (Username, PasswordHash, Role)
                OUTPUT INSERTED.UserId
                VALUES (@Username, @PasswordHash, @Role);
                """;

            using var connection =
                DatabaseConnection.CreateConnection();

            using var command = new SqlCommand(sql, connection);

            command.Parameters.Add(
                "@Username", SqlDbType.NVarChar, 50).Value = username;

            command.Parameters.Add(
                "@PasswordHash", SqlDbType.NVarChar, 512)
                .Value = passwordHash;

            command.Parameters.Add(
                "@Role", SqlDbType.Int).Value = (int)role;

            connection.Open();

            try
            {
                int userId = (int)command.ExecuteScalar()!;

                return new User(
                    userId, username, passwordHash, role);
            }
            catch (SqlException ex)
                when (ex.Number == 2601 || ex.Number == 2627)
            {
                throw new InvalidOperationException(
                    "That username already exists.", ex);
            }
        }

        public User? GetByUsername(string username)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                return null;
            }

            username = username.Trim();

            if (username.Length > 50)
            {
                return null;
            }

            const string sql = """
                SELECT UserId, Username, PasswordHash, Role
                FROM dbo.Users
                WHERE Username = @Username;
                """;

            using var connection =
                DatabaseConnection.CreateConnection();

            using var command = new SqlCommand(sql, connection);

            command.Parameters.Add(
                "@Username", SqlDbType.NVarChar, 50).Value = username;

            connection.Open();

            using var reader = command.ExecuteReader();

            if (!reader.Read())
            {
                return null;
            }

            return new User(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                (UserRole)reader.GetInt32(3));
        }
    }
}