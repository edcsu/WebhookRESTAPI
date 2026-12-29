namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

public record DeliveryOptions(bool AllowLocalCallbacks)
{
    // The local setting only works in Development, so it can't be switched on in prod by mistake.
    public static DeliveryOptions From(IConfiguration configuration, IHostEnvironment environment) =>
        new(environment.IsDevelopment() && configuration.GetValue<bool>("Webhooks:AllowLocalCallbacks"));

    public bool IsAllowedCallbackUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps
            || (AllowLocalCallbacks && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));
}
