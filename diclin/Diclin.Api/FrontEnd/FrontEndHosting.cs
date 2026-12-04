using Microsoft.Extensions.FileProviders;

namespace Diclin.Api.FrontEnd;

/// <summary>
/// Serves the HTML/CSS/JS front end from the API itself, so the whole system runs on one address
/// (http://localhost:5009/ = the pages, http://localhost:5009/api/v1 = the API). Same origin → no CORS needed.
/// Used by: Program.cs (UseDiclinFrontEnd), before authentication: pages, scripts and fonts are public files;
/// the data they show still needs a signed-in user (the API checks the JWT on every /api call).
/// Rules:
///   - Folder: appsettings "FrontEnd:RootPath" when set; otherwise wwwroot (a published build) when it exists;
///     otherwise the repository's frontend folder (development: Diclin.Api → ../../frontend).
///   - "/" opens index.html (it sends the user to sign-in or to their home page).
///   - /design (the design gallery) is served in Development only.
///   - No folder found → a warning in the log and the API keeps working without pages.
/// </summary>
// ───── Value reference ─────
// rootPathSetting  = "FrontEnd:RootPath" from appsettings, e.g. "C:\\sites\\diclin" (empty = automatic)
// frontEndRoot     = the full path of the folder that holds index.html
// fileProvider     = reads the files from frontEndRoot for the default-file and static-file middlewares
// DesignPath       = the URL of the design gallery, hidden outside Development
public static class FrontEndHosting
{
    public const string RootPathSetting = "FrontEnd:RootPath";
    public static readonly PathString DesignPath = "/design";

    public static WebApplication UseDiclinFrontEnd(this WebApplication app)
    {
        var frontEndRoot = FindFrontEndRoot(app);
        if (frontEndRoot is null)
        {
            app.Logger.LogWarning("Front end not served: no folder with index.html found (set {Setting})", RootPathSetting);
            return app;
        }

        // The design gallery is a development tool: outside Development it does not exist (404)
        if (!app.Environment.IsDevelopment())
            app.Use((httpContext, next) =>
            {
                if (httpContext.Request.Path.StartsWithSegments(DesignPath))
                {
                    httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                }
                return next(httpContext);
            });

        var fileProvider = new PhysicalFileProvider(frontEndRoot);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = fileProvider });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = fileProvider });

        app.Logger.LogInformation("Front end served from {FrontEndRoot}", frontEndRoot);
        return app;
    }

    private static string? FindFrontEndRoot(WebApplication app)
    {
        var contentRoot = app.Environment.ContentRootPath;
        var rootPathSetting = app.Configuration[RootPathSetting];

        string[] candidates = string.IsNullOrWhiteSpace(rootPathSetting)
            ? [Path.Combine(contentRoot, "wwwroot"), Path.Combine(contentRoot, "..", "..", "frontend")]
            : [Path.Combine(contentRoot, rootPathSetting)];

        return candidates
            .Select(Path.GetFullPath)
            .FirstOrDefault(folder => File.Exists(Path.Combine(folder, "index.html")));
    }
}
