using WorkerFramework.StateMachine;

namespace StateMachineExamples;

public enum TurnstileState { Locked, Unlocked }
public enum TurnstileEvent { Coin, Push }

/// <summary>A toy example of event-driven access control, with no hardware.</summary>
public static class Turnstile
{
    public static StateMachine<TurnstileState, TurnstileEvent> Create(
        Action<Transition<TurnstileState, TurnstileEvent>>? observer = null,
        Action<Transition<TurnstileState, TurnstileEvent>>? lockAction = null,
        Action<Transition<TurnstileState, TurnstileEvent>>? unlockAction = null)
    {
        var graph = new Dictionary<(TurnstileState, TurnstileEvent), TurnstileState> {
            [(TurnstileState.Locked, TurnstileEvent.Coin)] = TurnstileState.Unlocked,
            [(TurnstileState.Unlocked, TurnstileEvent.Push)] = TurnstileState.Locked
        };
        var actions = new Dictionary<TurnstileState, Action<Transition<TurnstileState, TurnstileEvent>>>();
        if (lockAction is not null) { actions[TurnstileState.Locked] = lockAction; }
        if (unlockAction is not null) { actions[TurnstileState.Unlocked] = unlockAction; }

        // The initial state represents an already locked simulated gate.
        return new(TurnstileState.Locked, graph, observer, actions);
    }
}
