using System.Globalization;
using System.Net.Mime;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WebhookRESTAPI.Core.Security;
using WebhookRESTAPI.Data;
using WebhookRESTAPI.Features.Webhooks.Models;

namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

public class DeliveryProcessor(
    ApplicationDbContext dbContext,
    IHttpClientFactory httpClientFactory,
    ISecretProtector protector,
    DeliveryOptions options,
    TimeProvider timeProvider,
    ILogger<DeliveryProcessor> logger)
{
    public const string HttpClientName = "Webhooks";
    private const int BatchSize = 20;

    public async Task ProcessDueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var deliveries = await dbContext.Deliveries
            .Include(delivery => delivery.Event)
            .Include(delivery => delivery.Subscription)
            .Where(delivery => delivery.Status == DeliveryStatus.Pending && delivery.NextAttemptAt <= now)
            .OrderBy(delivery => delivery.NextAttemptAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        // Sent side by side so one slow receiver doesn't hold up the rest.
        await Task.WhenAll(deliveries.Select(delivery => AttemptAsync(delivery, cancellationToken)));

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task AttemptAsync(Delivery delivery, CancellationToken cancellationToken)
    {
        var subscription = delivery.Subscription;
        delivery.LastUpdated = timeProvider.GetUtcNow();

        if (!subscription.IsActive)
        {
            GiveUp(delivery, "Subscription was deleted");
            return;
        }

        if (subscription.Secret is null)
        {
            GiveUp(delivery, "Subscription has no secret");
            return;
        }

        if (!options.IsAllowedCallbackUrl(subscription.CallbackUrl))
        {
            GiveUp(delivery, "Callback URL must be an absolute HTTPS URL");
            return;
        }

        delivery.AttemptCount++;

        try
        {
            using var request = BuildRequest(delivery, protector.Unprotect(subscription.Secret));
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            delivery.LastStatusCode = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
            {
                delivery.Status = DeliveryStatus.Succeeded;
                delivery.LastError = null;
                return;
            }

            ScheduleRetry(delivery, $"Receiver returned {(int)response.StatusCode}");
        }
        catch (HttpRequestException exception)
        {
            delivery.LastStatusCode = null;
            ScheduleRetry(delivery, exception.Message);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            delivery.LastStatusCode = null;
            ScheduleRetry(delivery, "Timed out");
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            // Usually a wrong key. Retrying gives time to fix the setting.
            logger.LogError(exception, "Could not decrypt the secret for subscription {SubscriptionId}", subscription.Id);
            ScheduleRetry(delivery, "Could not decrypt the secret");
        }
    }

    private HttpRequestMessage BuildRequest(Delivery delivery, string secret)
    {
        var timestamp = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        var payload = delivery.Event.Payload;

        var request = new HttpRequestMessage(HttpMethod.Post, delivery.Subscription.CallbackUrl)
        {
            Content = new StringContent(payload, Encoding.UTF8, MediaTypeNames.Application.Json)
        };
        request.Headers.Add("X-Webhook-Id", delivery.Id.ToString());
        request.Headers.Add("X-Webhook-Event", delivery.Event.EventType.ToString());
        request.Headers.Add("X-Webhook-Timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("X-Webhook-Signature", WebhookSigner.Sign(secret, timestamp, payload));

        return request;
    }

    private void ScheduleRetry(Delivery delivery, string error)
    {
        var delay = RetrySchedule.DelayAfter(delivery.AttemptCount);
        if (delay is null)
        {
            GiveUp(delivery, error);
            return;
        }

        delivery.LastError = error;
        delivery.NextAttemptAt = timeProvider.GetUtcNow() + delay.Value;
    }

    private void GiveUp(Delivery delivery, string error)
    {
        delivery.Status = DeliveryStatus.Failed;
        delivery.LastError = error;
        logger.LogWarning("Delivery {DeliveryId} failed for good", delivery.Id);
    }
}
