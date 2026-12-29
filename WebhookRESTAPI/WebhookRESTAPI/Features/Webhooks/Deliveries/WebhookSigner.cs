using System.Security.Cryptography;
using System.Text;

namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

public static class WebhookSigner
{
    public static string Sign(string secret, long timestamp, string payload)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));
        return $"sha256={Convert.ToHexStringLower(hash)}";
    }
}
