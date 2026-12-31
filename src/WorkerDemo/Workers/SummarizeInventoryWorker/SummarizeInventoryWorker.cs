using System.Text.Json;

namespace WorkerDemo.Workers;

/// <summary>Produces aggregate JSON from the same validated input contract.</summary>
public sealed class SummarizeInventoryWorker : CsvInventoryWorker
{
    protected override JsonElement CreateResult(IReadOnlyList<Item> records, decimal total) =>
        JsonSerializer.SerializeToElement(new {
            products = records.Count, units = records.Sum(row => (long)row.Quantity), totalValue = total
        });
}
