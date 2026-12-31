using WorkerFramework.Pipeline;
using WorkerFramework.StateMachine;

namespace WorkerFramework.Hosting;

/// <summary>Snapshot of worker state and most recent transitions for operator visibility.</summary>
public sealed record WorkerSnapshot(string Name, WorkerPhase Phase, DateTimeOffset Updated,
    PipelineEvent? LastJob, IReadOnlyList<Transition<WorkerPhase, WorkerEvent>> Recent);

/// <summary>Thread-safe in-memory transport for current worker status; durable history is in job manifests.</summary>
public sealed class WorkerMonitor
{
    private readonly object _gate = new();
    private readonly Dictionary<string, WorkerSnapshot> _workers = [];

    /// <summary>Record the actual transition from the single-consumer state machine.</summary>
    public void Record(string name, Transition<WorkerPhase, WorkerEvent> transition)
    {
        lock (_gate) {
            _workers.TryGetValue(name, out var current);
            var history = (current?.Recent ?? []).Append(transition).TakeLast(12).ToArray();
            _workers[name] = new(name, transition.Current, transition.At, current?.LastJob, history);
        }
    }

    /// <summary>Keep only the latest job update per worker for the live card.</summary>
    public void RecordJob(string name, PipelineEvent update)
    {
        lock (_gate) {
            if (_workers.TryGetValue(name, out var current)) {
                _workers[name] = current with { LastJob = update };
            }
        }
    }

    public IReadOnlyList<WorkerSnapshot> Snapshot()
    {
        lock (_gate) { return _workers.Values.OrderBy(w => w.Name).ToArray(); }
    }
}
