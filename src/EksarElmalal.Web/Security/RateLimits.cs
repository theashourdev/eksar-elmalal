using System.Globalization;
using System.Threading.RateLimiting;
using EksarElmalal.Contracts.Sessions;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Models;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace EksarElmalal.Web.Security;

/// <summary>
/// Read from the <c>RateLimits</c> section of the configuration. Limits per address are generous on purpose: a whole
/// party shares one Wi-Fi address, and a mobile network can put many customers behind one.
/// </summary>
public sealed record RateLimitOptions
{
    public const string Section = "RateLimits";

    public int VisitorRequestsPerSecond { get; init; } = 10;
    public int VisitorBurst { get; init; } = 60;
    public int AddressRequestsPerSecond { get; init; } = 100;
    public int AddressBurst { get; init; } = 600;

    /// <summary>New rooms, joins, questions and imports from one address in ten minutes.</summary>
    public int AddressCreationsPerTenMinutes { get; init; } = 200;

    /// <summary>Codes of rooms that do not exist, tried from one address in ten minutes.</summary>
    public int WrongCodesPerTenMinutes { get; init; } = 60;

    /// <summary>Open live connections for one visitor, over all tabs and rooms.</summary>
    public int ConnectionsPerVisitor { get; init; } = 10;

    public bool AreValid() =>
        VisitorRequestsPerSecond >= 1 && VisitorBurst >= 1 && AddressRequestsPerSecond >= 1 && AddressBurst >= 1
        && AddressCreationsPerTenMinutes >= 1 && WrongCodesPerTenMinutes >= 1 && ConnectionsPerVisitor >= 1;
}

internal static class RateLimits
{
    /// <summary>For anything that adds rows to the database and does not need a room first.</summary>
    public const string Create = "create";

    /// <summary>A live connection is one long request, so it holds its place for as long as it is open.</summary>
    public const string Connect = "connect";

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    public static void AddRateLimits(this IServiceCollection services)
    {
        services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.Section)
            .Validate(o => o.AreValid(), $"The {RateLimitOptions.Section} configuration section has values out of range.")
            .ValidateOnStart();
        services.AddSingleton<RoomCodeGuard>();
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitOptions>>((limiter, options) =>
        {
            var limits = options.Value;
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = RejectAsync;
            limiter.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetTokenBucketLimiter(
                    ClientAddress.Of(context), _ => Bucket(limits.AddressBurst, limits.AddressRequestsPerSecond))),
                PartitionedRateLimiter.Create<HttpContext, string>(context => VisitorOf(context) is { } visitor
                    ? RateLimitPartition.GetTokenBucketLimiter(visitor, _ => Bucket(limits.VisitorBurst, limits.VisitorRequestsPerSecond))
                    : RateLimitPartition.GetNoLimiter("")));

            limiter.AddPolicy(Create, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress.Of(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.AddressCreationsPerTenMinutes, Window = Window }));
            limiter.AddPolicy(Connect, context => RateLimitPartition.GetConcurrencyLimiter(
                VisitorOf(context) ?? ClientAddress.Of(context),
                _ => new ConcurrencyLimiterOptions { PermitLimit = limits.ConnectionsPerVisitor }));
        });
    }

    private static string? VisitorOf(HttpContext context) => context.User.GetVisitorId()?.Value;

    private static TokenBucketRateLimiterOptions Bucket(int burst, int perSecond) => new()
    {
        TokenLimit = burst,
        TokensPerPeriod = perSecond,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1),
    };

    private static async ValueTask RejectAsync(OnRejectedContext rejected, CancellationToken ct)
    {
        var response = rejected.HttpContext.Response;
        if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
            response.Headers.RetryAfter = Math.Max(1, (int)wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);

        // Pages get the usual error page instead.
        if (rejected.HttpContext.Request.Path.StartsWithSegments("/api"))
            await response.WriteAsJsonAsync(new ApiError("tooManyRequests", GameMessages.SlowDown), ct);
    }
}

/// <summary>
/// Limits guessing of room codes. Only wrong codes count, so a party that joins from one Wi-Fi is never held back,
/// and people already in a room are not checked at all.
/// </summary>
public sealed class RoomCodeGuard(IOptions<RateLimitOptions> options) : IDisposable
{
    private readonly PartitionedRateLimiter<HttpContext> _wrongCodes = PartitionedRateLimiter.Create<HttpContext, string>(
        context => RateLimitPartition.GetFixedWindowLimiter(ClientAddress.Of(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = options.Value.WrongCodesPerTenMinutes,
            Window = RateLimits.Window,
        }));

    // Asking for nothing only reports whether anything is left.
    public bool CanTry(HttpContext context) => _wrongCodes.AttemptAcquire(context, 0).IsAcquired;

    public void CountWrongCode(HttpContext context) => _wrongCodes.AttemptAcquire(context);

    public void Dispose() => _wrongCodes.Dispose();
}
