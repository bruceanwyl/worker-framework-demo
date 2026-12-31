using System.Text.Json;
using Microsoft.Extensions.Logging;
using WorkerFramework.Configuration;
using WorkerFramework.FileJobs;
using DurableJobStore = WorkerFramework.JobStore.JobStore;

namespace WorkerFramework.Pipeline;

/// <summary>Result of one file-processing pass; host decides when to poll again.</summary>
public sealed record PipelineEvent(Guid JobId, string Name, JobStatus Status, string Detail);

/// <summary>Owns claim, retry, validation, idempotent publication and terminal file movement.</summary>
public sealed class FilePipeline(WorkerDefinition definition, DurableJobStore store,
    IFileWorker transformer, ILogger logger, Func<PipelineEvent, Task>? observe = null)
{
    /// <summary>One sequential pass through this worker's own folders.</summary>
    public async Task RunOnceAsync(CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        store.ClaimInputs();
        foreach (var (folder, job) in store.Pending().ToArray()) {
            cancellation.ThrowIfCancellationRequested();
            if (job.Terminal) {
                store.MoveTerminal(folder, job);
                continue;
            }
            if (job.NextAttemptAt is { } due && due > DateTimeOffset.UtcNow) { continue; }
            await ProcessAsync(folder, job, cancellation).ConfigureAwait(false);
        }
    }

    private async Task ProcessAsync(string folder, FileJob job, CancellationToken cancellation)
    {
        var attempted = false;
        try {
            job.Sha256 ??= await DurableJobStore.DigestAsync(DurableJobStore.Source(folder, job), cancellation);
            var previousPublication = store.ExistingOutputOwner(job);
            if (previousPublication is { } prior) {
                var same = prior == job.Id;
                await RecordAsync(folder, job, same ? JobStatus.Completed : JobStatus.Duplicate,
                    same ? "Recovered previously committed output" : "Identical input already published");
            }
            else if (job.Attempts >= definition.MaxAttempts) {
                await RecordAsync(folder, job, JobStatus.Quarantined, "Attempt limit reached during recovery");
            }
            else {
                job.Attempts++;
                attempted = true;
                job.NextAttemptAt = null;
                await RecordAsync(folder, job, JobStatus.Processing, $"Attempt {job.Attempts} of {definition.MaxAttempts}");
                var result = await transformer.TransformAsync(
                    new(job.Id, job.OriginalName, DurableJobStore.Source(folder, job), job.Attempts), cancellation)
                    .ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                store.Publish(job, result);
                await RecordAsync(folder, job, JobStatus.Completed, "Output committed atomically");
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) {
            throw;
        }
        catch (InvalidFileException ex) {
            await RecordAsync(folder, job, JobStatus.Quarantined, ex.Message);
        }
        catch (InvalidDataException ex) {
            await RecordAsync(folder, job, JobStatus.Quarantined, ex.Message);
        }
        catch (JsonException) {
            await RecordAsync(folder, job, JobStatus.Quarantined, "Existing output is unreadable; refused overwrite");
        }
        catch (Exception ex) when (ex is TransientWorkerException or IOException) {
            if (!attempted) { job.Attempts++; }
            if (job.Attempts >= definition.MaxAttempts) {
                await RecordAsync(folder, job, JobStatus.Quarantined, "Retry limit exhausted: " + SafeFailure(ex));
            }
            else {
                var seconds = Math.Min(300, definition.RetryIntervalSeconds * Math.Pow(2, job.Attempts - 1));
                job.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(seconds);
                await RecordAsync(folder, job, JobStatus.Retrying, $"Retry scheduled in {seconds:0}s: {SafeFailure(ex)}");
                if (job.Attempts % definition.RetriesBetweenWarnings == 0) {
                    logger.LogWarning("Worker {Worker} will retry job {JobId} attempt {Attempt}",
                        definition.Name, job.Id, job.Attempts);
                }
            }
        }

        if (job.Terminal) { store.MoveTerminal(folder, job); }
    }

    private static string SafeFailure(Exception exception) =>
        exception is TransientWorkerException ? exception.Message : "Temporary file I/O failure";

    private async Task RecordAsync(string folder, FileJob job, JobStatus status, string detail)
    {
        if (status is not JobStatus.Retrying) { job.NextAttemptAt = null; }
        job.Record(status, detail);
        DurableJobStore.Save(folder, job);
        logger.LogInformation("{Worker} {JobId} {Status}: {Detail}", definition.Name, job.Id, status, detail);
        if (observe is not null) { await observe(new(job.Id, job.OriginalName, status, detail)); }
    }
}
