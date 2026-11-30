namespace Diclin.Api.Security;

/// <summary>
/// Adds standard security headers to every response (including error responses).
/// Used by: Program.cs (UseDiclinSecurityHeaders), right after the error handler.
///   X-Content-Type-Options: nosniff        the browser never guesses another content type
///   X-Frame-Options: DENY                  the API cannot be shown inside a frame (clickjacking)
///   Referrer-Policy: no-referrer           no URLs (with ids) leak to other sites
///   Content-Security-Policy                JSON responses may load nothing; the Swagger page (development) is skipped
///   Cache-Control: no-store                on /api responses: patient data is never kept in shared caches
/// HSTS (HTTPS only, production) is added separately with UseHsts in Program.cs.
/// </summary>
public static class SecurityHeadersMiddleware
{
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
                if (!path.StartsWithSegments("/swagger"))
                    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
                if (path.StartsWithSegments("/api"))
                    headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            await next(httpContext);
        });
}
