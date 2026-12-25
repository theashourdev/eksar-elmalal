using System.Security.Claims;
using EksarElmalal.Application.Sessions;
using EksarElmalal.Domain.Common;
using EksarElmalal.Domain.Visitors;
using EksarElmalal.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

namespace EksarElmalal.Web.Identity;

/// <summary>
/// Players never sign up. An encrypted, signed cookie holds a random visitor id and nothing else.
/// The keys live in the database, so a restart or a new deployment does not throw people out of their game.
/// </summary>
public static class VisitorIdentity
{
    private const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;

    public static IServiceCollection AddVisitorIdentity(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName("EksarElmalal").PersistKeysToDbContext<GameDbContext>();
        services.AddAuthentication(Scheme).AddCookie(options =>
        {
            options.Cookie.Name = "eksar_visitor";
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = Visitor.RememberedFor;
            options.SlidingExpiration = true;

            // Issuing a cookie records the visit elsewhere, so only a renewal has to do it here.
            options.Events.OnCheckSlidingExpiration = context =>
                context.ShouldRenew && context.Principal?.GetVisitorId() is { } visitor
                    ? context.HttpContext.RequestServices.GetRequiredService<GameService>()
                        .MarkVisitorSeenAsync(visitor, context.HttpContext.RequestAborted)
                    : Task.CompletedTask;

            // There is no login page to send anyone to.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
        });
        services.AddAuthorization();
        return services;
    }

    public static PublicId? GetVisitorId(this ClaimsPrincipal user) =>
        PublicId.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), null, out var id) ? id : null;

    public static Task SignInVisitorAsync(this HttpContext context, Visitor visitor)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, visitor.PublicId.Value)], Scheme);
        return context.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
    }
}
