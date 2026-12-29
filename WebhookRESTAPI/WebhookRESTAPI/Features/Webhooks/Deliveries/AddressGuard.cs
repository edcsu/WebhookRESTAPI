using System.Net;
using System.Net.Sockets;

namespace WebhookRESTAPI.Features.Webhooks.Deliveries;

/// <summary>
/// Stops webhooks from reaching internal addresses.
/// </summary>
public static class AddressGuard
{
    private static readonly IPNetwork[] BlockedIPv4 = Parse(
        "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12",
        "192.0.0.0/24", "192.168.0.0/16", "198.18.0.0/15", "224.0.0.0/4", "240.0.0.0/4");

    // Only public IPv6 is allowed, minus the ranges that can wrap an IPv4 address or are for docs.
    private static readonly IPNetwork PublicIPv6 = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] BlockedIPv6 = Parse("2001::/32", "2001:db8::/32", "2002::/16");

    public static bool IsAllowed(IPAddress address, bool allowLoopback)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return allowLoopback;
        }

        return address.AddressFamily == AddressFamily.InterNetwork
            ? !BlockedIPv4.Any(network => network.Contains(address))
            : PublicIPv6.Contains(address) && !BlockedIPv6.Any(network => network.Contains(address));
    }

    // Checks the address we actually connect to, so DNS tricks can't get around it.
    public static async ValueTask<Stream> ConnectAsync(
        SocketsHttpConnectionContext context, bool allowLoopback, CancellationToken cancellationToken)
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        var allowed = addresses.Where(address => IsAllowed(address, allowLoopback)).ToArray();
        if (allowed.Length == 0)
        {
            throw new HttpRequestException("Callback address is not allowed.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static IPNetwork[] Parse(params string[] networks) => networks.Select(IPNetwork.Parse).ToArray();
}
