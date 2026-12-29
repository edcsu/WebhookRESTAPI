using System.Net;
using System.Security.Cryptography;
using Shouldly;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;
using Testcontainers.PostgreSql;
using WebhookRESTAPI.Core.Security;
using WebhookRESTAPI.Data;
using WebhookRESTAPI.Features.Webhooks.Deliveries;
using WebhookRESTAPI.Features.Webhooks.Models;

namespace WebhookRESTAPI.Tests;

public class DeliveryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private readonly AesSecretProtector _protector = new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
    private readonly List<(string Signature, string Timestamp, string Body)> _sent = [];
    private ApplicationDbContext _db = default!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);
        await _db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task SaveEventAsync_MixedSubscriptions_CreatesDeliveryOnlyForActiveMatch()
    {
        var match = await AddSubscriptionAsync();
        await AddSubscriptionAsync(isActive: false);
        await AddSubscriptionAsync(eventType: EventType.Note);

        await SaveEventAsync();

        var deliveries = await _db.Deliveries.ToListAsync();
        deliveries.ShouldHaveSingleItem().SubscriptionId.ShouldBe(match.Id);
    }

    [Fact]
    public async Task ProcessDueAsync_ReceiverAccepts_SendsSignedPayload()
    {
        await AddSubscriptionAsync();
        await SaveEventAsync();

        await ProcessAsync(HttpStatusCode.OK);

        var sent = _sent.ShouldHaveSingleItem();
        sent.Signature.ShouldBe(WebhookSigner.Sign("my-secret", long.Parse(sent.Timestamp), sent.Body));
        (await _db.Deliveries.SingleAsync()).Status.ShouldBe(DeliveryStatus.Succeeded);
    }

    [Fact]
    public async Task ProcessDueAsync_ReceiverFails_SchedulesRetry()
    {
        await AddSubscriptionAsync();
        await SaveEventAsync();

        await ProcessAsync(HttpStatusCode.InternalServerError);

        var delivery = await _db.Deliveries.SingleAsync();
        delivery.Status.ShouldBe(DeliveryStatus.Pending);
        delivery.AttemptCount.ShouldBe(1);
        delivery.NextAttemptAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddSeconds(30));
    }

    [Fact]
    public async Task ProcessDueAsync_LastAttemptFails_MarksFailed()
    {
        await AddSubscriptionAsync();
        await SaveEventAsync();
        (await _db.Deliveries.SingleAsync()).AttemptCount = 4;
        await _db.SaveChangesAsync();

        await ProcessAsync(HttpStatusCode.InternalServerError);

        (await _db.Deliveries.SingleAsync()).Status.ShouldBe(DeliveryStatus.Failed);
    }

    [Fact]
    public async Task ProcessDueAsync_SubscriptionDeleted_DoesNotSend()
    {
        var subscription = await AddSubscriptionAsync();
        await SaveEventAsync();
        subscription.IsActive = false;
        await _db.SaveChangesAsync();

        await ProcessAsync(HttpStatusCode.OK);

        _sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_RunTwice_EncryptsSecretOnce()
    {
        var subscription = await AddSubscriptionAsync(plainText: true);

        await SecretBackfill.RunAsync(_db, _protector, CancellationToken.None);
        await SecretBackfill.RunAsync(_db, _protector, CancellationToken.None);

        _protector.Unprotect(subscription.Secret!).ShouldBe("my-secret");
    }

    private async Task<Subscription> AddSubscriptionAsync(
        bool isActive = true, EventType eventType = EventType.File, bool plainText = false)
    {
        var subscription = new Subscription
        {
            SubscriberId = Guid.NewGuid(),
            EventType = eventType,
            CallbackUrl = "https://example.com/hook",
            Secret = plainText ? "my-secret" : _protector.Protect("my-secret"),
            SecretIsProtected = !plainText,
            IsActive = isActive
        };
        _db.Subscriptions.Add(subscription);
        await _db.SaveChangesAsync();
        return subscription;
    }

    private Task SaveEventAsync() =>
        new DeliveryScheduler(_db, TimeProvider.System).SaveEventAsync(EventType.File, "{\"a\":1}", CancellationToken.None);

    private async Task ProcessAsync(HttpStatusCode receiverStatus)
    {
        var handler = new Mock<HttpMessageHandler>();
        handler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken cancellationToken) =>
            {
                _sent.Add((
                    request.Headers.GetValues("X-Webhook-Signature").Single(),
                    request.Headers.GetValues("X-Webhook-Timestamp").Single(),
                    await request.Content!.ReadAsStringAsync(cancellationToken)));
                return new HttpResponseMessage(receiverStatus);
            });
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(DeliveryProcessor.HttpClientName)).Returns(new HttpClient(handler.Object));

        var processor = new DeliveryProcessor(
            _db, factory.Object, _protector, new DeliveryOptions(AllowLocalCallbacks: false),
            TimeProvider.System, NullLogger<DeliveryProcessor>.Instance);

        await processor.ProcessDueAsync(CancellationToken.None);
    }
}
