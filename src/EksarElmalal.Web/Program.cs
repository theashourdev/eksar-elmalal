using System.Text.Encodings.Web;
using System.Text.Unicode;
using EksarElmalal.Domain.Sessions;
using EksarElmalal.Infrastructure;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOptions<GameLimits>().BindConfiguration(GameLimits.Section)
    .Validate(limits => limits.AreValid(), $"The {GameLimits.Section} configuration section has values out of range.")
    .ValidateOnStart();
builder.Services.AddRouting(o => o.LowercaseUrls = true);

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
app.MapStaticAssets();

// Attribute routes only: a catch-all {id} route would invite database keys into URLs.
app.MapControllers().WithStaticAssets();
app.MapHealthChecks("/health");

await app.Services.InitializeDatabaseAsync();
await app.RunAsync();
