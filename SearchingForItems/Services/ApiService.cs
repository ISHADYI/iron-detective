using System.Text;
using System.Text.Json;

namespace SearchingForItems.Services
{
    public class ApiService
    {
        private readonly HttpClient _httpClient;

        public ApiService()
        {
            _httpClient = new HttpClient();
            _httpClient.BaseAddress = new Uri("http://127.0.0.1:9001/api/");
            _httpClient.Timeout = TimeSpan.FromSeconds(10);
        }

        // метод отправляет запрос на сервер и получает инфу об игроке
        public async Task<PlayerResponse?> GetPlayerAsync(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
                return null;

            var response = await _httpClient.GetAsync(
                $"sessions/{Uri.EscapeDataString(sessionId)}");

            response.EnsureSuccessStatusCode();

            var player = await response.Content
                .ReadFromJsonAsync<PlayerResponse>();

            if (player?.UserId == null)
                return null;

            return player;
        }

        /// <summary>
        /// Проверка доступности API
        /// </summary>
        /// <returns>true - если доступен, false - если недоступен</returns>
        public async Task<bool> Ping()
        {
            try
            {
                var response = await _httpClient.GetAsync("/api/ping");
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        public async Task<LoginResponse?> Login(string email, string password)
        {
            var loginData = new { email = email, password = password };
            var json = JsonSerializer.Serialize(loginData);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync("/api/account/login", content);
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Ошибка входа: {responseContent}");

            return JsonSerializer.Deserialize<LoginResponse>(responseContent);
        }

        public async Task<Game[]?> GetMyGames()
        {
            var response = await _httpClient.GetAsync("/api/games/my");
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Ошибка получения игр: {responseContent}");

            return JsonSerializer.Deserialize<Game[]>(responseContent);
        }

        public async Task<PointsResponse?> GetPlayerPoints(string playerId)
        {
            var response = await _httpClient.GetAsync($"/api/users/{playerId}/points");
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Ошибка получения баллов: {responseContent}");

            return JsonSerializer.Deserialize<PointsResponse>(responseContent);
        }

        public async Task<bool> AddPointsAsync(string sessionId, int missionId, int points, int seconds)
        {
            if (string.IsNullOrWhiteSpace(sessionId) || missionId <= 0 ||
                points < 1 || points > 3 || seconds < 0 || seconds > 60)
                return false;

            var data = new
            {
                missionId,
                points,
                deltaTime = TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss")
            };

            string id = Uri.EscapeDataString(sessionId);

            using var response = await _httpClient.PostAsJsonAsync(
                $"sessions/{id}/points", data);

            return response.IsSuccessStatusCode;
        }
    }

    public class PointsResponse
    {
        public int points { get; set; }
    }

    public class Game
    {
        public int gameId { get; set; }
        public string gameTitle { get; set; }
        public string gamePublicationDate { get; set; }
    }

    public class LoginResponse
    {
        public string userId { get; set; }
    }

    public class PlayerResponse
    {
        public int? UserId { get; set; }
        public string? Name { get; set; }
        public int Points { get; set; }
        public string? SessionId { get; set; }
    }
}
