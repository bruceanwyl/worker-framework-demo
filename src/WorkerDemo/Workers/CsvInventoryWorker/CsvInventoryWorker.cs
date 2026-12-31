using System.Globalization;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;
using WorkerFramework.FileJobs;

namespace WorkerDemo.Workers;

/// <summary>Fictional, deterministic inventory transformation with no external side effects.</summary>
public abstract class CsvInventoryWorker : IFileWorker
{
    protected sealed record Item(string Sku, int Quantity, decimal UnitPrice);

    protected abstract JsonElement CreateResult(IReadOnlyList<Item> records, decimal total);

    public Task<JsonElement> TransformAsync(FileWorkContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.OriginalName.StartsWith("retry-", StringComparison.Ordinal) && context.Attempt <= 2) {
            throw new TransientWorkerException("Synthetic upstream timeout (demo only)");
        }
        if (context.OriginalName.StartsWith("fail-", StringComparison.Ordinal)) {
            throw new TransientWorkerException("Synthetic persistent failure (demo only)");
        }

        try {
            using var parser = new TextFieldParser(context.InputPath, System.Text.Encoding.UTF8, true);
            parser.TextFieldType = FieldType.Delimited;
            parser.SetDelimiters(",");
            parser.HasFieldsEnclosedInQuotes = true;
            parser.TrimWhiteSpace = true;
            var header = parser.ReadFields();
            if (header is null || !header.SequenceEqual(["Sku", "Quantity", "UnitPrice"], StringComparer.OrdinalIgnoreCase)) {
                throw new InvalidFileException("Expected CSV header: Sku,Quantity,UnitPrice");
            }
            var records = new List<Item>();
            var identifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!parser.EndOfData) {
                cancellationToken.ThrowIfCancellationRequested();
                var fields = parser.ReadFields();
                if (fields is null || fields.Length != 3 || string.IsNullOrWhiteSpace(fields[0]) ||
                    !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var quantity) ||
                    quantity < 0 ||
                    !decimal.TryParse(fields[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price) ||
                    price < 0 || price > 1000000 || !identifiers.Add(fields[0])) {
                    throw new InvalidFileException($"Invalid or duplicate inventory row at record {records.Count + 1}");
                }
                records.Add(new(fields[0], quantity, price));
                if (records.Count > 10000) { throw new InvalidFileException("Demo limits files to 10,000 rows"); }
            }
            if (records.Count == 0) { throw new InvalidFileException("No inventory rows"); }
            var total = records.Sum(row => row.Quantity * row.UnitPrice);
            return Task.FromResult(CreateResult(records, total));
        }
        catch (MalformedLineException) {
            throw new InvalidFileException("Malformed CSV quoting");
        }
        catch (OverflowException) {
            throw new InvalidFileException("Numeric totals exceed the supported range");
        }
    }
}
