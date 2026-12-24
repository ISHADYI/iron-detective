using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Hosting;
using SearchingForItems.Models;
using System.Text.Json;

namespace SearchingForItems.Data
{
    public class MissionRepository
    {
        private List<Mission> missions;
        public MissionRepository()
        {
            string jsonString = File.ReadAllText("Data/missions.json");
            missions = JsonSerializer.Deserialize<List<Mission>>(jsonString);
        }

        public List<Mission> GetAll()
        {
            return missions;
        }

        public Mission TryGetById(int id)
        {
            return missions.FirstOrDefault(x => x.MissionId == id);
        }

        public int NextId()
        {
            return missions.Count == 0 ? 1 : missions.Max(x => x.MissionId) + 1;
        }

        public void Save(List<Mission> updatedMissions)
        {
            missions = updatedMissions;

            string json = JsonSerializer.Serialize(missions, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText("Data/missions.json", json);
        }
    }
}
