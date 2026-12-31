# Finite State Machine — two standalone examples

**A reusable event-driven component, independent of the file-processing framework.**

The library is a single [dependency-free .NET 10 project](../../src/FiniteStateMachine/FiniteStateMachine.csproj); its public generic [state machine](../../src/FiniteStateMachine/StateMachine.cs) works with any non-null state and event types. It has no knowledge of files, hosting, persistence, gates or networks. Its existing namespace is retained for source compatibility. Both examples, and the independently developed Worker Framework, reference the very same assembly.

The modern implementation revisits Bruce's [historical FiniteStateMachine repository](https://github.com/bruceanwyl/FiniteStateMachine). The old repository is a historical reference, not the code exercised here.

## 1. Turnstile

A classic two-state model demonstrates how to declare a transition graph, reject invalid input and attach actions to entry into particular states. No hardware is involved.

```mermaid
stateDiagram-v2
    [*] --> Locked
    Locked --> Unlocked: Coin / simulated unlock
    Unlocked --> Locked: Push / simulated lock
    note right of Locked: Push rejected; state unchanged
```

[Turnstile.cs](Turnstile.cs) defines the graph and entry actions. The caller dispatches and awaits receipts rather than managing threads.

```csharp
await using var machine = Turnstile.Create(
    unlockAction: _ => Console.WriteLine("Simulated unlock"),
    lockAction: _ => Console.WriteLine("Simulated lock"));

await machine.DispatchAsync(TurnstileEvent.Coin);
await machine.DispatchAsync(TurnstileEvent.Push);
```

Example trace from the verified console run:

```text
Initial: Locked
Rejected: Push from Locked; state unchanged
  Entry action: simulated gate unlocked
# 1: Locked --Coin--> Unlocked
  Entry action: simulated gate locked
# 2: Unlocked --Push--> Locked
Final: Locked
```

## 2. Connection watchdog (simulation)

A different domain, with asynchronous producers and timer-generated events. The same component orders concurrent heartbeat receipts, applies a timeout and allows reconnection. A deliberately simulated delay produces the timeout event; no sockets or network connection are opened.

```mermaid
stateDiagram-v2
    [*] --> Offline
    Offline --> Connecting: Connect
    Connecting --> Online: Established
    Online --> Online: Heartbeat
    Connecting --> RetryWaiting: TimedOut
    Online --> RetryWaiting: TimedOut
    RetryWaiting --> Connecting: Retry
```

[ConnectionWatchdog.cs](ConnectionWatchdog.cs) declares the state graph. [Program.cs](Program.cs) supplies events asynchronously, including four concurrent heartbeat submissions and simulated timer events.

```text
Initial: Offline
# 1: Offline --Connect--> Connecting
# 2: Connecting --Established--> Online
# 3: Online --Heartbeat--> Online
# 4: Online --Heartbeat--> Online
# 5: Online --Heartbeat--> Online
# 6: Online --Heartbeat--> Online
  4 heartbeat receipts
# 7: Online --TimedOut--> RetryWaiting
# 8: RetryWaiting --Retry--> Connecting
# 9: Connecting --Established--> Online
Final: Online
```

This is a model of event ordering and timeout handling, not a production networking implementation or hard-real-time guarantee. A real watchdog would need heartbeat deadline management, stale-timer cancellation/generation checks, and an explicit overload policy.

## Run independently

From the repository root with Docker (no .NET installation on the host):

```sh
docker run --rm --network none -u "$(id -u):$(id -g)" \
  -e DOTNET_CLI_HOME=/tmp/dotnet -e HOME=/tmp \
  -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet run --project examples/StateMachineExamples -- all
```

Replace `all` with `turnstile` or `watchdog` to run just that example. If you already have the .NET 10 SDK, use `dotnet run --project examples/StateMachineExamples -- all` directly. Neither example needs the worker container, configuration, database, or network.

## Engineering evidence

[Independent state machine tests](../../tests/FiniteStateMachine.Tests/StateMachineTests.cs) cover 2,000 concurrent event submissions, rejection, callback failure, reentrant enqueue, cancellation, entry actions, and draining accepted work on disposal. [Example tests](../../tests/FiniteStateMachine.Tests/ExampleTests.cs) verify the actual graphs, entry action order, concurrent heartbeat receipts and both timeout paths. All ten independent state-machine tests passed. The [Worker Framework](../../README.md) uses the same assembly and has its own eighteen tests.

The library serializes transitions through one logical consumer on an asynchronous channel. It is time-responsive but does not imply predictable hard-real-time scheduling. It has no dedicated thread, and observers must not synchronously wait for events posted back into the same consumer.
