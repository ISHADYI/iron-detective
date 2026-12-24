using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using SearchingForItems.Data;
using SearchingForItems.Services;
using System.Diagnostics;
using System.Text.Json;

namespace SearchingForItems.Controllers;

public class GameController : Controller
{
    private readonly LocationRepository locations;
    private readonly IMemoryCache cache;
    private readonly ApiService api;

    public GameController(LocationRepository locations, IMemoryCache cache, ApiService api)
    {
        this.locations = locations;
        this.cache = cache;
        this.api = api;
    }

    // Для каждой попытки создаём отдельный объект на сервере
    private sealed class Round
    {
        public int MissionId { get; init; }
        public string? SessionId { get; init; }
        public HashSet<int> Found { get; } = new();
        public Stopwatch Clock { get; } = new();
        public int Score { get; set; }
        public HashSet<int> Shown { get; } = new();
        public int Hints { get; set; }
        public bool Started { get; set; }
        public bool Finished { get; set; }
        public string Message { get; set; } = "";
    }

    public IActionResult Levels() => View(locations.GetAll());

    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Index(int id)
    {
        var level = locations.TryGetById(id);
        if (level == null || level.Words.Count == 0) return NotFound();

        var session = HttpContext.Session;
        var owner = session.GetString("GameOwner") ?? Guid.NewGuid().ToString("N");
        session.SetString("GameOwner", owner);

        var roundId = Guid.NewGuid();
        var round = new Round
        {
            MissionId = level.Id,
            SessionId = session.GetString("RudzyngSessionId")
        };

        cache.Set($"game:{owner}:{roundId}", round, TimeSpan.FromMinutes(30));
        ViewBag.RoundId = roundId;
        return View("Game", level);
    }

    public record Move(Guid RoundId, string Kind, int? ItemId);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessClick([FromBody] Move move)
    {
        if (!ModelState.IsValid || move == null) return BadRequest();

        var owner = HttpContext.Session.GetString("GameOwner");
        if (owner == null ||
            !cache.TryGetValue<Round>($"game:{owner}:{move.RoundId}", out var round) ||
            round == null) return Conflict();

        var level = locations.TryGetById(round.MissionId);
        if (level == null) return NotFound();

        var rewardKey = $"reward:{owner}:{move.RoundId}";
        IActionResult State(int? hint = null) => Ok(new
        {
            score = round.Score,
            found = round.Found.ToArray(),
            hints = round.Hints,
            hint,
            left = Math.Max(0, 60000 - (int)round.Clock.ElapsedMilliseconds),
            paused = round.Started && !round.Clock.IsRunning && !round.Finished,
            finished = round.Finished,
            won = round.Found.Count == level.Words.Count,
            canLogin = cache.TryGetValue(rewardKey, out _),
            message = round.Message
        });

        int points;
        int seconds;

        // Два одновременных клика не должны дважды завершить одну попытку
        lock (round)
        {
            if (round.Finished) return State();
            if (move.Kind == "start" && !round.Started)
            {
                round.Started = true;
                round.Clock.Start();
            }

            if (!round.Started) return BadRequest();
            if (round.Clock.ElapsedMilliseconds >= 60000)
            {
                round.Clock.Stop();
                round.Finished = true;
                round.Message = "Время вышло. Попробуй ещё раз.";
                return State();
            }

            switch (move.Kind)
            {
                case "start":
                case "status":
                    return State();
                case "pause":
                    round.Clock.Stop();
                    return State();
                case "resume":
                    round.Clock.Start();
                    return State();
            }

            if (!round.Clock.IsRunning) return State();

            if (move.Kind == "hint")
            {
                if (round.Hints >= 3) return State();
                var left = level.Words.Where(w => !round.Found.Contains(w.Id));
                var word = left.FirstOrDefault(w => !round.Shown.Contains(w.Id)) ?? left.First();
                round.Shown.Add(word.Id);
                round.Hints++;
                return State(word.Id);
            }

            if (move.Kind == "miss")
            {
                round.Score -= 5;
                return State();
            }

            if (move.Kind != "item" || move.ItemId is not int id ||
                !level.Words.Any(w => w.Id == id)) return BadRequest();

            if (!round.Found.Add(id)) return State();
            round.Score += 10;
            if (round.Found.Count < level.Words.Count) return State();

            round.Clock.Stop();
            round.Finished = true;
            seconds = Math.Min(60, (int)round.Clock.Elapsed.TotalSeconds);
            points = round.Hints == 0 ? 3 : round.Hints < 3 ? 2 : 1;
            round.Message = "Проверяем начисление…";
        }

        // Сетевой запрос выполняется один раз, уже после остановки таймера
        var message = await SaveResult(rewardKey, round.SessionId, round.MissionId, points, seconds);
        lock (round)
        {
            round.Message = message;
            return State();
        }
    }

    private async Task<string> SaveResult(string rewardKey, string? sessionId, int missionId, int points, int seconds)
    {
        const string guest = "Гостевой режим. Баллы на портал не отправлены.";
        if (string.IsNullOrWhiteSpace(sessionId)) return guest;

        try
        {
            var player = await api.GetPlayerAsync(sessionId);
            if (player == null)
            {
                var reward = new AccountController.Reward(sessionId, missionId, points, seconds);
                cache.Set(rewardKey, reward, TimeSpan.FromMinutes(30));
                return $"За миссию +{points}. Войди в течение 30 минут, чтобы сохранить баллы.";
            }

            bool saved = await api.AddPointsAsync(sessionId, missionId, points, seconds);
            return saved
                ? $"Рудзынг +{points} • Время {seconds} с"
                : "Портал отклонил результат.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return "Не удалось подтвердить начисление. Проверь историю результатов.";
        }
    }
}