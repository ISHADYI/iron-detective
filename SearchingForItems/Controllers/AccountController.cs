using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using SearchingForItems.Services;
using System.Text.Json;

namespace SearchingForItems.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class AccountController(ApiService api, IMemoryCache cache) : Controller
{
    // В браузер передаём только номер попытки. Баллы остаются на сервере
    public sealed record Reward(string SessionId, int MissionId, int Points, int Seconds)
    {
        public bool Claimed { get; set; }
    }

    private Reward? FindReward(Guid id)
    {
        var owner = HttpContext.Session.GetString("GameOwner");
        var sessionId = HttpContext.Session.GetString("RudzyngSessionId");
        var reward = cache.Get<Reward>($"reward:{owner}:{id}");
        return reward?.SessionId == sessionId ? reward : null;
    }

    private IActionResult Form(Guid? roundId, string? error = null)
    {
        ViewBag.RoundId = roundId;
        ViewBag.Error = error;
        ViewBag.CanLogin = true;
        if (string.IsNullOrWhiteSpace(HttpContext.Session.GetString("RudzyngSessionId")))
        {
            ViewBag.Error = "Для входа запусти игру через портал Рудзынг.";
            ViewBag.CanLogin = false;
        }
        else if (roundId.HasValue)
        {
            var reward = FindReward(roundId.Value);
            if (reward == null || reward.Claimed)
            {
                ViewBag.CanLogin = false;
                ViewBag.Error = "Эта попытка уже обработана или срок её хранения истёк.";
            }
            else ViewBag.Points = reward.Points;
        }
        return View("Login");
    }

    [HttpGet]
    public IActionResult Login(Guid? roundId) => Form(roundId);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(Guid? roundId, string? login, string? password)
    {
        var session = HttpContext.Session;
        var sid = session.GetString("RudzyngSessionId");
        if (string.IsNullOrWhiteSpace(sid)) return Form(roundId);
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
            return Form(roundId, "Введи логин и пароль.");

        var reward = roundId.HasValue ? FindReward(roundId.Value) : null;
        if (roundId.HasValue && (reward == null || reward.Claimed)) return Form(roundId);

        PlayerResponse? player;
        try
        {
            player = await api.LoginAsync(sid, login.Trim(), password);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return Form(roundId, "Не удалось связаться с порталом. Попробуй ещё раз.");
        }
        if (player == null) return Form(roundId, "Неверный логин или пароль.");

        if (!string.IsNullOrWhiteSpace(player.SessionId))
        {
            sid = player.SessionId;
            session.SetString("RudzyngSessionId", sid);
        }

        if (reward != null)
        {
            lock (reward)
            {
                if (reward.Claimed) return RedirectToAction("Index", "Home");
                reward.Claimed = true;
            }

            try
            {
                bool saved = await api.AddPointsAsync(sid, reward.MissionId, reward.Points, reward.Seconds);
                if (!saved) return ResultMessage("Вход выполнен. Портал отклонил результат.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                return ResultMessage("Вход выполнен. Подтвердить начисление не удалось. Проверь баланс.");
            }
        }
        return RedirectToAction("Index", "Home");
    }

    private IActionResult ResultMessage(string message)
    {
        ViewBag.CanLogin = false;
        ViewBag.Error = message;
        return View("Login");
    }
}