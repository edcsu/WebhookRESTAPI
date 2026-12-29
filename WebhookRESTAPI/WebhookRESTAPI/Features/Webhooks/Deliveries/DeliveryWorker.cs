namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

/// <summary>
/// Checks for due deliveries every few seconds. Assumes only one app instance is running.
/// </summary>
public class DeliveryWorker(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<DeliveryWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<DeliveryProcessor>();
                await processor.ProcessDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // Background job boundary: log it and try again on the next tick.
                logger.LogError(exception, "Delivery run failed");
            }
        }
    }
}
