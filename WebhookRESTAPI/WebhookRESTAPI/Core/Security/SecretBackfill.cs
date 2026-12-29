using Microsoft.EntityFrameworkCore;
using WebhookRESTAPI.Data;

namespace WebhookRESTAPI.Core.Security;

public static class SecretBackfill
{
    /// <summary>
    /// Encrypts secrets saved before encryption existed. Safe to run more than once.
    /// </summary>
    public static async Task RunAsync(ApplicationDbContext dbContext, ISecretProtector protector, CancellationToken cancellationToken)
    {
        var subscriptions = await dbContext.Subscriptions
            .Where(sub => sub.Secret != null && !sub.SecretIsProtected)
            .ToListAsync(cancellationToken);

        foreach (var subscription in subscriptions)
        {
            subscription.Secret = protector.Protect(subscription.Secret!);
            subscription.SecretIsProtected = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
