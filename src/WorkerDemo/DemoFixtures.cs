using WorkerFramework.Configuration;

namespace WorkerDemo;

/// <summary>Creates explicitly synthetic sample inputs without overwriting existing files.</summary>
internal static class DemoFixtures
{
    public static void Seed(IEnumerable<(WorkerDefinition Definition, WorkerPaths Paths)> workers)
    {
        foreach (var (definition, paths) in workers) {
            var suffix = definition.Name == "inventory" ? "A" : "B";
            Drop(paths.Input, "stock-01.csv", $"Sku,Quantity,UnitPrice\nTR-{suffix}01,12,14.50\nTR-{suffix}02,8,22.00\n");
            Drop(paths.Input, "copy-01.csv", $"Sku,Quantity,UnitPrice\nTR-{suffix}01,12,14.50\nTR-{suffix}02,8,22.00\n");
            Drop(paths.Input, "retry-02.csv", $"Sku,Quantity,UnitPrice\nRT-{suffix}01,7,31.25\n");
            Drop(paths.Input, "invalid-03.csv", "Sku,Quantity,UnitPrice\nBAD,-4,9.95\n");
            Drop(paths.Input, "fail-04.csv", $"Sku,Quantity,UnitPrice\nLF-{suffix}01,2,10.00\n");
        }
    }

    private static void Drop(string directory, string name, string contents)
    {
        var destination = Path.Combine(directory, name);
        if (File.Exists(destination)) { return; }
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        File.WriteAllText(temporary, contents);
        File.Move(temporary, destination, false);
    }
}
