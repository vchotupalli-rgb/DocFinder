using DocFinder.Core.Ingestion;
using DocFinder.Core.Models;

namespace DocFinder.Api.Services;

/// <summary>Background job that re-syncs all configured sources on a fixed interval.</summary>
public sealed class SyncWorker(
    IngestionService ingestion,
    DocFinderOptions options,
    ILogger<SyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let the app finish starting before the first sync.
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);

        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Sync.IntervalMinutes));
        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                logger.LogInformation("Starting scheduled sync of {Count} sources", options.Sources.Count);
                await ingestion.SyncAsync(options.Sources, stoppingToken);
                logger.LogInformation("Scheduled sync complete");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Scheduled sync failed; will retry on next interval");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
