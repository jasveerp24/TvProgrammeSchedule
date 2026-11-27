using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace TvProgrammeSchedulingSystem.Data;

// Recognises SQL constraint failures so each service can choose a useful message.
public static class DbErrors
{
    // SQL Server: duplicate unique index or unique constraint.
    public static bool IsDuplicate(DbUpdateException error)
    {
        return error.InnerException is SqlException sql &&
               (sql.Number == 2601 || sql.Number == 2627);
    }

    // SQL Server 547 is a foreign-key/check constraint conflict.
    // The caller decides whether this means "still in use" or "parent missing".
    public static bool IsInUse(DbUpdateException error)
    {
        return error.InnerException is SqlException sql && sql.Number == 547;
    }
}
