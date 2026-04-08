using CommunityToolkit.Maui.Layouts;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace App_pose_4
{
    public partial class SessionDetailPage : ContentPage
    {
        private readonly AnalysisSession _session;

        public SessionDetailPage(AnalysisSession session)
        {
            InitializeComponent();
            _session = session;
            BindingContext = session;
            LoadSessionData();
        }

        private void LoadSessionData()
        {
            // 1. Mostrar metadatos básicos
            sessionNameLabel.Text = _session.CustomName;
            dateLabel.Text = _session.CreatedAt.ToString("f");
            configLabel.Text = _session.Configuration.Name;

            // 2. Cargar miniatura si existe
            if (!string.IsNullOrEmpty(_session.ThumbnailPath))
            {
                thumbnailImage.Source = ImageSource.FromFile(_session.ThumbnailPath);
            }

            // 3. Generar estadísticas
            GenerateStats();

            // 4. Generar gráficos (puede ser asíncrono si son complejos)
            Task.Run(() => GenerateCharts());
        }

        private void GenerateStats()
        {
            // Calcular estadísticas por ángulo
            var statsByAngle = new Dictionary<string, (int correct, int warning, int incorrect)>();

            foreach (var frame in _session.Frames)
            {
                foreach (var angle in frame.AngleStatuses)
                {
                    if (!statsByAngle.ContainsKey(angle.Key))
                    {
                        statsByAngle[angle.Key] = (0, 0, 0);
                    }

                    var (correct, warning, incorrect) = statsByAngle[angle.Key];

                    switch (angle.Value.status)
                    {
                        case "Correcto": correct++; break;
                        case "Advertencia": warning++; break;
                        case "Incorrecto": incorrect++; break;
                    }

                    statsByAngle[angle.Key] = (correct, warning, incorrect);
                }
            }

            // Mostrar en UI
            statsContainer.Children.Clear();
            foreach (var angleStat in statsByAngle)
            {
                var total = angleStat.Value.correct + angleStat.Value.warning + angleStat.Value.incorrect;
                var correctPct = total > 0 ? (angleStat.Value.correct * 100.0) / total : 0;

                var statLabel = new Label
                {
                    Text = $"{angleStat.Key}: {correctPct:F1}% correcto",
                    FontSize = 16,
                    Margin = new Thickness(0, 5)
                };
                statsContainer.Children.Add(statLabel);
            }
        }

        private void GenerateCharts()
        {
            // Generar gráficos usando Microcharts o SkiaSharp
            // Ejemplo: Gráfico de líneas para un ángulo específico a lo largo de los frames

            // NOTA: Esta operación debe ejecutarse en el hilo principal al actualizar la UI
            MainThread.BeginInvokeOnMainThread(() =>
            {
                // Aquí se actualizaría la vista del gráfico
            });
        }

        private async void OnPlayClicked(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_session.VideoPath))
            {
                var videoDir = Path.GetDirectoryName(_session.VideoPath);
                await Navigation.PushAsync(new FullScreenVideoPage(videoDir));
            }
            else
            {
                await DisplayAlert("Error", "No hay video disponible para esta sesión", "OK");
            }
        }

        private async void OnExportClicked(object sender, EventArgs e)
        {
            // Generar reporte PDF y compartir
            var pdfPath = GeneratePdfReport();
            await Share.RequestAsync(new ShareFileRequest
            {
                Title = $"Reporte de sesión: {_session.CustomName}",
                File = new ShareFile(pdfPath)
            });
        }

        private string GeneratePdfReport()
        {
            // Lógica para generar un PDF con los datos de la sesión
            // Retornar la ruta del archivo PDF generado
            return string.Empty; // Implementación real iría aquí
        }
    }
}