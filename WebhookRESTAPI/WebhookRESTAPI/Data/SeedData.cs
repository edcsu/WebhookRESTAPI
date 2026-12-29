using Microsoft.EntityFrameworkCore;
using WebhookRESTAPI.Core.Security;

namespace WebhookRESTAPI.Data;

public static class SeedData
{
    public static async Task InitializeAsync(IServiceProvider services, ISecretProtector protector, CancellationToken cancellationToken)
    {
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Database.MigrateAsync(cancellationToken);
        await SecretBackfill.RunAsync(context, protector, cancellationToken);
    }
}
