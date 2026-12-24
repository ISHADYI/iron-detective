using Microsoft.AspNetCore.Mvc;
using SearchingForItems.Models;
using System.Diagnostics;
using SearchingForItems.Services;


namespace SearchingForItems.Controllers
{
    public class HomeController : Controller
    {
        private readonly ApiService api;
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger, ApiService api)
        {
            _logger = logger;
            this.api = api;
        }

        [HttpGet("/start")]
        public IActionResult Start([FromQuery] string? sessionId)
        {
            HttpContext.Session.Clear();

            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                HttpContext.Session.SetString("RudzyngSessionId", sessionId);
            }

            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Index()
        {
            var sessionId = HttpContext.Session.GetString("RudzyngSessionId");

            if (string.IsNullOrWhiteSpace(sessionId))
                return View();

            try
            {
                var player = await api.GetPlayerAsync(sessionId);
                return View(player);
            }
            catch (Exception ex) when (ex is HttpRequestException
                or TaskCanceledException or System.Text.Json.JsonException)
            {
                _logger.LogWarning("Не удалось получить данные игрока");
                ViewBag.PortalError = true;
                return View();
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
