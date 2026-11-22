using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FacilityInspection.Infrastructure.Storage;

/// <summary>API プロセス内で <see cref="PhotoMaintenance"/> を定期実行する（単一ホスト運用前提）。</summary>
public sealed class PhotoReconcileWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<StorageOptions> options,
    ILogger<PhotoReconcileWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.ReconcileEnabled)
        {
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Max(30, options.Value.ReconcileIntervalSeconds));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PhotoMaintenance>().RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // 1回の失敗でワーカーを止めない
            catch (Exception ex)
#pragma warning restore CA1031
            {
                logger.LogError(ex, "Photo maintenance failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
