using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace TvProgrammeSchedulingSystem.Data;

// A lock kept by SQL Server for every save that can change the timetable.
// Locks inside the app only work for one copy of the app on one PC.
// This lock is shared by every copy of the app, because they all use the same database.
// Only one schedule change can run at a time, so "check for overlaps, then save"
// cannot be split by another user saving in between.
// Application lock with sp_getapplock.
// Adapted to take one exclusive, transaction-owned lock for every schedule change, waiting up to 5 seconds for it.
internal static class ScheduleDbLock
{
    // Every schedule change uses this one lock name, so they all wait for each other.
    private const string LockName = "ChannelGuru.ScheduleWrite";

    // How long to wait for another user's change to finish (milliseconds).
    private const int WaitTimeMs = 5000;

    // Starts a transaction and takes the lock.
    // SQL Server lets go of the lock when the transaction is committed, rolled back or disposed,
    // so a crash or an error can never leave it stuck.
    // Returns null on the EF test database (InMemory), which has no SQL Server locks.
    public static async Task<IDbContextTransaction?> BeginAsync(TvScheduleContext db)
    {
        if (!db.Database.IsSqlServer())
        {
            return null;
        }

        IDbContextTransaction transaction = await db.Database.BeginTransactionAsync();

        // sp_getapplock tells us whether we got the lock: 0 or 1 means yes, below 0 means no
        SqlParameter result = new SqlParameter("@result", SqlDbType.Int)
        {
            Direction = ParameterDirection.Output
        };

        await db.Database.ExecuteSqlRawAsync(
            "EXEC @result = sp_getapplock @Resource = '" + LockName + "', " +
            "@LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = " + WaitTimeMs,
            result);

        if ((int)result.Value < 0)
        {
            // Waited 5 seconds and another user still had the lock
            await transaction.DisposeAsync();
            throw new ArgumentException("Another user is changing the schedule. Please try again.");
        }

        return transaction;
    }
}
