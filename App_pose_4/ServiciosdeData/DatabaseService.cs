using SQLite;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace App_pose_4
{
    public class DatabaseService
    {
        private SQLiteAsyncConnection _database;

        public DatabaseService()
        {
            _database = new SQLiteAsyncConnection(
                Path.Combine(FileSystem.AppDataDirectory, "pose_analysis.db3")
            );
            InitializeDatabase();
        }

        private async void InitializeDatabase()
        {
            // Crear solo tablas necesarias para gráficas
            await _database.CreateTableAsync<SessionSummary>();
            await _database.CreateTableAsync<AngleStat>();
            await _database.CreateTableAsync<FrameAngleData>();
        }

        // Guardar resumen de sesión (para pantalla de historial)
        public async Task SaveSessionSummary(AnalysisSession session)
        {
            var summary = new SessionSummary
            {
                SessionId = session.Id,
                CreatedAt = session.CreatedAt,
                ConfigurationName = session.Configuration?.Name ?? "Desconocido",
                CustomName = session.CustomName,
                AverageScore = session.AveragePostureScore,
                ThumbnailPath = session.ThumbnailPath
            };

            await _database.InsertOrReplaceAsync(summary);
        }

        // Guardar datos detallados para gráficas
        public async Task SaveSessionDetails(string sessionId, List<FrameAngleData> angleData)
        {
            foreach (var data in angleData)
            {
                data.SessionId = sessionId;
                await _database.InsertAsync(data);
            }

            // Calcular y guardar estadísticas resumidas
            var stats = CalculateAngleStats(angleData);
            foreach (var stat in stats)
            {
                stat.SessionId = sessionId;
                await _database.InsertAsync(stat);
            }
        }

        private List<AngleStat> CalculateAngleStats(List<FrameAngleData> angleData)
        {
            return angleData
                .GroupBy(a => a.AngleName)
                .Select(g => new AngleStat
                {
                    AngleName = g.Key,
                    Average = g.Average(a => a.Value),
                    Min = g.Min(a => a.Value),
                    Max = g.Max(a => a.Value)
                })
                .ToList();
        }

        // Recuperar datos para gráficas
        public async Task<List<AngleStat>> GetAngleStats(string sessionId)
        {
            return await _database.Table<AngleStat>()
                .Where(a => a.SessionId == sessionId)
                .ToListAsync();
        }

        public async Task<List<FrameAngleData>> GetTimelineData(string sessionId, string angleName)
        {
            return await _database.Table<FrameAngleData>()
                .Where(a => a.SessionId == sessionId && a.AngleName == angleName)
                .OrderBy(a => a.FrameNumber)
                .ToListAsync();
        }
    }

    [Table("SessionSummaries")]
    public class SessionSummary
    {
        [PrimaryKey]
        public string SessionId { get; set; }
        public DateTime CreatedAt { get; set; }
        public string ConfigurationName { get; set; }
        public string CustomName { get; set; }
        public double AverageScore { get; set; }
        public string ThumbnailPath { get; set; }
    }

    [Table("AngleStats")]
    public class AngleStat
    {
        [PrimaryKey, AutoIncrement]
        public int Id { get; set; }
        public string SessionId { get; set; }
        public string AngleName { get; set; }
        public double Average { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
    }

    [Table("FrameAngleData")]
    public class FrameAngleData
    {
        [PrimaryKey, AutoIncrement]
        public int Id { get; set; }
        public string SessionId { get; set; }
        public int FrameNumber { get; set; }
        public string AngleName { get; set; }
        public double Value { get; set; }
        public string Status { get; set; }
    }
}