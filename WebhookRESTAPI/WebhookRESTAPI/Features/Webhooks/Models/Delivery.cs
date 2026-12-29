using WebhookRESTAPI.Core;

namespace WebhookRESTAPI.Features.Webhooks.Models;

public enum DeliveryStatus
{
    Pending,
    Succeeded,
    Failed
}

public class Delivery : BaseModel
{
    public Guid EventId { get; set; }

    public Event Event { get; set; } = default!;

    public Guid SubscriptionId { get; set; }

    public Subscription Subscription { get; set; } = default!;

    public DeliveryStatus Status { get; set; }

    public int AttemptCount { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public int? LastStatusCode { get; set; }

    public string? LastError { get; set; }
}
