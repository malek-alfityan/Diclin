namespace Diclin.Web.Models;

/// <summary>
/// Data for the friendly error page (Views/Shared/Error.cshtml).
/// Used by: HomeController.Error, reached through UseExceptionHandler / UseStatusCodePagesWithReExecute.
/// Used for: Showing a safe message and a reference number (same as {TraceId} in the log file), never error details.
/// </summary>
public class ErrorViewModel
{
    /// <summary>Request trace id; staff give it to the developer to find the error in Logs/.</summary>
    public string? RequestId { get; set; }

    /// <summary>HTTP status shown on the page (404, 403, 500...).</summary>
    public int StatusCode { get; set; } = 500;

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);

    /// <summary>Safe message for the user, chosen from the status code only.</summary>
    public string Message => StatusCode switch
    {
        404 => "The page you are looking for was not found.",
        403 => "You do not have permission to open this page.",
        401 => "Please sign in to continue.",
        _ => "An unexpected error occurred. Please try again later."
    };
}
