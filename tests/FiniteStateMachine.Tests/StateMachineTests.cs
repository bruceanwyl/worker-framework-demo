using WorkerFramework.StateMachine;

namespace FiniteStateMachine.Tests;

public sealed class StateMachineTests
{
    [Fact]
    public async Task ConcurrentProducersEachReceiveOneOrderedReceipt()
    {
        var graph = new Dictionary<(int, string), int> { [(0, "tick")] = 0 };
        await using var machine = new StateMachine<int, string>(0, graph);
        var receipts = await Task.WhenAll(Enumerable.Range(0, 2000)
            .Select(_ => Task.Run(() => machine.DispatchAsync("tick"))));
        Assert.Equal(Enumerable.Range(1, 2000).Select(i => (long)i), receipts.Select(r => r.Sequence).Order());
        Assert.All(receipts, r => Assert.Equal(0, r.Current));
    }

    [Fact]
    public async Task InvalidEventDoesNotStrandNextEvent()
    {
        await using var machine = new StateMachine<int, string>(0,
            new Dictionary<(int, string), int> { [(0, "go")] = 1 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => machine.DispatchAsync("bad"));
        var receipt = await machine.DispatchAsync("go");
        Assert.Equal(1, receipt.Current);
        Assert.Equal(1, receipt.Sequence);
        Assert.Equal(1, machine.Current);
    }

    [Fact]
    public async Task ObserverFailureCommitsStateButDoesNotStrandQueue()
    {
        var graph = new Dictionary<(int, string), int> { [(0, "go")] = 1, [(1, "next")] = 2 };
        await using var machine = new StateMachine<int, string>(0, graph,
            transition => { if (transition.Event == "go") { throw new FormatException("callback failed"); } });
        await Assert.ThrowsAsync<FormatException>(() => machine.DispatchAsync("go"));
        Assert.Equal(1, machine.Current);
        Assert.Equal(2, (await machine.DispatchAsync("next")).Current);
    }

    [Fact]
    public async Task ReentrantObserverCanQueueFollowUpWithoutDeadlock()
    {
        Task<Transition<int, string>>? following = null;
        StateMachine<int, string>? machine = null;
        machine = new(0, new Dictionary<(int, string), int> { [(0, "go")] = 1, [(1, "next")] = 2 },
            transition => {
                if (transition.Event == "go") { following = machine!.DispatchAsync("next"); }
            });
        await using (machine) {
            var first = await machine.DispatchAsync("go");
            Assert.Equal(1, first.Sequence);
            Assert.NotNull(following);
            Assert.Equal(2, (await following.WaitAsync(TimeSpan.FromSeconds(3))).Current);
        }
    }

    [Fact]
    public async Task CancellationBeforeTransitionDoesNotCommit()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var gate = new ManualResetEventSlim();
        var machine = new StateMachine<int, string>(0,
            new Dictionary<(int, string), int> { [(0, "hold")] = 1, [(1, "go")] = 2 },
            transition => { if (transition.Event == "hold") { entered.SetResult(); gate.Wait(TimeSpan.FromSeconds(5)); } });
        await using (machine) {
            var first = machine.DispatchAsync("hold");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            using var cancellation = new CancellationTokenSource();
            var pending = machine.DispatchAsync("go", cancellation.Token);
            cancellation.Cancel();
            gate.Set();
            await first;
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
            Assert.Equal(1, machine.Current);
            Assert.Equal(2, (await machine.DispatchAsync("go")).Current);
        }
    }

    [Fact]
    public async Task EntryActionsRunAfterCommitIncludingIntentionalSelfTransitions()
    {
        var entered = new List<int>();
        var graph = new Dictionary<(int, string), int> { [(0, "go")] = 1, [(1, "again")] = 1 };
        StateMachine<int, string>? machine = null;
        machine = new(0, graph, onEnter: new Dictionary<int, Action<Transition<int, string>>> {
            [1] = transition => {
                entered.Add(transition.Current);
                Assert.Equal(transition.Current, machine!.Current);
            }
        });
        await using (machine) {
            await machine.DispatchAsync("go");
            await machine.DispatchAsync("again");
            Assert.Equal(new[] { 1, 1 }, entered);
        }
    }

    [Fact]
    public async Task DisposeDrainsAcceptedWorkAndRejectsFutureEvents()
    {
        var machine = new StateMachine<int, string>(0,
            new Dictionary<(int, string), int> { [(0, "tick")] = 0 });
        var accepted = Enumerable.Range(0, 400).Select(_ => machine.DispatchAsync("tick")).ToArray();
        await machine.DisposeAsync();
        Assert.All(accepted, task => Assert.True(task.IsCompletedSuccessfully));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => machine.DispatchAsync("tick"));
    }
}
