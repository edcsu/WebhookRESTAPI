using Microsoft.EntityFrameworkCore;
using WebhookRESTAPI.Data;
using WebhookRESTAPI.Features.Webhooks.Models;

namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

public class DeliveryScheduler(ApplicationDbContext dbContext, TimeProvider timeProvider)
{
    /// <summary>
    /// Saves the event and one pending delivery per matching subscription, all in one save.
    /// </summary>
    public async Task SaveEventAsync(EventType eventType, string payload, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var newEvent = new Event
        {
            EventType = eventType,
            Payload = payload,
            CreatedAt = now,
            Timestamp = now,
            LastUpdated = now
        };

        var subscriptionIds = await dbContext.Subscriptions
            .Where(sub => sub.IsActive && sub.EventType == eventType)
            .Select(sub => sub.Id)
            .ToListAsync(cancellationToken);

        dbContext.Events.Add(newEvent);
        dbContext.Deliveries.AddRange(subscriptionIds.Select(id => new Delivery
        {
            Event = newEvent,
            SubscriptionId = id,
            Status = DeliveryStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
            LastUpdated = now
        }));

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
