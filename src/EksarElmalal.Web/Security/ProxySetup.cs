using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace EksarElmalal.Web.Security;

/// <summary>
/// Behind a reverse proxy, every request seems to come from the proxy and over plain HTTP. List the proxy in
/// <c>Proxy:Trusted</c>, as addresses or ranges such as 10.0.0.0/8, to read the real values from its headers.
/// Nobody else is believed, because anyone can send those headers.
/// </summary>
internal static class ProxySetup
{
    private const string Setting = "Proxy:Trusted";

    public static void AddTrustedProxies(this IServiceCollection services, IConfiguration configuration)
    {
        var trusted = configuration.GetSection(Setting).Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            if (trusted.Length == 0) return;
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var entry in trusted)
            {
                if (IPAddress.TryParse(entry, out var address)) options.KnownProxies.Add(address);
                else if (System.Net.IPNetwork.TryParse(entry, out var network)) options.KnownIPNetworks.Add(network);
                else throw new InvalidOperationException($"{Setting} has '{entry}', which is not an address or a range.");
            }
        });
    }

    public static void UseTrustedProxies(this WebApplication app)
    {
        // Only when configured here. ASPNETCORE_FORWARDEDHEADERS_ENABLED adds this step by itself, and taking it twice would
        // read one address too many: the one the client made up.
        if (app.Configuration.GetSection(Setting).Get<string[]>() is { Length: > 0 }) app.UseForwardedHeaders();

        // Without this setting every player shares the proxy's address, and so its rate limits.
        var warned = 0;
        app.Use((context, next) =>
        {
            if (context.Request.Headers.ContainsKey("X-Forwarded-For") && Interlocked.Exchange(ref warned, 1) == 0)
                app.Logger.LogWarning(
                    "A request from {Address} has an X-Forwarded-For header that was not trusted. If that is your proxy, add it to {Setting}.",
                    context.Connection.RemoteIpAddress, Setting);
            return next();
        });
    }
}
