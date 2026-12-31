using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using WorkerFramework.Configuration;
using WorkerFramework.FileJobs;

namespace WorkerFramework.JobStore;

/// <summary>Filesystem journal and atomic content-addressed publication for one worker.</summary>
public sealed class JobStore(WorkerDefinition definition, WorkerPaths paths)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) {
        WriteIndented = true, Converters = { new JsonStringEnumConverter() }
    };

    public WorkerPaths Paths { get; } = paths;

    /// <summary>Claim files by same-filesystem rename. Incomplete producer files must use a different mask.</summary>
    public void ClaimInputs()
    {
        foreach (var input in Directory.EnumerateFiles(Paths.Input, definition.InputFileMask).Order()) {
            if ((File.GetAttributes(input) & FileAttributes.ReparsePoint) != 0) { continue; }
            var id = Guid.CreateVersion7();
            var folder = Path.Combine(Paths.Work, id.ToString("D"));
            Directory.CreateDirectory(folder);
            var sourceDirectory = Path.Combine(folder, "source");
            Directory.CreateDirectory(sourceDirectory);
            var name = Path.GetFileName(input);
            try {
                File.Move(input, Path.Combine(sourceDirectory, name));
            }
            catch (FileNotFoundException) {
                Directory.Delete(folder, true);
                continue;
            }
            var job = new FileJob { Id = id, Worker = definition.Name, OriginalName = name };
            job.Record(JobStatus.Claimed, "Source claimed by atomic rename");
            Save(folder, job);
        }
    }

    /// <summary>Recover claimed inputs, including the rename-before-manifest interruption window.</summary>
    public IEnumerable<(string Folder, FileJob Job)> Pending()
    {
        foreach (var folder in Directory.EnumerateDirectories(Paths.Work).Order()) {
            if (!Guid.TryParse(Path.GetFileName(folder), out var id)) { continue; }
            var manifest = Path.Combine(folder, "job.json");
            if (File.Exists(manifest)) {
                yield return (folder, Read(manifest));
                continue;
            }
            var source = Path.Combine(folder, "source");
            if (!Directory.Exists(source)) { continue; }
            var files = Directory.GetFiles(source);
            if (files.Length == 0) { continue; }
            if (files.Length != 1) { throw new InvalidDataException("A claim contains multiple sources."); }
            var job = new FileJob { Id = id, Worker = definition.Name, OriginalName = Path.GetFileName(files[0]) };
            job.Record(JobStatus.Claimed, "Recovered claim after interrupted rename");
            Save(folder, job);
            yield return (folder, job);
        }
    }

    /// <summary>Reads a committed job manifest, or a consistent prior version during replacement.</summary>
    public static FileJob Read(string manifest)
    {
        using var stream = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return JsonSerializer.Deserialize<FileJob>(stream, Json) ?? throw new InvalidDataException("Empty job manifest.");
    }

    public static string Source(string folder, FileJob job) => Path.Combine(folder, "source", job.OriginalName);

    public static void Save(string folder, FileJob job) => WriteAtomic(Path.Combine(folder, "job.json"), job, true);

    public static async Task<string> DigestAsync(string input, CancellationToken cancellation)
    {
        await using var stream = File.OpenRead(input);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellation)).ToLowerInvariant();
    }

    /// <summary>Verify existing completed publication corresponds to the input and worker.</summary>
    public Guid? ExistingOutputOwner(FileJob job)
    {
        var target = Path.Combine(Paths.Output, job.Sha256 + ".json");
        if (!File.Exists(target)) { return null; }
        using var doc = JsonDocument.Parse(File.ReadAllBytes(target));
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("sha256", out var digest) || digest.ValueKind != JsonValueKind.String || digest.GetString() != job.Sha256 ||
            !doc.RootElement.TryGetProperty("worker", out var workerName) || workerName.ValueKind != JsonValueKind.String || workerName.GetString() != definition.Name ||
            !doc.RootElement.TryGetProperty("result", out _) ||
            !doc.RootElement.TryGetProperty("jobId", out var owner) || owner.ValueKind != JsonValueKind.String || !owner.TryGetGuid(out var publishedJob)) {
            throw new InvalidDataException("Existing output does not match the job; refusing overwrite.");
        }
        job.OutputName = Path.GetFileName(target);
        return publishedJob;
    }

    /// <summary>Publish exactly one committed output per content digest; never overwrite it.</summary>
    public void Publish(FileJob job, JsonElement result)
    {
        var target = Path.Combine(Paths.Output, job.Sha256 + ".json");
        WriteAtomic(target, new { job.Sha256, jobId = job.Id, worker = definition.Name, result }, false);
        job.OutputName = Path.GetFileName(target);
    }

    /// <summary>Finish a previously journaled terminal operation. Safe to repeat after a crash.</summary>
    public void MoveTerminal(string folder, FileJob job)
    {
        if (!job.Terminal) { throw new InvalidOperationException("Cannot move an unfinished job."); }
        var destination = Path.Combine(job.Status == JobStatus.Quarantined ? Paths.Quarantine : Paths.Archive,
            job.Id.ToString("D"));
        Directory.Move(folder, destination);
    }

    /// <summary>Snapshot all persisted jobs, including active and historical claims.</summary>
    public IEnumerable<FileJob> ReadAll()
    {
        foreach (var parent in new[] { Paths.Work, Paths.Archive, Paths.Quarantine }) {
            foreach (var folder in Directory.EnumerateDirectories(parent)) {
                var manifest = Path.Combine(folder, "job.json");
                FileJob? job = null;
                try { if (File.Exists(manifest)) { job = Read(manifest); } }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                if (job is not null) { yield return job; }
            }
        }
    }

    private static void WriteAtomic<T>(string target, T value, bool overwrite)
    {
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(stream, value, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite);
        }
        finally {
            if (File.Exists(temporary)) { File.Delete(temporary); }
        }
    }
}
