namespace TvProgrammeSchedulingSystem.Models;


// A user account row from the dbo.users table. Used for storing and listing accounts.
public class UserRecord
{
    // The unique ID of the user (the primary key).
    public int UserId { get; set; }

    // The username. Must be unique.
    public string Username { get; set; } = string.Empty;

    // Must hold a password hash, never a plain-text password
    public string Password { get; set; } = string.Empty;

    // The role name: "Viewer", "Scheduler" or "Admin".
    public string Role { get; set; } = string.Empty;

    // True when the account is enabled. A disabled account cannot sign in.
    public bool Active { get; set; }

    // When the account was created.
    public DateTime CreationDate { get; set; }
}
