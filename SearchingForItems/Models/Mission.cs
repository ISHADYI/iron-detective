using System.Text.Json.Serialization;

namespace SearchingForItems.Models
{
    public class Mission
    {
        public int MissionId { get; set; }
        public string NameMission { get; set; }
        public string DescriptionMission { get; set; }
    }
}
