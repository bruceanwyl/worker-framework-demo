using System.Text.Json;

namespace WorkerDemo.Workers;

/// <summary>Produces one normalized JSON item for each validated input row.</summary>
public sealed class NormalizeInventoryWorker : CsvInventoryWorker
{
    protected override JsonElement CreateResult(IReadOnlyList<Item> records, decimal total) =>
        JsonSerializer.SerializeToElement(new {
            items = records.Select(row => new { sku = row.Sku, quantity = row.Quantity, unitPrice = row.UnitPrice }),
            totalValue = total
        });
}
