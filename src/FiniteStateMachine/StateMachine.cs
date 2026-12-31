using System.Threading.Channels;

namespace WorkerFramework.StateMachine;

/// <summary>A committed transition, ordered by this machine's sequence.</summary>
public sealed record Transition<TState, TEvent>(
    long Sequence, TState Previous, TEvent Event, TState Current, DateTimeOffset At);

/// <summary>One logical consumer serializes transitions; no dedicated thread is owned.</summary>
/// <remarks>Accepted events drain on disposal. Cancelled or invalid events do not mutate state.
/// An observer failure faults that event's receipt after commit, but cannot strand the queue.
/// Observers may post another event without waiting for its receipt.</remarks>
public sealed class StateMachine<TState, TEvent> : IAsyncDisposable
    where TState : notnull where TEvent : notnull
{
    private sealed record Envelope(TEvent Event, CancellationToken Cancellation,
        TaskCompletionSource<Transition<TState, TEvent>> Receipt);

    private readonly Dictionary<(TState State, TEvent Event), TState> _transitions;
    private readonly Channel<Envelope> _inbox = Channel.CreateUnbounded<Envelope>(
        new UnboundedChannelOptions { SingleReader = true, AllowSynchronousContinuations = false });
    private readonly object _stateLock = new();
    private readonly Task _consumer;
    private readonly Action<Transition<TState, TEvent>>? _observer;
    private readonly Dictionary<TState, Action<Transition<TState, TEvent>>> _onEnter;
    private TState _current;
    private long _sequence;

    /// <summary>Copies the transition graph; later caller changes cannot alter the definition.</summary>
    public StateMachine(TState initial,
        IEnumerable<KeyValuePair<(TState State, TEvent Event), TState>> transitions,
        Action<Transition<TState, TEvent>>? observer = null,
        IEnumerable<KeyValuePair<TState, Action<Transition<TState, TEvent>>>>? onEnter = null)
    {
        _current = initial;
        _transitions = new(transitions);
        _observer = observer;
        _onEnter = onEnter is null ? new() : new(onEnter);
        _consumer = ConsumeAsync();
    }

    /// <summary>Returns a synchronized snapshot of the last committed state.</summary>
    public TState Current { get { lock (_stateLock) { return _current; } } }

    /// <summary>Queues an event and returns its receipt. No cancellation after commit.</summary>
    public Task<Transition<TState, TEvent>> DispatchAsync(TEvent signal, CancellationToken cancellation = default)
    {
        if (cancellation.IsCancellationRequested) {
            return Task.FromCanceled<Transition<TState, TEvent>>(cancellation);
        }
        var receipt = new TaskCompletionSource<Transition<TState, TEvent>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_inbox.Writer.TryWrite(new(signal, cancellation, receipt))) {
            receipt.TrySetException(new ObjectDisposedException(nameof(StateMachine<TState, TEvent>)));
        }
        return receipt.Task;
    }

    private async Task ConsumeAsync()
    {
        await foreach (var item in _inbox.Reader.ReadAllAsync().ConfigureAwait(false)) {
            if (item.Cancellation.IsCancellationRequested) {
                item.Receipt.TrySetCanceled(item.Cancellation);
                continue;
            }
            try {
                Transition<TState, TEvent> transition;
                lock (_stateLock) {
                    if (!_transitions.TryGetValue((_current, item.Event), out var destination)) {
                        throw new InvalidOperationException($"No transition for {item.Event} from {_current}.");
                    }
                    transition = new(++_sequence, _current, item.Event, destination, DateTimeOffset.UtcNow);
                    _current = destination;
                }
                if (_onEnter.TryGetValue(transition.Current, out var enterAction)) { enterAction(transition); }
                _observer?.Invoke(transition);
                item.Receipt.TrySetResult(transition);
            }
            catch (Exception exception) {
                item.Receipt.TrySetException(exception);
            }
        }
    }

    /// <summary>Rejects new events and awaits every already accepted event.</summary>
    public async ValueTask DisposeAsync()
    {
        _inbox.Writer.TryComplete();
        await _consumer.ConfigureAwait(false);
    }
}
