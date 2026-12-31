using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WorkerFramework.Configuration;
using WorkerFramework.FileJobs;
using WorkerFramework.JobStore;
using WorkerFramework.Pipeline;
using WorkerFramework.StateMachine;

namespace WorkerFramework.Hosting;

public enum WorkerPhase { Starting, Listening, Processing, Retrying, Completed, Duplicate, Quarantined, Faulted, Stopped }
public enum WorkerEvent { Start, Work, Retry, Complete, Duplicate, Quarantine, Listen, Fault, Stop }

/// <summary>Grants a single owner of a worker's local directories for the lifetime of the service.</summary>
public sealed class WorkerService(WorkerDefinition definition, WorkerPaths paths,
    IFileWorker transformer, ILogger<WorkerService> logger, WorkerMonitor monitor) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        paths.Create();
        await using var lease = new FileStream(Path.Combine(paths.Work, ".worker.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var machine = new StateMachine<WorkerPhase, WorkerEvent>(WorkerPhase.Starting, Graph(),
            transition => monitor.Record(definition.Name, transition));
        await using (machine.ConfigureAwait(false)) {
            await machine.DispatchAsync(WorkerEvent.Start, stoppingToken);
            var pipeline = new FilePipeline(definition, new WorkerFramework.JobStore.JobStore(definition, paths),
                transformer, logger, async update => {
                    monitor.RecordJob(definition.Name, update);
                    var signal = update.Status switch {
                        JobStatus.Processing => WorkerEvent.Work,
                        JobStatus.Retrying => WorkerEvent.Retry,
                        JobStatus.Completed => WorkerEvent.Complete,
                        JobStatus.Duplicate => WorkerEvent.Duplicate,
                        JobStatus.Quarantined => WorkerEvent.Quarantine,
                        _ => WorkerEvent.Listen
                    };
                    await machine.DispatchAsync(signal);
                });
            try {
                while (!stoppingToken.IsCancellationRequested) {
                    try {
                        await pipeline.RunOnceAsync(stoppingToken);
                        if (machine.Current != WorkerPhase.Listening) {
                            await machine.DispatchAsync(WorkerEvent.Listen, stoppingToken);
                        }
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                    catch (Exception exception) {
                        logger.LogError(exception, "Worker {Worker} pass failed; journal retained", definition.Name);
                        await machine.DispatchAsync(WorkerEvent.Fault);
                    }
                    await Task.Delay(TimeSpan.FromSeconds(definition.PollIntervalSeconds), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            finally {
                await machine.DispatchAsync(WorkerEvent.Stop);
            }
        }
    }

    private static Dictionary<(WorkerPhase, WorkerEvent), WorkerPhase> Graph()
    {
        var graph = new Dictionary<(WorkerPhase, WorkerEvent), WorkerPhase> {
            [(WorkerPhase.Starting, WorkerEvent.Start)] = WorkerPhase.Listening
        };
        // Recovery and pre-transform I/O failures can resolve a claimed job without entering Processing.
        var eligible = new[] { WorkerPhase.Listening, WorkerPhase.Completed, WorkerPhase.Duplicate,
            WorkerPhase.Retrying, WorkerPhase.Quarantined, WorkerPhase.Faulted };
        foreach (var phase in eligible) {
            graph[(phase, WorkerEvent.Work)] = WorkerPhase.Processing;
        }
        foreach (var phase in eligible.Append(WorkerPhase.Processing)) {
            graph[(phase, WorkerEvent.Complete)] = WorkerPhase.Completed;
            graph[(phase, WorkerEvent.Duplicate)] = WorkerPhase.Duplicate;
            graph[(phase, WorkerEvent.Retry)] = WorkerPhase.Retrying;
            graph[(phase, WorkerEvent.Quarantine)] = WorkerPhase.Quarantined;
            graph[(phase, WorkerEvent.Fault)] = WorkerPhase.Faulted;
            graph[(phase, WorkerEvent.Listen)] = WorkerPhase.Listening;
        }
        foreach (var phase in Enum.GetValues<WorkerPhase>().Where(p => p != WorkerPhase.Stopped)) {
            graph[(phase, WorkerEvent.Stop)] = WorkerPhase.Stopped;
        }
        return graph;
    }
}
