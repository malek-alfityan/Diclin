using System.Diagnostics;
using Diclin.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Web.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        /// <summary>
        /// Friendly error page for unexpected errors and empty error statuses (404, 403...).
        /// Shows a reference number that matches {TraceId} in the log file; never shows error details.
        /// </summary>
        // ───── Value reference ─────
        // statusCode = HTTP status passed by UseStatusCodePagesWithReExecute (null → unexpected error = 500)
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error(int? statusCode)
        {
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier,
                StatusCode = statusCode ?? StatusCodes.Status500InternalServerError
            });
        }
    }
}
