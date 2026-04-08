using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace App_pose_4
{
    public static class AppData
    {
        
        private static DatabaseService _database = new DatabaseService();
        public static readonly string SessionsDirectory = Path.Combine(FileSystem.AppDataDirectory, "Sessions");

        private const string CustomNamesKey = "session_custom_names";
        private static Dictionary<string, string> _customNames = new Dictionary<string, string>();
        private static List<AnalysisSession> _allSessions = new List<AnalysisSession>();
        private static AnalysisSession _currentSession;

        public static List<AnalysisSession> AllSessions => _allSessions;
        public static AnalysisSession CurrentSession => _currentSession;

        public static void SetCurrentSession(AnalysisSession session)
        {
            _currentSession = session;
        }
        public static void Initialize()
        {
            Directory.CreateDirectory(SessionsDirectory);
            LoadSessionList();
            LoadCustomNames();
        }

        

        private static void LoadCustomNames()
        {
            try
            {
                var json = Preferences.Get(CustomNamesKey, "{}");
                _customNames = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                              ?? new Dictionary<string, string>();
            }
            catch
            {
                _customNames = new Dictionary<string, string>();
            }
        }

        public static void SaveCustomNames()
        {
            try
            {
                var json = JsonSerializer.Serialize(_customNames);
                Preferences.Set(CustomNamesKey, json);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error guardando nombres personalizados: {ex}");
            }
        }

        public static string GetCustomName(string sessionId)
        {
            return _customNames.TryGetValue(sessionId, out var name) ? name : null;
        }

        public static void SetCustomName(string sessionId, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                _customNames.Remove(sessionId);
            else
                _customNames[sessionId] = name;

            SaveCustomNames();
        }

        private static void LoadSessionList()
        {
            try
            {
                var sessionFiles = Directory.GetFiles(SessionsDirectory, "*.json");
                _allSessions = new List<AnalysisSession>();

                foreach (var file in sessionFiles)
                {
                    try
                    {
                        // Leer solo los primeros 500 bytes para obtener metadatos básicos
                        using var stream = File.OpenRead(file);
                        using var reader = new StreamReader(stream);
                        var json = reader.ReadToEnd();

                        // Deserializar solo metadatos
                        var metadata = JsonSerializer.Deserialize<SessionMetadata>(json);

                        var session = new AnalysisSession
                        {
                            Id = metadata.Id,
                            CreatedAt = metadata.CreatedAt,
                            ThumbnailPath = metadata.ThumbnailPath,
                            VideoPath = metadata.VideoPath,
                            Configuration = metadata.Configuration
                        };

                        _allSessions.Add(session);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Error cargando metadatos de sesión {file}: {ex}");
                    }
                }

                // Ordenar por fecha de creación (más recientes primero)
                _allSessions = _allSessions
                    .OrderByDescending(s => s.CreatedAt)
                    .ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error cargando lista de sesiones: {ex}");
            }
        }

        public static AnalysisSession LoadFullSession(string sessionId)
        {
            try
            {
                var filePath = Path.Combine(SessionsDirectory, $"{sessionId}.json");
                if (!File.Exists(filePath))
                {
                    Debug.WriteLine($"⚠️ Archivo no encontrado: {filePath}");
                    return null;
                }

                var options = new JsonSerializerOptions
                {
                    Converters = { new ColorJsonConverter() },
                    PropertyNameCaseInsensitive = true
                };

                var json = File.ReadAllText(filePath);
                var session = JsonSerializer.Deserialize<AnalysisSession>(json, options);

                // Verificación crítica
                if (session != null)
                {
                    Debug.WriteLine($"📦 Sesión cargada: {sessionId}");
                    Debug.WriteLine($"📊 Frames cargados: {session.Frames?.Count ?? 0}");

                    if (session.Frames != null && session.Frames.Count > 0)
                    {
                        Debug.WriteLine($"📐 Primer frame: {session.Frames[0].FrameNumber}");
                        Debug.WriteLine($"📐 Ángulos en primer frame: {session.Frames[0].AngleStatuses?.Count ?? 0}");
                    }
                }

                return session;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error cargando sesión completa {sessionId}: {ex}");
                return null;
            }
        }

        // Clase para cargar solo metadatos
        private class SessionMetadata
        {
            public string Id { get; set; }
            public DateTime CreatedAt { get; set; }
            public string ThumbnailPath { get; set; }
            public string VideoPath { get; set; }
            public WorkConfiguration Configuration { get; set; }
        }

        public static void SaveSession(AnalysisSession session)
        {
            try
            {
                var filePath = Path.Combine(SessionsDirectory, $"{session.Id}.json");
                var options = new JsonSerializerOptions
                {
                    Converters = { new ColorJsonConverter() },
                    WriteIndented = true,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                };

                var json = JsonSerializer.Serialize(session, options);
                File.WriteAllText(filePath, json);

                // Crear copia de depuración
                var debugPath = Path.Combine(FileSystem.CacheDirectory, $"{session.Id}_debug.json");
                File.WriteAllText(debugPath, json);

                Debug.WriteLine($"✅ Sesión guardada: {session.Id}");
                Debug.WriteLine($"📁 Ruta: {filePath}");
                Debug.WriteLine($"📊 Frames: {session.Frames?.Count ?? 0}");
                Debug.WriteLine($"📝 Copia de depuración: {debugPath}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error guardando sesión: {ex}");
            }
        }
        
        public static AnalysisSession LoadSession(string sessionId)
        {
            var filePath = Path.Combine(SessionsDirectory, $"{sessionId}.json");
            if (!File.Exists(filePath)) return null;

            try
            {
                var options = new JsonSerializerOptions
                {
                    Converters = { new ColorJsonConverter() }
                };

                var json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<AnalysisSession>(json, options);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error cargando sesión {sessionId}: {ex}");
                return null;
            }
        }

        private static List<FrameAngleData> ExtractAngleData(AnalysisSession session)
        {
            var result = new List<FrameAngleData>();

            foreach (var frame in session.Frames)
            {
                foreach (var angle in frame.AngleStatuses)
                {
                    result.Add(new FrameAngleData
                    {
                        FrameNumber = frame.FrameNumber,
                        AngleName = angle.Key,
                        Value = angle.Value.angle,
                        Status = angle.Value.status
                    });
                }
            }

            return result;
        }

        public static void StartNewSession(WorkConfiguration config, string videoPath = "")
        {
            _currentSession = new AnalysisSession
            {
                Id = Guid.NewGuid().ToString(),
                CreatedAt = DateTime.Now,
                Configuration = config,
                VideoPath = videoPath
            };

            _allSessions.Add(_currentSession);
            SaveSession(_currentSession);
        }
        
        public static void AddFrameData(FrameData data)
        {
            _currentSession?.Frames.Add(data);
        }

        public static void ClearCurrentSession()
        {
            _currentSession = null;
        }

        public static void DeleteSession(string sessionId)
        {
            try
            {
                var session = _allSessions.FirstOrDefault(s => s.Id == sessionId);
                if (session != null)
                {
                    _allSessions.Remove(session);

                    // Eliminar archivo de sesión
                    var filePath = Path.Combine(SessionsDirectory, $"{sessionId}.json");
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                        Debug.WriteLine($"🗑️ Sesión eliminada: {sessionId}");
                    }

                    // Eliminar miniatura
                    if (!string.IsNullOrEmpty(session.ThumbnailPath) &&
                        File.Exists(session.ThumbnailPath))
                    {
                        try
                        {
                            File.Delete(session.ThumbnailPath);
                            Debug.WriteLine($"🗑️ Miniatura eliminada: {session.ThumbnailPath}");
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"⚠️ Error eliminando miniatura: {ex}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"❌ Error eliminando sesión: {ex}");
            }
        }

        // Nuevo: Método para calcular estadísticas de sesión
        public static void CalculateSessionStats(AnalysisSession session)
        {
            if (session.Frames == null || !session.Frames.Any()) return;

            session.AverageAngles = new Dictionary<string, double>();
            session.MaxAngles = new Dictionary<string, double>();
            session.MinAngles = new Dictionary<string, double>();

            var allAngles = session.Frames
                .SelectMany(f => f.AngleStatuses)
                .GroupBy(a => a.Key);

            foreach (var angleGroup in allAngles)
            {
                var angles = angleGroup.Select(a => a.Value.angle).ToList();
                session.AverageAngles[angleGroup.Key] = angles.Average();
                session.MaxAngles[angleGroup.Key] = angles.Max();
                session.MinAngles[angleGroup.Key] = angles.Min();
            }
        }

        // Nuevo: Cargar sesiones por rango de fechas
        public static List<AnalysisSession> LoadSessionsByDateRange(DateTime start, DateTime end)
        {
            return _allSessions
                .Where(s => s.CreatedAt.Date >= start.Date && s.CreatedAt.Date <= end.Date)
                .OrderByDescending(s => s.CreatedAt)
                .ToList();
        }

        // Nuevo: Guardar nombre personalizado
        public static void SaveSessionName(string sessionId, string name)
        {
            var session = _allSessions.FirstOrDefault(s => s.Id == sessionId);
            if (session != null)
            {
                session.CustomName = name;
                SaveSession(session);
            }
        }

        public static List<AnalysisSession> GetSessionsByDate(DateTime date)
        {
            return AllSessions
                .Where(s => s.CreatedAt.Date == date.Date)
                .OrderByDescending(s => s.CreatedAt)
                .ToList();
        }
    }

    public class AnalysisSession
    {
        public string Id { get; set; }
        public DateTime CreatedAt { get; set; }
        public WorkConfiguration Configuration { get; set; }
        public List<FrameData> Frames { get; } = new List<FrameData>();
        public string VideoPath { get; set; }
        public string ThumbnailPath { get; set; }

        // Nuevo: Nombre editable por el usuario
        private string _customName;
        public string CustomName
        {
            get => string.IsNullOrWhiteSpace(_customName)
                ? $"{CreatedAt:yyyy-MM-dd HH:mm}"
                : _customName;
            set => _customName = value;
        }

        // Nuevo: Propiedades para agrupación
        public string DateGroup => CreatedAt.ToString("yyyy-MM-dd");
        public string TimeDisplay => CreatedAt.ToString("HH:mm");

        // Nuevo: Datos estadísticos para gráficos rápidos
        public Dictionary<string, double> AverageAngles { get; set; }
        public Dictionary<string, double> MaxAngles { get; set; }
        public Dictionary<string, double> MinAngles { get; set; }

        public double AveragePostureScore
        {
            get
            {
                if (Frames == null || !Frames.Any()) return 0;

                double totalScore = 0;
                int totalAngles = 0;

                foreach (var frame in Frames)
                {
                    foreach (var angle in frame.AngleStatuses)
                    {
                        totalScore += angle.Value.status switch
                        {
                            "Correcto" => 1.0,
                            "Advertencia" => 0.5,
                            _ => 0.0
                        };
                        totalAngles++;
                    }
                }

                return totalAngles > 0 ? (totalScore / totalAngles) * 100 : 0;
            }
        }
    }

    public class FrameData
    {
        public int FrameNumber { get; set; }

        [JsonIgnore]
        public Dictionary<string, (double angle, string status, Color color)> AngleStatuses { get; set; }
            = new Dictionary<string, (double angle, string status, Color color)>();

        [JsonPropertyName("Angles")]
        public Dictionary<string, SerializableAngle> SerializableAngles
        {
            get => AngleStatuses?.ToDictionary(
                k => k.Key,
                v => new SerializableAngle
                {
                    Angle = v.Value.angle,
                    Status = v.Value.status,
                    ColorHex = v.Value.color.ToArgbHex()
                });

            set
            {
                if (value == null) return;

                AngleStatuses = value.ToDictionary(
                    k => k.Key,
                    v => (v.Value.Angle, v.Value.Status, ColorFromHex(v.Value.ColorHex))
                );
            }
        }

        private Color ColorFromHex(string hex)
        {
            try
            {
                return Color.FromArgb(hex);
            }
            catch
            {
                return Colors.Black;
            }
        }
    }

    public class SerializableAngle
    {
        public double Angle { get; set; }
        public string Status { get; set; }
        public string ColorHex { get; set; }
    }

    public class ColorJsonConverter : System.Text.Json.Serialization.JsonConverter<Color>
    {
        public override Color Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var hex = reader.GetString();
            return Color.FromArgb(hex);
        }

        public override void Write(System.Text.Json.Utf8JsonWriter writer, Color value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToArgbHex());
        }
    }

    public static class ColorExtensions
    {
        public static string ToArgbHex(this Color color)
        {
            return $"#{(int)(color.Alpha * 255):X2}" +
                   $"{(int)(color.Red * 255):X2}" +
                   $"{(int)(color.Green * 255):X2}" +
                   $"{(int)(color.Blue * 255):X2}";
        }
    }
}