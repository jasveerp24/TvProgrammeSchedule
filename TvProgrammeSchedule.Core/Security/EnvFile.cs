namespace TvProgrammeSchedulingSystem.Security;

// Loads KEY=VALUE lines from the nearest .env, searching up from startFolder.
// Real environment variables win; values are set for this process only.
public static class EnvFile
{
    // Loads KEY=VALUE lines from the nearest .env file into this process's environment variables, searching upwards
    // from startFolder.
    public static void load(string startFolder)
    {
        DirectoryInfo? folder = new DirectoryInfo(startFolder);
        while (folder != null)
        {
            string path = Path.Combine(folder.FullName, ".env");
            if (File.Exists(path))
            {
                foreach (string rawLine in File.ReadAllLines(path))
                {
                    string line = rawLine.Trim();
                    int equals = line.IndexOf('=');
                    if (line.Length == 0 || line.StartsWith("#") || equals <= 0)
                    {
                        continue;
                    }
                    string name = line.Substring(0, equals).Trim();
                    string value = line.Substring(equals + 1).Trim();
                    if (Environment.GetEnvironmentVariable(name) == null)
                    {
                        Environment.SetEnvironmentVariable(name, value,
                            EnvironmentVariableTarget.Process);
                    }
                }
                return;
            }
            folder = folder.Parent;
        }
    }
}
