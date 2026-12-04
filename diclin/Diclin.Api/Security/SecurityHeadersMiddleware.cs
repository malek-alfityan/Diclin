namespace Diclin.Api.Security;

/// <summary>
/// Adds standard security headers to every response (including error responses).
/// Used by: Program.cs (UseDiclinSecurityHeaders), right after the error handler.
///   X-Content-Type-Options: nosniff        the browser never guesses another content type
///   X-Frame-Options: DENY                  the API cannot be shown inside a frame (clickjacking)
///   Referrer-Policy: no-referrer           no URLs (with ids) leak to other sites
///   Content-Security-Policy                HTML pages of the front end may load only this site's own files; every other
///                                          response (JSON, scripts, fonts) may load nothing; the Swagger page and the
///                                          design gallery (development) are skipped
///   Cache-Control: no-store                on /api responses: patient data is never kept in shared caches
/// HSTS (HTTPS only, production) is added separately with UseHsts in Program.cs.
/// </summary>
// ───── Value reference ─────
// ApiPolicy   = CSP of API responses: nothing may be loaded or framed
// PagePolicy  = CSP of the front-end pages: scripts, fonts, images and API calls from this site only;
//               'unsafe-inline' for styles only (the pages use style="" attributes), never for scripts
public static class SecurityHeadersMiddleware
{
    public const string ApiPolicy = "default-src 'none'; frame-ancestors 'none'";

    public const string PagePolicy =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "font-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public static IApplicationBuilder UseDiclinSecurityHeaders(this IApplicationBuilder app)
        => app.Use(async (httpContext, next) =>
        {
            httpContext.Response.OnStarting(() =>
            {
                var headers = httpContext.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "no-referrer";

                var path = httpContext.Request.Path;
                var isHtmlPage = httpContext.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;
                if (!path.StartsWithSegments("/swagger") && !path.StartsWithSegments(FrontEnd.FrontEndHosting.DesignPath))
                    headers["Content-Security-Policy"] = isHtmlPage && !path.StartsWithSegments("/api") ? PagePolicy : ApiPolicy;
                if (path.StartsWithSegments("/api"))
                    headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            await next(httpContext);
        });
}
