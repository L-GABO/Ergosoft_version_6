using Microsoft.Maui.Graphics;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace App_pose_4.Models
{
    public class FrameData
    {
        public int FrameNumber { get; set; }
        
        [JsonIgnore]
        public Dictionary<string, (double angle, string status, Color color)> AngleStatuses { get; set; }
            = new Dictionary<string, (double angle, string status, Color color)>();

        [JsonPropertyName("Angles")]
        public List<SerializableAngle> SerializableAngles
        {
            get
            {
                return AngleStatuses.Select(kvp => new SerializableAngle
                {
                    Key = kvp.Key,
                    Angle = kvp.Value.angle,
                    Status = kvp.Value.status,
                    ColorHex = kvp.Value.color.ToArgbHex()
                }).ToList();
            }

            set
            {
                AngleStatuses = new Dictionary<string, (double angle, string status, Color color)>();
                foreach (var item in value)
                {
                    try
                    {
                        var color = Color.FromArgb(item.ColorHex);
                        AngleStatuses[item.Key] = (item.Angle, item.Status, color);
                    }
                    catch
                    {
                        // Usar color por defecto si falla
                        AngleStatuses[item.Key] = (item.Angle, item.Status, Colors.Black);
                    }
                }
            }
        }
    }
    
    public class SerializableAngle
    {
        public string Key { get; set; }
        public double Angle { get; set; }
        public string Status { get; set; }
        public string ColorHex { get; set; }
    }
}
