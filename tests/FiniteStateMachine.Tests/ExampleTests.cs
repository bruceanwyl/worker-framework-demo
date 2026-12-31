using StateMachineExamples;
using WorkerFramework.StateMachine;

namespace FiniteStateMachine.Tests;

public sealed class ExampleTests
{
    [Fact]
    public async Task TurnstileRejectsPushWhileLockedAndExecutesEntryActionsInOrder()
    {
        var actions = new List<TurnstileState>();
        await using var turnstile = Turnstile.Create(
            lockAction: transition => actions.Add(transition.Current),
            unlockAction: transition => actions.Add(transition.Current));
        await Assert.ThrowsAsync<InvalidOperationException>(() => turnstile.DispatchAsync(TurnstileEvent.Push));
        Assert.Equal(TurnstileState.Locked, turnstile.Current);

        var coin = await turnstile.DispatchAsync(TurnstileEvent.Coin);
        var push = await turnstile.DispatchAsync(TurnstileEvent.Push);
        Assert.Equal(1L, coin.Sequence);
        Assert.Equal(2L, push.Sequence);
        Assert.Equal(new[] { TurnstileState.Unlocked, TurnstileState.Locked }, actions);
        Assert.Equal(TurnstileState.Locked, turnstile.Current);
    }

    [Fact]
    public async Task WatchdogProcessesConcurrentHeartbeatsAndRecoversFromTimeout()
    {
        await using var watchdog = ConnectionWatchdog.Create();
        await watchdog.DispatchAsync(ConnectionEvent.Connect);
        await watchdog.DispatchAsync(ConnectionEvent.Established);
        var heartbeats = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            Task.Run(() => watchdog.DispatchAsync(ConnectionEvent.Heartbeat))));
        Assert.Equal(Enumerable.Range(3, 10).Select(i => (long)i), heartbeats.Select(h => h.Sequence).Order());
        Assert.All(heartbeats, receipt => Assert.Equal(ConnectionState.Online, receipt.Current));

        Assert.Equal(ConnectionState.RetryWaiting, (await watchdog.DispatchAsync(ConnectionEvent.TimedOut)).Current);
        await Assert.ThrowsAsync<InvalidOperationException>(() => watchdog.DispatchAsync(ConnectionEvent.Heartbeat));
        Assert.Equal(ConnectionState.Connecting, (await watchdog.DispatchAsync(ConnectionEvent.Retry)).Current);
        Assert.Equal(ConnectionState.Online, (await watchdog.DispatchAsync(ConnectionEvent.Established)).Current);
    }

    [Fact]
    public async Task WatchdogCanRetryFailedConnectionAttempt()
    {
        await using var watchdog = ConnectionWatchdog.Create();
        await watchdog.DispatchAsync(ConnectionEvent.Connect);
        Assert.Equal(ConnectionState.RetryWaiting, (await watchdog.DispatchAsync(ConnectionEvent.TimedOut)).Current);
        Assert.Equal(ConnectionState.Connecting, (await watchdog.DispatchAsync(ConnectionEvent.Retry)).Current);
        Assert.Equal(ConnectionState.Online, (await watchdog.DispatchAsync(ConnectionEvent.Established)).Current);
    }
}
