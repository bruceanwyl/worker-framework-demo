using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WorkerFramework.Configuration;
using WorkerFramework.Hosting;
using WorkerFramework.JobStore;

namespace WorkerDemo.Dashboard;

/// <summary>Describes a dashboard's read-only view of one configured worker.</summary>
internal sealed record DashboardWorker(WorkerDefinition Definition, WorkerPaths Paths, JobStore Store);

/// <summary>Writes a live local HTML report atomically. No server or inbound port is required.</summary>
internal sealed class DashboardService(string root, DashboardWorker[] workers, WorkerMonitor monitor,
    ILogger<DashboardService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try {
            while (!stoppingToken.IsCancellationRequested) {
                try {
                    var snapshots = monitor.Snapshot();
                    var views = workers.Select(worker => new DashboardView(worker.Definition, worker.Paths,
                        snapshots.SingleOrDefault(s => s.Name == worker.Definition.Name),
                        worker.Store.ReadAll().GroupBy(j => j.Id).Select(g => g.Last()).ToArray())).ToArray();
                    var output = Path.Combine(root, "dashboard.html");
                    var temporary = output + ".tmp";
                    await File.WriteAllTextAsync(temporary, DashboardRenderer.Render(views), stoppingToken);
                    File.Move(temporary, output, true);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception exception) {
                    logger.LogWarning(exception, "Dashboard refresh failed; previous snapshot retained");
                }
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally {
            // Last report remains available after the host stops.
        }
    }
}
