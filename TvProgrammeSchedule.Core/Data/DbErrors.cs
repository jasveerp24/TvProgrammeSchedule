using System;
using System.Collections.Generic;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace TvProgrammeSchedulingSystem.Data;

// Recognises database constraint failures without exposing provider messages to the UI.
public static class DbErrors
{
    // SQL Server: duplicate unique index or unique constraint (2601 / 2627).
    // Inspect the full exception tree because providers and EF may add wrapper exceptions.
    public static bool IsDuplicate(DbUpdateException error)
    {
        return FindSqlException(error, sql => sql.Number == 2601 || sql.Number == 2627);
    }

    // SQL Server 547 is a foreign-key/check constraint conflict.
    // The caller decides whether this means "still in use" or "parent missing".
    public static bool IsInUse(DbUpdateException error)
    {
        return FindSqlException(error, sql => sql.Number == 547);
    }

    // Used by the presentation layer to ensure provider text never reaches a dialog.
    public static bool ContainsDatabaseException(Exception error)
    {
        foreach (Exception current in EnumerateExceptions(error))
        {
            if (current is DbUpdateException || current is DbException)
            {
                return true;
            }
        }

        return false;
    }

    // Returns true when any exception in the chain is a SQL error that matches the test.
    private static bool FindSqlException(
        Exception error, Func<SqlException, bool> predicate)
    {
        foreach (Exception current in EnumerateExceptions(error))
        {
            if (current is SqlException sql && predicate(sql))
            {
                return true;
            }
        }

        return false;
    }

    // Walks an exception and everything inside it (inner and aggregate exceptions) once each, without looping
    // forever.
    private static IEnumerable<Exception> EnumerateExceptions(Exception error)
    {
        var pending = new Stack<Exception>();
        var visited = new HashSet<Exception>();
        pending.Push(error);

        while (pending.Count > 0)
        {
            Exception current = pending.Pop();
            if (!visited.Add(current))
            {
                continue;
            }

            yield return current;

            if (current.InnerException != null)
            {
                pending.Push(current.InnerException);
            }

            if (current is AggregateException aggregate)
            {
                foreach (Exception nested in aggregate.InnerExceptions)
                {
                    pending.Push(nested);
                }
            }
        }
    }
}
