using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace WebhookRESTAPI.Core;

public static class TrustedProxies
{
    /// <summary>
    /// Reads the real client IP from proxies listed in ForwardedHeaders:KnownProxies. None are trusted by default.
    /// </summary>
    public static void UseTrustedProxies(this WebApplication app)
    {
        var proxies = app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        if (proxies.Length == 0)
        {
            return;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        };
        foreach (var proxy in proxies)
        {
            options.KnownProxies.Add(IPAddress.Parse(proxy));
        }

        app.UseForwardedHeaders(options);
    }
}
