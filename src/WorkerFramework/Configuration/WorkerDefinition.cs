using System.Text.RegularExpressions;

namespace WorkerFramework.Configuration;

/// <summary>One named configured worker, with independent file paths and retry policy.</summary>
public sealed class WorkerDefinition
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string InputFolder { get; set; } = "";
    public string OutputFolder { get; set; } = "";
    public string WorkFolder { get; set; } = "";
    public string ArchiveFolder { get; set; } = "";
    public string QuarantineFolder { get; set; } = "";
    public string InputFileMask { get; set; } = "*.csv";
    public int PollIntervalSeconds { get; set; } = 1;
    public int RetryIntervalSeconds { get; set; } = 3;
    public int MaxAttempts { get; set; } = 3;
    public int RetriesBetweenWarnings { get; set; } = 1;

    /// <summary>Resolve distinct paths confined under a trusted local root.</summary>
    public WorkerPaths Resolve(string root)
    {
        if (!Regex.IsMatch(Name, "^[a-z][a-z0-9-]{0,47}$") ||
            string.IsNullOrWhiteSpace(Kind) || PollIntervalSeconds is < 1 or > 300 ||
            RetryIntervalSeconds is < 1 or > 300 || MaxAttempts is < 1 or > 10 ||
            RetriesBetweenWarnings < 1 || string.IsNullOrWhiteSpace(InputFileMask) ||
            InputFileMask.Contains('/') || InputFileMask.Contains('\\')) {
            throw new ArgumentException($"Invalid worker configuration for '{Name}'.");
        }
        var basePath = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string ResolvePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value)) {
                throw new ArgumentException("Worker folders must be relative to the data root.");
            }
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value, basePath));
            if (!full.StartsWith(basePath, StringComparison.OrdinalIgnoreCase) || full == basePath.TrimEnd(Path.DirectorySeparatorChar)) {
                throw new ArgumentException("Worker folder escapes the data root.");
            }
            return full;
        }
        var paths = new WorkerPaths(ResolvePath(InputFolder), ResolvePath(OutputFolder),
            ResolvePath(WorkFolder), ResolvePath(ArchiveFolder), ResolvePath(QuarantineFolder));
        ValidateDisjoint(paths.All);
        return paths;
    }

    /// <summary>Rejects overlapping (including nested) processing directories.</summary>
    public static void ValidateDisjoint(IEnumerable<string> folders)
    {
        var all = folders.ToArray();
        for (var i = 0; i < all.Length; i++) {
            for (var j = i + 1; j < all.Length; j++) {
                if (string.Equals(all[i], all[j], StringComparison.OrdinalIgnoreCase) ||
                    all[i].StartsWith(all[j] + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    all[j].StartsWith(all[i] + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                    throw new ArgumentException("Worker processing folders must not overlap.");
                }
            }
        }
    }
}

/// <summary>Resolved directories for a worker; all must be on the same filesystem.</summary>
public sealed record WorkerPaths(string Input, string Output, string Work, string Archive, string Quarantine)
{
    public IEnumerable<string> All => new[] { Input, Output, Work, Archive, Quarantine };

    public void Create()
    {
        foreach (var folder in All) {
            Directory.CreateDirectory(folder);
        }
    }
}
