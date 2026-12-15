using System.Text.Json;

namespace TvProgrammeSchedule.Core.Services;

// one agent run, from the form to the admin's decision. Holds no keys or tokens.
public class AgentRunRecord
{
    // When the run started, in UTC.
    public DateTime startedAtUtc { get; set; }

    // The administrator who ran it.
    public string username { get; set; } = string.Empty;

    // True when the AI agent was used, false for "Run without AI".
    public bool usedAi { get; set; }

    // The form values that were sent.
    public AgentImportRequest? request { get; set; }

    // The tools the AI used, one text line each.
    public List<string> toolCalls { get; set; } = new List<string>();

    // The proposal that was shown to the administrator.
    public AgentImportProposal? proposal { get; set; }

    // What the administrator chose, for example approved, adjusted or cancelled.
    public string decision { get; set; } = string.Empty;

    // The titles that were imported after approval.
    public List<string> approvedTitles { get; set; } = new List<string>();   // filled on Approve
}

// Appends each run as one JSON line, so the file can be read in Notepad or loaded line by line.
// shortcut: a local file per computer, not a database table; move it to a table if admins
// on several computers need one shared log.
public class AgentRunLog
{
    // The lock that stops two writes to the log file happening at the same time.
    // Mutual exclusion with the lock statement adapted from Microsoft (2026c).
    // Adapted so only one thread appends to the log file at a time.
    private static readonly object fileLock = new object();
    // The path of the log file.
    private readonly string filePath;

    // Creates a log that writes to the given file. Throws an exception when no path is given.
    public AgentRunLog(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A log file path is required.", nameof(filePath));
        }
        this.filePath = filePath;
    }

    // The path of the log file.
    public string path
    {
        get { return filePath; }
    }

    // Returns the default log file path: ChannelGuru\agent-runs.jsonl in the user's local application data folder.
    public static string defaultFilePath()
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(folder, "ChannelGuru", "agent-runs.jsonl");
    }

    // Appends one run as a single JSON line, creating the folder first if needed.
    public void write(AgentRunRecord record)
    {
        if (record == null)
        {
            throw new ArgumentNullException(nameof(record));
        }
        string line = JsonSerializer.Serialize(record) + Environment.NewLine;
        lock (fileLock)
        {
            string? folder = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }
            File.AppendAllText(filePath, line);
        }
    }
}
