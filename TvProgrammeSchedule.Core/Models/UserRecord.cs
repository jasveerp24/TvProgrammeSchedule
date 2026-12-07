namespace TvProgrammeSchedulingSystem.Models;


public class UserRecord
{
    public int UserId { get; set; }

    public string Username { get; set; } = string.Empty;

    // Must hold a password hash, never a plain-text password
    public string Password { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public bool Active { get; set; }

    public DateTime CreationDate { get; set; }
}