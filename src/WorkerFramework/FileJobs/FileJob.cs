using System.Text.Json;

namespace WorkerFramework.FileJobs;

/// <summary>Durable file lifecycle; the job ID is a UUIDv7; content digest is a deduplication key.</summary>
public enum JobStatus { Claimed, Processing, Retrying, Completed, Duplicate, Quarantined }

/// <summary>Persisted audit entry containing only safe status information.</summary>
public sealed record JobEvent(DateTimeOffset At, JobStatus Status, string Detail);

/// <summary>Durable manifest for a claimed source file.</summary>
public sealed class FileJob
{
    public Guid Id { get; set; }
    public string Worker { get; set; } = "";
    public string OriginalName { get; set; } = "";
    public string? Sha256 { get; set; }
    public JobStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public string? OutputName { get; set; }
    public List<JobEvent> History { get; set; } = [];

    public bool Terminal => Status is JobStatus.Completed or JobStatus.Duplicate or JobStatus.Quarantined;

    /// <summary>Update the journal in memory; the store persists it atomically.</summary>
    public void Record(JobStatus status, string detail)
    {
        Status = status;
        History.Add(new(DateTimeOffset.UtcNow, status, detail));
    }
}

/// <summary>Contract received by a pluggable pure file transformation.</summary>
public sealed record FileWorkContext(Guid JobId, string OriginalName, string InputPath, int Attempt);

/// <summary>Return serializable data; the framework alone owns publication and movement.</summary>
public interface IFileWorker
{
    Task<JsonElement> TransformAsync(FileWorkContext context, CancellationToken cancellationToken);
}

/// <summary>Signals a retryable failure such as temporary upstream unavailability.</summary>
public sealed class TransientWorkerException(string message) : Exception(message);

/// <summary>Signals invalid input; do not retry it.</summary>
public sealed class InvalidFileException(string message) : Exception(message);
