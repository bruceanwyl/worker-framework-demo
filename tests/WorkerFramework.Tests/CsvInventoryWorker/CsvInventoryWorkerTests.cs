using WorkerDemo.Workers;
using WorkerFramework.FileJobs;

namespace WorkerFramework.Tests.CsvInventoryWorker;

public sealed class CsvInventoryWorkerTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    [Fact]
    public async Task QuotedCsvIsParsedAndNormalized()
    {
        File.WriteAllText(_path, "Sku,Quantity,UnitPrice\n\"ABC,01\",3,4.50\n");
        var result = await new NormalizeInventoryWorker().TransformAsync(
            new(Guid.CreateVersion7(), "normal.csv", _path, 1), default);
        Assert.Equal("ABC,01", result.GetProperty("items")[0].GetProperty("sku").GetString());
        Assert.Equal(13.50m, result.GetProperty("totalValue").GetDecimal());
    }

    [Fact]
    public async Task AggregatePluginUsesSameContract()
    {
        File.WriteAllText(_path, "Sku,Quantity,UnitPrice\nA,3,4.50\nB,2,1.25\n");
        var result = await new SummarizeInventoryWorker().TransformAsync(
            new(Guid.CreateVersion7(), "normal.csv", _path, 1), default);
        Assert.Equal(5, result.GetProperty("units").GetInt64());
        Assert.Equal(16m, result.GetProperty("totalValue").GetDecimal());
    }

    [Theory]
    [InlineData("Other,Quantity,UnitPrice\nA,2,1")]
    [InlineData("Sku,Quantity,UnitPrice\nA,-2,1")]
    [InlineData("Sku,Quantity,UnitPrice\nA,2,1\nA,1,2")]
    [InlineData("Sku,Quantity,UnitPrice\n")]
    public async Task InvalidInputsFailPermanently(string csv)
    {
        File.WriteAllText(_path, csv);
        await Assert.ThrowsAsync<InvalidFileException>(() => new NormalizeInventoryWorker()
            .TransformAsync(new(Guid.CreateVersion7(), "bad.csv", _path, 1), default));
    }

    [Fact]
    public async Task SyntheticTransientFailureSucceedsOnThirdAttempt()
    {
        File.WriteAllText(_path, "Sku,Quantity,UnitPrice\nA,2,1");
        var worker = new NormalizeInventoryWorker();
        await Assert.ThrowsAsync<TransientWorkerException>(() => worker.TransformAsync(new(Guid.CreateVersion7(), "retry-demo.csv", _path, 1), default));
        var result = await worker.TransformAsync(new(Guid.CreateVersion7(), "retry-demo.csv", _path, 3), default);
        Assert.Equal(2m, result.GetProperty("totalValue").GetDecimal());
    }

    public void Dispose() => File.Delete(_path);
}
