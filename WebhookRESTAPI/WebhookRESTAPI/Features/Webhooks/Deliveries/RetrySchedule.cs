namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

public static class RetrySchedule
{
    private static readonly TimeSpan[] Delays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(2)
    ];

    /// <summary>
    /// How long to wait after a failed attempt, or null when there are no retries left.
    /// </summary>
    public static TimeSpan? DelayAfter(int attemptCount) =>
        attemptCount <= Delays.Length ? Delays[attemptCount - 1] : null;
}
