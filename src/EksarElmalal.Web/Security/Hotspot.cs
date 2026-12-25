using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace EksarElmalal.Web.Security;

/// <summary>
/// An advanced option for playing without internet: the game runs on a laptop and phones reach it over its hotspot
/// or the home Wi-Fi. There is no certificate for such an address, so this allows plain HTTP and the cookies that go
/// with it, and in return refuses anyone who is not on the local network.
/// </summary>
public sealed record HotspotOptions
{
    public const string Section = "Hotspot";

    public bool Enabled { get; init; }

    /// <summary>The address phones should use, if the detected one is wrong.</summary>
    public string? Address { get; init; }
}

internal static class Hotspot
{
    // What Windows always gives the laptop on its own hotspot.
    private static readonly IPAddress WindowsHotspot = IPAddress.Parse("192.168.137.1");

    public static void UseHotspot(this WebApplication app, HotspotOptions options)
    {
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            var port = app.Urls.Select(url => new UriBuilder(url.Replace("//*", "//0.0.0.0").Replace("//+", "//0.0.0.0")).Port).FirstOrDefault(80);
            if (FindAddress(options) is { } address)
                app.Logger.LogWarning("Hotspot mode, for a local network only. Open http://{Address}:{Port} on the phones.", address, port);
            else
                app.Logger.LogError("Hotspot mode found no local network. Turn the hotspot on, or set {Setting}.", "Hotspot:Address");
        });

        app.Use((context, next) =>
        {
            if (!ClientAddress.IsLocal(context.Connection.RemoteIpAddress))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }

            // The invitation shows the address in use, and "localhost" would be useless on another phone.
            if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/"
                && context.Request.Host.Host is "localhost" or "127.0.0.1" && FindAddress(options) is { } address
                && address != context.Request.Host.Host)
            {
                context.Response.Redirect($"http://{address}:{context.Connection.LocalPort}/");
                return Task.CompletedTask;
            }

            return next();
        });
    }

    /// <summary>Looked up each time, because a hotspot is often turned on after the game has started.</summary>
    private static string? FindAddress(HotspotOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Address)) return options.Address;

        var candidates = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n => n.GetIPProperties())
            .SelectMany(n => n.UnicastAddresses.Select(a => (a.Address, HasGateway: n.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))))
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && ClientAddress.IsLocal(a.Address))
            .ToList();

        // Virtual adapters have no gateway, but neither does a hotspot, so look for that one by its address first.
        return candidates.OrderByDescending(a => a.Address.Equals(WindowsHotspot)).ThenByDescending(a => a.HasGateway)
            .Select(a => a.Address.ToString()).FirstOrDefault();
    }
}
