using StateMachineExamples;
using WorkerFramework.StateMachine;

var example = args.Length == 0 ? "all" : args[0];
if (args.Length > 1 || example is not ("all" or "turnstile" or "watchdog")) {
    Console.Error.WriteLine("Usage: StateMachineExamples [all|turnstile|watchdog]");
    return 2;
}
if (example is "all" or "turnstile") { await RunTurnstileAsync(); }
if (example is "all" or "watchdog") { await RunWatchdogAsync(); }
return 0;

static void Trace<TState, TEvent>(Transition<TState, TEvent> transition) =>
    Console.WriteLine($"#{transition.Sequence,2}: {transition.Previous} --{transition.Event}--> {transition.Current}");

static async Task RunTurnstileAsync()
{
    Console.WriteLine("\nTURNSTILE | Coin and push events; entry actions");
    await using var machine = Turnstile.Create(Trace,
        lockAction: _ => Console.WriteLine("  Entry action: simulated gate locked"),
        unlockAction: _ => Console.WriteLine("  Entry action: simulated gate unlocked"));
    Console.WriteLine($"Initial: {machine.Current}");
    try { await machine.DispatchAsync(TurnstileEvent.Push); }
    catch (InvalidOperationException) {
        Console.WriteLine($"Rejected: Push from {machine.Current}; state unchanged");
    }
    await machine.DispatchAsync(TurnstileEvent.Coin);
    await machine.DispatchAsync(TurnstileEvent.Push);
    Console.WriteLine($"Final: {machine.Current}");
}

static async Task RunWatchdogAsync()
{
    Console.WriteLine("\nWATCHDOG | Concurrent producers and simulated timer events (no network)");
    await using var machine = ConnectionWatchdog.Create(Trace);
    Console.WriteLine($"Initial: {machine.Current}");
    await machine.DispatchAsync(ConnectionEvent.Connect);
    await machine.DispatchAsync(ConnectionEvent.Established);

    // Independent producers can submit at the same time. All accepted heartbeats
    // receive ordered receipts; their arrival order is deliberately unspecified.
    var heartbeats = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
        Task.Run(() => machine.DispatchAsync(ConnectionEvent.Heartbeat))));
    Console.WriteLine($"  {heartbeats.Length} heartbeat receipts");

    // Timer expiry and retry are modeled events. The delays are illustrative,
    // not real connection monitoring or a timing guarantee.
    await Task.Delay(100);
    await machine.DispatchAsync(ConnectionEvent.TimedOut);
    await Task.Delay(100);
    await machine.DispatchAsync(ConnectionEvent.Retry);
    await machine.DispatchAsync(ConnectionEvent.Established);
    Console.WriteLine($"Final: {machine.Current}");
}
