using System.Text.Encodings.Web;
using System.Text.Unicode;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Infrastructure;
using EksarElmalal.Web;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Realtime;
using EksarElmalal.Web.Security;
using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.WebEncoders;

// Only the question import needs more, and it says so itself.
const int MaxRequestBytes = 64 * 1024;

var builder = WebApplication.CreateBuilder(args);
var hotspot = builder.Configuration.GetSection(HotspotOptions.Section).Get<HotspotOptions>() ?? new HotspotOptions();
var allowsPlainHttp = hotspot.Enabled || builder.Environment.IsDevelopment();

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = MaxRequestBytes;
});
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = MaxRequestBytes);

builder.Services.AddControllersWithViews(o => o.Filters.Add<AutoValidateAntiforgeryTokenAttribute>())
    // Readable Arabic in JSON. This encoder still escapes <, > and &, so JSON is safe inside a page.
    .AddJsonOptions(o => o.JsonSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All));
builder.Services.AddAntiforgery(o => o.HeaderName = "X-CSRF-Token");
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddVisitorIdentity();
builder.Services.AddRealtime();
builder.Services.AddRateLimits();
builder.Services.AddTrustedProxies(builder.Configuration);
builder.Services.AddHostedService<CleanupWorker>();
builder.Services.AddOptions<GameLimits>().BindConfiguration(GameLimits.Section)
    .Validate(limits => limits.AreValid(), $"The {GameLimits.Section} configuration section has values out of range.")
    .ValidateOnStart();

// Send Arabic as readable UTF-8 instead of &#x...; entities. HTML-significant characters are still encoded.
builder.Services.Configure<WebEncoderOptions>(o =>
    o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

var app = builder.Build();

app.UseTrustedProxies();
app.UseSecurityHeaders();
if (hotspot.Enabled) app.UseHotspot(hotspot);
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/error/500");
if (!allowsPlainHttp) app.UseHsts();

// Pages that fail without saying anything get a proper error page. The API and the hub answer programs, not people.
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/hubs"),
    pages => pages.UseStatusCodePagesWithReExecute("/error/{0}"));

if (!hotspot.Enabled) app.UseHttpsRedirection();

// One place for every cookie, including the ones the framework sets.
app.UseCookiePolicy(new CookiePolicyOptions
{
    HttpOnly = HttpOnlyPolicy.Always,
    MinimumSameSitePolicy = SameSiteMode.Lax,
    Secure = allowsPlainHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always,
});
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapStaticAssets().DisableRateLimiting();

// Attribute routes only: a catch-all {id} route would invite database keys into URLs.
app.MapControllers().WithStaticAssets();
app.MapHub<GameHub>(GameHub.Path).RequireRateLimiting(RateLimits.Connect);
app.MapHealthChecks("/health");

await app.Services.InitializeDatabaseAsync();
await app.RunAsync();
