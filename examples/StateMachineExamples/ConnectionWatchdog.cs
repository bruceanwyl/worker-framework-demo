using WorkerFramework.StateMachine;

namespace StateMachineExamples;

public enum ConnectionState { Offline, Connecting, Online, RetryWaiting }
public enum ConnectionEvent { Connect, Established, Heartbeat, TimedOut, Retry }

/// <summary>A simulated connection lifecycle driven by explicit events, not a network client.</summary>
public static class ConnectionWatchdog
{
    public static StateMachine<ConnectionState, ConnectionEvent> Create(
        Action<Transition<ConnectionState, ConnectionEvent>>? observer = null) =>
        new(ConnectionState.Offline, new Dictionary<(ConnectionState, ConnectionEvent), ConnectionState> {
            [(ConnectionState.Offline, ConnectionEvent.Connect)] = ConnectionState.Connecting,
            [(ConnectionState.Connecting, ConnectionEvent.Established)] = ConnectionState.Online,
            [(ConnectionState.Online, ConnectionEvent.Heartbeat)] = ConnectionState.Online,
            [(ConnectionState.Connecting, ConnectionEvent.TimedOut)] = ConnectionState.RetryWaiting,
            [(ConnectionState.Online, ConnectionEvent.TimedOut)] = ConnectionState.RetryWaiting,
            [(ConnectionState.RetryWaiting, ConnectionEvent.Retry)] = ConnectionState.Connecting
        }, observer);
}
