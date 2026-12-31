using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WorkerDemo;
using WorkerDemo.Dashboard;
using WorkerDemo.Workers;
using WorkerFramework.Configuration;
using WorkerFramework.FileJobs;
using WorkerFramework.Hosting;
using WorkerFramework.JobStore;

var builder = Host.CreateApplicationBuilder(args.Where(a => a is not ("--seed-demo" or "--seed-only")).ToArray());
var root = Path.GetFullPath(builder.Configuration["DataRoot"] ?? ".data");
var definitions = builder.Configuration.GetSection("Workers").Get<WorkerDefinition[]>() ??
    throw new InvalidOperationException("Configure at least one worker.");
if (definitions.Length == 0 || definitions.Select(d => d.Name).Distinct(StringComparer.Ordinal).Count() != definitions.Length) {
    throw new InvalidOperationException("Configure unique worker names.");
}
var configured = definitions.Select(d => (Definition: d, Paths: d.Resolve(root))).ToArray();
WorkerDefinition.ValidateDisjoint(configured.SelectMany(c => c.Paths.All));

var plugins = new Dictionary<string, Func<IFileWorker>>(StringComparer.Ordinal) {
    ["normalize"] = () => new NormalizeInventoryWorker(),
    ["summarize"] = () => new SummarizeInventoryWorker()
};
foreach (var (definition, _) in configured) {
    if (!plugins.ContainsKey(definition.Kind)) { throw new InvalidOperationException($"Unknown worker kind '{definition.Kind}'."); }
}

Directory.CreateDirectory(root);
foreach (var (_, paths) in configured) { paths.Create(); }
if (args.Contains("--seed-demo", StringComparer.Ordinal) || args.Contains("--seed-only", StringComparer.Ordinal)) { DemoFixtures.Seed(configured); }
if (args.Contains("--seed-only", StringComparer.Ordinal)) { return; }

builder.Services.AddSingleton<WorkerMonitor>();
foreach (var (definition, paths) in configured) {
    builder.Services.AddSingleton<IHostedService>(services => new WorkerService(definition, paths,
        plugins[definition.Kind](), services.GetRequiredService<ILogger<WorkerService>>(),
        services.GetRequiredService<WorkerMonitor>()));
}
builder.Services.AddSingleton<IHostedService>(services => new DashboardService(root,
    configured.Select(c => new DashboardWorker(c.Definition, c.Paths, new JobStore(c.Definition, c.Paths))).ToArray(),
    services.GetRequiredService<WorkerMonitor>(), services.GetRequiredService<ILogger<DashboardService>>()));

using var host = builder.Build();
await host.RunAsync();
