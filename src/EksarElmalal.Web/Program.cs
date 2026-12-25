using System.Text.Encodings.Web;
using System.Text.Unicode;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Infrastructure;
using EksarElmalal.Web.Identity;
using EksarElmalal.Web.Realtime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(o => o.Filters.Add<AutoValidateAntiforgeryTokenAttribute>())
    // Readable Arabic in JSON. This encoder still escapes <, > and &, so JSON is safe inside a page.
    .AddJsonOptions(o => o.JsonSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All));
builder.Services.AddAntiforgery(o => o.HeaderName = "X-CSRF-Token");
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddVisitorIdentity(builder.Environment);
builder.Services.AddRealtime();
builder.Services.AddOptions<GameLimits>().BindConfiguration(GameLimits.Section)
    .Validate(limits => limits.AreValid(), $"The {GameLimits.Section} configuration section has values out of range.")
    .ValidateOnStart();

// Send Arabic as readable UTF-8 instead of &#x...; entities. HTML-significant characters are still encoded.
builder.Services.Configure<WebEncoderOptions>(o =>
    o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();

// Attribute routes only: a catch-all {id} route would invite database keys into URLs.
app.MapControllers().WithStaticAssets();
app.MapHub<GameHub>(GameHub.Path);
app.MapHealthChecks("/health");

await app.Services.InitializeDatabaseAsync();
await app.RunAsync();
