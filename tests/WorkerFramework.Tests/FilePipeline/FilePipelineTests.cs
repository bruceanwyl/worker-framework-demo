using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using WorkerFramework.Configuration;
using WorkerFramework.FileJobs;
using WorkerFramework.Pipeline;
using DurableJobStore = WorkerFramework.JobStore.JobStore;

namespace WorkerFramework.Tests.FilePipeline;

public sealed class FilePipelineTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "worker-tests-" + Guid.NewGuid().ToString("N"));
    private readonly WorkerDefinition _definition = new() {
        Name = "demo", Kind = "test", InputFolder = "in", OutputFolder = "out", WorkFolder = "work",
        ArchiveFolder = "archive", QuarantineFolder = "invalid", MaxAttempts = 3, RetryIntervalSeconds = 1
    };
    private readonly WorkerPaths _paths;
    private readonly DurableJobStore _store;

    public FilePipelineTests()
    {
        _paths = _definition.Resolve(_root);
        _paths.Create();
        _store = new(_definition, _paths);
    }

    private sealed class Transformer(Func<FileWorkContext, JsonElement>? behavior = null) : IFileWorker
    {
        public int Calls { get; private set; }
        public Task<JsonElement> TransformAsync(FileWorkContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            return Task.FromResult(behavior?.Invoke(context) ?? JsonSerializer.SerializeToElement(new { ok = true }));
        }
    }

    private WorkerFramework.Pipeline.FilePipeline Pipeline(Transformer worker) =>
        new(_definition, _store, worker, NullLogger.Instance);

    private void Drop(string name, string body) => File.WriteAllText(Path.Combine(_paths.Input, name), body);

    private FileJob One() => Assert.Single(_store.ReadAll());
    private string WorkFolder(FileJob job) => Path.Combine(_paths.Work, job.Id.ToString("D"));

    private void AdvanceDue(FileJob job)
    {
        job.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        DurableJobStore.Save(WorkFolder(job), job);
    }

    [Fact]
    public async Task SuccessfulFilePublishesAndArchivesOnce()
    {
        Drop("one.csv", "a,b\n1,2\n");
        var worker = new Transformer();
        await Pipeline(worker).RunOnceAsync();
        var job = One();
        Assert.Equal(JobStatus.Completed, job.Status);
        Assert.Equal(1, job.Attempts);
        Assert.Equal(1, worker.Calls);
        Assert.True(File.Exists(Path.Combine(_paths.Output, job.OutputName!)));
        Assert.True(Directory.Exists(Path.Combine(_paths.Archive, job.Id.ToString("D"))));
        Assert.Empty(Directory.GetFiles(_paths.Input));
        await Pipeline(worker).RunOnceAsync();
        Assert.Equal(1, worker.Calls);
        Assert.Single(Directory.GetFiles(_paths.Output, "*.json"));
    }

    [Fact]
    public async Task IdenticalFilesDoNotRepublishEvenAfterNewPipelineInstance()
    {
        Drop("first.csv", "same");
        var first = new Transformer();
        await Pipeline(first).RunOnceAsync();
        var path = Assert.Single(Directory.GetFiles(_paths.Output, "*.json"));
        var original = File.ReadAllBytes(path);
        Drop("second.csv", "same");
        var restarted = new Transformer();
        await Pipeline(restarted).RunOnceAsync();
        Assert.Equal(0, restarted.Calls);
        Assert.Single(Directory.GetFiles(_paths.Output, "*.json"));
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Contains(_store.ReadAll(), j => j.Status == JobStatus.Duplicate && j.Attempts == 0);
    }

    [Fact]
    public async Task CrashAfterPublicationBeforeArchiveRecoversWithoutCallingTransformer()
    {
        Drop("one.csv", "source");
        await Pipeline(new Transformer()).RunOnceAsync();
        var job = One();
        var output = Assert.Single(Directory.GetFiles(_paths.Output, "*.json"));
        var bytes = File.ReadAllBytes(output);
        Directory.Move(Path.Combine(_paths.Archive, job.Id.ToString("D")), WorkFolder(job));
        job.Record(JobStatus.Processing, "Simulated interrupted manifest commit");
        job.OutputName = null;
        DurableJobStore.Save(WorkFolder(job), job);
        var restarted = new Transformer();
        await Pipeline(restarted).RunOnceAsync();
        Assert.Equal(0, restarted.Calls);
        Assert.Equal(JobStatus.Completed, One().Status);
        Assert.Equal(bytes, File.ReadAllBytes(output));
        Assert.Contains(One().History, e => e.Detail.Contains("Recovered previously committed"));
    }

    [Fact]
    public async Task CrashAfterClaimBeforeManifestIsRecovered()
    {
        var id = Guid.CreateVersion7();
        var source = Path.Combine(_paths.Work, id.ToString("D"), "source");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "orphan.csv"), "valid");
        await Pipeline(new Transformer()).RunOnceAsync();
        Assert.Equal(id, One().Id);
        Assert.Equal(JobStatus.Completed, One().Status);
        Assert.Contains(One().History, e => e.Detail.Contains("Recovered claim"));
    }

    [Fact]
    public async Task RetryPolicyPersistsAcrossPipelineRestartAndWaitsUntilDue()
    {
        Drop("retry.csv", "transient");
        var initial = new Transformer(_ => throw new TransientWorkerException("wait"));
        await Pipeline(initial).RunOnceAsync();
        var retry = One();
        Assert.Equal(JobStatus.Retrying, retry.Status);
        Assert.Equal(1, retry.Attempts);
        Assert.NotNull(retry.NextAttemptAt);
        await Pipeline(initial).RunOnceAsync();
        Assert.Equal(1, initial.Calls);
        AdvanceDue(retry);
        var restarted = new Transformer();
        await Pipeline(restarted).RunOnceAsync();
        Assert.Equal(JobStatus.Completed, One().Status);
        Assert.Equal(2, One().Attempts);
        Assert.Equal(1, restarted.Calls);
        Assert.Contains(One().History, e => e.Status == JobStatus.Retrying);
    }

    [Fact]
    public async Task RetryExhaustionQuarantinesWithoutPublishing()
    {
        Drop("fail.csv", "permanent outage");
        var worker = new Transformer(_ => throw new TransientWorkerException("wait"));
        for (var i = 0; i < _definition.MaxAttempts; i++) {
            await Pipeline(worker).RunOnceAsync();
            var job = One();
            if (!job.Terminal) { AdvanceDue(job); }
        }
        Assert.Equal(JobStatus.Quarantined, One().Status);
        Assert.Equal(3, One().Attempts);
        Assert.Empty(Directory.GetFiles(_paths.Output, "*.json"));
        Assert.True(Directory.Exists(Path.Combine(_paths.Quarantine, One().Id.ToString("D"))));
    }

    [Fact]
    public async Task InvalidFileIsQuarantinedImmediately()
    {
        Drop("bad.csv", "invalid");
        var worker = new Transformer(_ => throw new InvalidFileException("Invalid row"));
        await Pipeline(worker).RunOnceAsync();
        Assert.Equal(JobStatus.Quarantined, One().Status);
        Assert.Equal(1, One().Attempts);
        Assert.Empty(Directory.GetFiles(_paths.Output, "*.json"));
    }

    [Fact]
    public async Task CancelledTransformationLeavesClaimForRestart()
    {
        Drop("cancel.csv", "some input");
        using var cancellation = new CancellationTokenSource();
        var initial = new Transformer(_ => {
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
            return default;
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Pipeline(initial).RunOnceAsync(cancellation.Token));
        Assert.Equal(JobStatus.Processing, One().Status);
        Assert.Empty(Directory.GetFiles(_paths.Output));
        await Pipeline(new Transformer()).RunOnceAsync();
        Assert.Equal(JobStatus.Completed, One().Status);
        Assert.Equal(2, One().Attempts);
    }

    [Fact]
    public async Task WrongExistingOutputFailsClosed()
    {
        Drop("first.csv", "immutable");
        await Pipeline(new Transformer()).RunOnceAsync();
        var output = Assert.Single(Directory.GetFiles(_paths.Output, "*.json"));
        File.WriteAllText(output, "{}");
        Drop("second.csv", "immutable");
        var worker = new Transformer();
        await Pipeline(worker).RunOnceAsync();
        Assert.Equal(0, worker.Calls);
        Assert.Equal("{}", File.ReadAllText(output));
        Assert.Contains(_store.ReadAll(), j => j.Status == JobStatus.Quarantined);
    }

    [Fact]
    public async Task PartialFileDoesNotMatchConfiguredInboxMask()
    {
        Drop("upload.csv.part", "not yet committed");
        await Pipeline(new Transformer()).RunOnceAsync();
        Assert.Empty(_store.ReadAll());
        Assert.Single(Directory.GetFiles(_paths.Input));
    }

    [Fact]
    public void FolderEscapeOrOverlapIsRejected()
    {
        _definition.InputFolder = "../outside";
        Assert.Throws<ArgumentException>(() => _definition.Resolve(_root));
        _definition.InputFolder = "work/in";
        Assert.Throws<ArgumentException>(() => _definition.Resolve(_root));
        _definition.InputFolder = "WORK/";
        Assert.Throws<ArgumentException>(() => _definition.Resolve(_root));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
