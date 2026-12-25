namespace EksarElmalal.Web.Security;

internal static class SecurityHeaders
{
    // Everything is self-hosted and there is no inline script or style, so nothing needs an exception.
    // If a page needs a script or a style, put it in a file instead of loosening this.
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self'; connect-src 'self'; "
        + "form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

    public static void UseSecurityHeaders(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        // Added at the last moment, because the error page starts by clearing the headers.
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "same-origin"; // Room codes are in the address.
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";

            // Rooms and results hold people's names, so only the home page belongs in search engines.
            if (context.Request.Path != "/") headers["X-Robots-Tag"] = "noindex";
            return Task.CompletedTask;
        });
        return next();
    });
}
