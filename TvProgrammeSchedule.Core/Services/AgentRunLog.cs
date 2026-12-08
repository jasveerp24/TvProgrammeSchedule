using System.Text.Json;

namespace TvProgrammeSchedule.Core.Services;

// Step 17: one agent run, from the form to the admin's decision. Holds no keys or tokens.
public class AgentRunRecord
{
    public DateTime startedAtUtc { get; set; }
    public string username { get; set; } = string.Empty;
    public bool usedAi { get; set; }
    public AgentImportRequest? request { get; set; }
    public List<string> toolCalls { get; set; } = new List<string>();
    public AgentImportProposal? proposal { get; set; }
    public string decision { get; set; } = string.Empty;
    public List<string> approvedTitles { get; set; } = new List<string>();   // filled on Approve
}

// Appends each run as one JSON line, so the file can be read in Notepad or loaded line by line.
// shortcut: a local file per computer, not a database table; move it to a table if admins
// on several computers need one shared log.
public class AgentRunLog
{
    private static readonly object fileLock = new object();
    private readonly string filePath;

    public AgentRunLog(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A log file path is required.", nameof(filePath));
        }
        this.filePath = filePath;
    }

    public string path
    {
        get { return filePath; }
    }

    public static string defaultFilePath()
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                // return Path.Combine(folder, "ChannelGuru", "agent-runs.jsonl");
        return Path.Combine(folder, "ChannelGuru", "agent-runs.txt");
    }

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
