using TvProgrammeSchedulingSystem.Models;

namespace TvProgrammeSchedulingSystem.Data;

// A small seam for testing authentication without a running SQL Server.
public interface IUserRepository
{
    User? GetByUsername(string username);
}
