using Microcharts;
using SkiaSharp;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Maui.Controls;
using System.Diagnostics;
using System;
using System.Threading.Tasks;
using System.Collections.ObjectModel;
using System.IO;
using System.Timers;
using System.Threading;

namespace App_pose_4
{
    public partial class Mostrargrafica : ContentPage
    {
        private FramePlayer _framePlayer;
        private string _sessionFramesDirectory;

        public List<AngleData> AllAngles { get; set; }
        public Chart Chart { get; set; }
        public Chart AccumulativeChart { get; set; }
        public Chart MainPieChart { get; set; }
        public Chart PieChartCorrect { get; set; }
        public Chart PieChartWarning { get; set; }
        public Chart PieChartIncorrect { get; set; }
        public Chart AngleComparisonChart { get; set; }
        public Chart TrendsChart { get; set; }

        private int _totalCorrect = 0;
        private int _totalWarning = 0;
        private int _totalIncorrect = 0;
        private bool _isDataLoaded = false;

        // Variables para la línea de tiempo
        private int _currentFrameIndex = 0;
        private System.Timers.Timer _playbackTimer;
        private int _totalFrames = 0;

        private List<string> _framePaths;

        private Dictionary<string, ImageSource> _frameCache = new Dictionary<string, ImageSource>();

        // Playback control
        private CancellationTokenSource _playbackCts;
        private bool _isPlaying = false;
        private bool _isPaused = false;

        // Protección para cambios programáticos del slider
        private bool _isUpdatingSliderProgrammatically = false;
        
        public Mostrargrafica()
        {
            InitializeComponent();
            BindingContext = this;

            // Inicializar FramePlayer
            _framePlayer = new FramePlayer();
            _framePlayer.FrameChanged += OnFrameChanged;
            _framePlayer.PlayStateChanged += OnPlayStateChanged;
        }
        
        protected override void OnAppearing()
        {
            base.OnAppearing();

            if (!_isDataLoaded || AppData.CurrentSession?.Frames == null)
            {
                LoadSessionData();
            }
            else
            {
                // Si los datos ya están cargados, asegurar que los frames estén listos
                LoadFramePaths();
            }
        }
        
        private void LoadSessionData()
        {
            try
            {
                if (AppData.CurrentSession == null)
                {
                    noDataLabel.IsVisible = true;
                    chartsContainer.IsVisible = false;
                    return;
                }

                // Fuerza recarga incluso si ya estaba marcada como cargada
                _isDataLoaded = false;

                if (!_isDataLoaded)
                {
                    // Verificar si los frames están vacíos
                    if (AppData.CurrentSession.Frames == null ||
                        AppData.CurrentSession.Frames.Count == 0)
                    {
                        Debug.WriteLine("Recargando sesión desde almacenamiento...");
                        var fullSession = AppData.LoadFullSession(AppData.CurrentSession.Id);

                        if (fullSession != null && fullSession.Frames?.Count > 0)
                        {
                            AppData.SetCurrentSession(fullSession);
                        }
                        else
                        {
                            Debug.WriteLine("No se pudieron cargar los datos de frames");
                            noDataLabel.IsVisible = true;
                            chartsContainer.IsVisible = false;
                            return;
                        }
                    }

                    LoadFramePaths();

                    LoadChartData();
                    _isDataLoaded = true;
                }
            }

            catch (Exception ex)
            {
                Debug.WriteLine($"Error en LoadSessionData: {ex}");
                DisplayAlert("Error", $"Error cargando datos: {ex.Message}", "OK");
                noDataLabel.IsVisible = true;
                chartsContainer.IsVisible = false;
            }
        }

        private void LoadFramePaths()
        {
            try
            {
                if (AppData.CurrentSession == null)
                {
                    _framePaths = new List<string>();
                    _totalFrames = 0;
                    timelineSlider.Maximum = 0;
                    lblTotalFrames.Text = "0";
                    return;
                }

                _sessionFramesDirectory = Path.Combine(
                    FileSystem.AppDataDirectory,
                    "frames",
                    AppData.CurrentSession.Id,
                    "processed");

                Debug.WriteLine($"Buscando frames en: {_sessionFramesDirectory}");

                string framesDir = null;
                if (Directory.Exists(_sessionFramesDirectory))
                    framesDir = _sessionFramesDirectory;
                else
                {
                    var alternativePath = Path.Combine(FileSystem.AppDataDirectory, "frames", AppData.CurrentSession.Id);
                    if (Directory.Exists(alternativePath)) framesDir = alternativePath;
                }

                if (framesDir == null)
                {
                    Debug.WriteLine("No se encontraron directorios de frames");
                    _framePaths = new List<string>();
                    _totalFrames = 0;
                    timelineSlider.Maximum = 0;
                    lblTotalFrames.Text = "0";
                    return;
                }

                _framePaths = Directory.GetFiles(framesDir)
                                       .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                                                || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                                                || f.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
                                       .OrderBy(x => x)
                                       .ToList();

                _totalFrames = _framePaths.Count;
                lblTotalFrames.Text = _totalFrames.ToString();
                timelineSlider.Maximum = _totalFrames > 0 ? _totalFrames - 1 : 0;

                // Mantener sincronía opcional con _framePlayer si lo usas
                if (_framePlayer != null && _framePlayer.TotalFrames == 0)
                {
                    _framePlayer.LoadFrames(framesDir);
                }

                // Mostrar primer frame si existe
                if (_totalFrames > 0)
                {
                    _currentFrameIndex = 0;
                    ShowFrameAtIndex(0);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en LoadFramePaths: {ex}");
            }
        }

        private void ShowFrameAtIndex(int index)
        {
            try
            {
                if ((_framePaths == null || _framePaths.Count == 0) && _framePlayer == null)
                {
                    Debug.WriteLine("No hay frames para mostrar.");
                    currentFrameImage.Source = null;
                    return;
                }

                // Preferir _framePaths si está disponible, sino intentar con _framePlayer
                string file = null;
                if (_framePaths != null && _framePaths.Count > 0)
                {
                    index = Math.Clamp(index, 0, _framePaths.Count - 1);
                    file = _framePaths[index];
                }
                else if (_framePlayer != null)
                {
                    index = Math.Clamp(index, 0, _framePlayer.TotalFrames - 1);
                    try
                    {
                        file = _framePlayer.GetFramePath(index);
                    }
                    catch { file = null; }
                }

                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                {
                    Debug.WriteLine($"Archivo no encontrado: {file}");
                    return;
                }

                // Leer bytes (thread-safe) y crear ImageSource
                var bytes = File.ReadAllBytes(file);
                var imgSource = ImageSource.FromStream(() => new MemoryStream(bytes));

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    currentFrameImage.IsVisible = true;
                    currentFrameImage.Source = imgSource;

                    // actualizar slider/label de forma segura
                    _isUpdatingSliderProgrammatically = true;
                    timelineSlider.Value = index;
                    lblCurrentFrame.Text = $"{index + 1}/{_totalFrames}";
                    _isUpdatingSliderProgrammatically = false;
                });

                _currentFrameIndex = index;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en ShowFrameAtIndex: {ex}");
            }
        }

        private async Task PlayProcessedVideo(int fps = 30)
        {
            if (_framePaths == null || _framePaths.Count == 0) return;

            // Cancelar reproducción previa
            _playbackCts?.Cancel();
            _playbackCts = new CancellationTokenSource();
            var token = _playbackCts.Token;

            _isPlaying = true;
            _isPaused = false;

            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (btnPlayPause != null) btnPlayPause.Text = "⏸ Pausar";
            });

            int delayMs = (int)(1000.0 / Math.Max(1, fps));

            if (_currentFrameIndex >= _framePaths.Count) _currentFrameIndex = 0;

            try
            {
                while (_currentFrameIndex < _framePaths.Count && !token.IsCancellationRequested)
                {
                    // Si está en pausa, esperar hasta resumir o cancelar
                    while (_isPaused && !token.IsCancellationRequested)
                    {
                        try
                        {
                            await Task.Delay(100, token).ConfigureAwait(false);
                        }
                        catch (TaskCanceledException) { break; }
                    }

                    if (token.IsCancellationRequested) break;

                    ShowFrameAtIndex(_currentFrameIndex);
                    _currentFrameIndex++;

                    try
                    {
                        await Task.Delay(delayMs, token).ConfigureAwait(false);
                    }
                    catch (TaskCanceledException) { break; }
                }
            }
            finally
            {
                _isPlaying = false;
                _isPaused = false;
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (btnPlayPause != null) btnPlayPause.Text = "▶ Reanudar";
                });
            }
        }

        private void OnPlayPauseClicked(object sender, EventArgs e)
        {
            try
            {
                if (!_isPlaying)
                {
                    // Iniciar reproducción (fire-and-forget)
                    _ = PlayProcessedVideo(fps: 30);
                }
                else
                {
                    // Si está reproduciendo, alternar pausa
                    _isPaused = !_isPaused;
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        btnPlayPause.Text = _isPaused ? "▶ Reanudar" : "⏸ Pausar";
                    });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en OnPlayPauseClicked: {ex}");
            }
        }

        private void OnRewindClicked(object sender, EventArgs e)
        {
            try
            {
                var newIndex = Math.Max(0, _currentFrameIndex - 10);
                _currentFrameIndex = newIndex;
                ShowFrameAtIndex(newIndex);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en OnRewindClicked: {ex}");
            }
        }

        private void OnForwardClicked(object sender, EventArgs e)
        {
            try
            {
                var newIndex = Math.Min((_framePaths?.Count ?? 1) - 1, _currentFrameIndex + 10);
                _currentFrameIndex = newIndex;
                ShowFrameAtIndex(newIndex);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en OnForwardClicked: {ex}");
            }
        }

        private void OnTimelineSliderValueChanged(object sender, ValueChangedEventArgs e)
        {
            try
            {
                if (_isUpdatingSliderProgrammatically) return;

                int newIndex = (int)e.NewValue;
                // Si estamos reproduciendo, movemos el índice pero no pausamos; si prefieres que al mover pausae, set _isPaused=true
                _currentFrameIndex = Math.Clamp(newIndex, 0, (_framePaths?.Count ?? 1) - 1);
                ShowFrameAtIndex(_currentFrameIndex);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en OnTimelineSliderValueChanged: {ex}");
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            _playbackCts?.Cancel();
            _frameCache?.Clear();
        }

        private void OnFrameChanged()
        {
            // Actualizar imagen del frame
            var framePath = _framePlayer.GetFramePath(_framePlayer.CurrentFrameIndex);

            if (!string.IsNullOrEmpty(framePath) && File.Exists(framePath))
            {
                currentFrameImage.Source = ImageSource.FromFile(framePath);
            }

            // Actualizar UI
            timelineSlider.Value = _framePlayer.CurrentFrameIndex;
            lblCurrentFrame.Text = $"{_framePlayer.CurrentFrameIndex + 1}/{_framePlayer.TotalFrames}";

            // Forzar redibujo de la gráfica
            Device.BeginInvokeOnMainThread(() =>
            {
                accumulativeChartView.Chart = null;
                accumulativeChartView.Chart = AccumulativeChart;
            });
        }

        private void OnPlayStateChanged()
        {
            // Actualizar botón de play/pause
            btnPlayPause.Text = _framePlayer.IsPlaying ? "?" : "?";
        }

        private void DisplayCurrentFrame()
        {
            try
            {
                Debug.WriteLine("=== INICIO DIAGNÓSTICO DISPLAYCURRENTFRAME ===");

                if (_framePaths == null || _framePaths.Count == 0)
                {
                    Debug.WriteLine("No hay frames disponibles para mostrar");
                    currentFrameImage.Source = null;
                    return;
                }

                Debug.WriteLine($"Total frames: {_framePaths.Count}, Índice actual: {_currentFrameIndex}");

                if (_currentFrameIndex >= 0 && _currentFrameIndex < _framePaths.Count)
                {
                    var framePath = _framePaths[_currentFrameIndex];
                    Debug.WriteLine($"Intentando mostrar: {framePath}");

                    if (File.Exists(framePath))
                    {
                        Debug.WriteLine("Archivo existe");
                        Debug.WriteLine($"Tamaño: {new FileInfo(framePath).Length} bytes");

                        // Intentar cargar con el método de MainPage
                        try
                        {
                            using var stream = new MemoryStream(File.ReadAllBytes(framePath));
                            currentFrameImage.Source = ImageSource.FromStream(() => new MemoryStream(stream.ToArray()));
                            Debug.WriteLine("? Imagen asignada con ImageSource.FromStream");
                        }
                        catch (Exception imgEx)
                        {
                            Debug.WriteLine($"? Error al cargar imagen: {imgEx}");
                        }
                    }
                    else
                    {
                        Debug.WriteLine("? Archivo no encontrado");
                    }
                }
                else
                {
                    Debug.WriteLine("Índice fuera de rango");
                }

                Debug.WriteLine("=== FIN DIAGNÓSTICO ===");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"?? Error en DisplayCurrentFrame: {ex}");
            }
        }

        public class AngleData
        {
            public int FrameNumber { get; set; }
            public string AngleName { get; set; }
            public double AngleValue { get; set; }
            public string Status { get; set; }
            public Color StatusColor { get; set; }
        }

        private void CleanupChartResources()
        {
            try
            {
                Chart = null;
                AccumulativeChart = null;
                MainPieChart = null;
                PieChartCorrect = null;
                PieChartWarning = null;
                PieChartIncorrect = null;
                AngleComparisonChart = null;
                TrendsChart = null;

                if (AllAngles != null)
                {
                    AllAngles.Clear();
                    AllAngles = null;
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en limpieza: {ex.Message}");
            }
        }

        private void LoadChartData()
        {
            try
            {
                // Verificar si hay sesión activa y datos
                if (AppData.CurrentSession == null ||
                    AppData.CurrentSession.Frames == null ||
                    AppData.CurrentSession.Frames.Count == 0)
                {
                    noDataLabel.IsVisible = true;
                    chartsContainer.IsVisible = false;
                    return;
                }

                var frameData = AppData.CurrentSession.Frames.ToList();
                Debug.WriteLine($"Cargando gráficas con {frameData.Count} frames");

                noDataLabel.IsVisible = false;
                chartsContainer.IsVisible = true;

                // Colores para las gráficas
                var correctColor = SKColor.Parse("#4CAF50");  // Verde
                var warningColor = SKColor.Parse("#FFC107");  // Amarillo
                var incorrectColor = SKColor.Parse("#F44336"); // Rojo

                // Calcular totales
                CalculateTotals(frameData);

                // 1. Gráficas de pastel para cada categoría
                CreatePieCharts(frameData, correctColor, warningColor, incorrectColor);

                // 2. Gráfica no acumulativa (por grupo de frames)
                CreateNonAccumulativeChart(frameData, correctColor, warningColor, incorrectColor);

                // 3. Línea de tiempo interactiva
                CreateAccumulativeChart(frameData, correctColor, warningColor, incorrectColor);

                // 4. Gráfica de comparación por ángulo
                CreateAngleComparisonChart(frameData, correctColor, warningColor, incorrectColor);

                // 5. Gráfica de tendencias (todas las series)
                CreateTrendsChart(frameData, correctColor, warningColor, incorrectColor);

                CreateAllAnglesList(frameData);

                // Actualizar UI
                UpdateChartViews();

                // Exportar gráfica principal
                var png = RenderChartToPng(Chart, 800, 600);
                var sessionDir = Path.Combine(AppData.SessionsDirectory, AppData.CurrentSession.Id);
                Directory.CreateDirectory(sessionDir);
                var graphFile = Path.Combine(sessionDir, "chart.png");
                File.WriteAllBytes(graphFile, png);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error cargando gráficas: {ex}");
                DisplayAlert("Error", $"Error generando gráficas: {ex.Message}", "OK");
                noDataLabel.IsVisible = true;
                chartsContainer.IsVisible = false;
            }
        }

        private void UpdateChartViews()
        {
            chartView.Chart = Chart;
            accumulativeChartView.Chart = AccumulativeChart;
            mainPieChartView.Chart = MainPieChart;
            pieChartCorrect.Chart = PieChartCorrect;
            pieChartWarning.Chart = PieChartWarning;
            pieChartIncorrect.Chart = PieChartIncorrect;
            angleComparisonChart.Chart = AngleComparisonChart;
            trendsChartView.Chart = TrendsChart;

            fullAnglesListView.ItemsSource = AllAngles;
        }

        private void CreateAllAnglesList(List<FrameData> frameData)
        {
            AllAngles = new List<AngleData>();

            foreach (var frame in frameData)
            {
                foreach (var kvp in frame.AngleStatuses)
                {
                    AllAngles.Add(new AngleData
                    {
                        FrameNumber = frame.FrameNumber,
                        AngleName = kvp.Key,
                        AngleValue = kvp.Value.angle,
                        Status = kvp.Value.status,
                        StatusColor = kvp.Value.color
                    });
                }
            }

            // Ordenar por frame y luego por nombre de ángulo
            AllAngles = AllAngles
                .OrderBy(a => a.FrameNumber)
                .ThenBy(a => a.AngleName)
                .ToList();
        }

        private void CalculateTotals(List<FrameData> frameData)
        {
            _totalCorrect = 0;
            _totalWarning = 0;
            _totalIncorrect = 0;

            foreach (var frame in frameData)
            {
                foreach (var angle in frame.AngleStatuses.Values)
                {
                    switch (angle.status)
                    {
                        case "Correcto": _totalCorrect++; break;
                        case "Advertencia": _totalWarning++; break;
                        case "Incorrecto": _totalIncorrect++; break;
                    }
                }
            }

            lblCorrectCount.Text = _totalCorrect.ToString();
            lblWarningCount.Text = _totalWarning.ToString();
            lblIncorrectCount.Text = _totalIncorrect.ToString();
        }

        private void CreatePieCharts(List<FrameData> frameData,
                                    SKColor correctColor,
                                    SKColor warningColor,
                                    SKColor incorrectColor)
        {
            // Gráfica de pastel principal
            MainPieChart = new PieChart
            {
                Entries = new[]
                {
                    new ChartEntry(_totalCorrect)
                    {
                        Label = "Correcto",
                        ValueLabel = _totalCorrect.ToString(),
                        Color = correctColor,
                        ValueLabelColor = correctColor
                    },
                    new ChartEntry(_totalWarning)
                    {
                        Label = "Advertencia",
                        ValueLabel = _totalWarning.ToString(),
                        Color = warningColor,
                        ValueLabelColor = warningColor
                    },
                    new ChartEntry(_totalIncorrect)
                    {
                        Label = "Incorrecto",
                        ValueLabel = _totalIncorrect.ToString(),
                        Color = incorrectColor,
                        ValueLabelColor = incorrectColor
                    }
                },
                LabelTextSize = 30,
                AnimationDuration = TimeSpan.FromSeconds(1),
                LabelMode = LabelMode.RightOnly
            };

            // Mini gráficas para cada categoría
            PieChartCorrect = new RadialGaugeChart
            {
                Entries = new[] { new ChartEntry(_totalCorrect) { Color = correctColor } },
                AnimationDuration = TimeSpan.FromSeconds(1),
                MaxValue = _totalCorrect + _totalWarning + _totalIncorrect
            };

            PieChartWarning = new RadialGaugeChart
            {
                Entries = new[] { new ChartEntry(_totalWarning) { Color = warningColor } },
                AnimationDuration = TimeSpan.FromSeconds(1),
                MaxValue = _totalCorrect + _totalWarning + _totalIncorrect
            };

            PieChartIncorrect = new RadialGaugeChart
            {
                Entries = new[] { new ChartEntry(_totalIncorrect) { Color = incorrectColor } },
                AnimationDuration = TimeSpan.FromSeconds(1),
                MaxValue = _totalCorrect + _totalWarning + _totalIncorrect
            };
        }

        private void CreateNonAccumulativeChart(List<FrameData> frameData,
                                       SKColor correctColor,
                                       SKColor warningColor,
                                       SKColor incorrectColor)
        {
            // Agrupar frames en bloques para reducir densidad
            int groupSize = frameData.Count > 50 ? 5 : 1;
            var groupedData = new List<FrameData>();

            for (int i = 0; i < frameData.Count; i += groupSize)
            {
                var group = frameData.Skip(i).Take(groupSize).ToList();
                var groupedFrame = new FrameData
                {
                    FrameNumber = group.First().FrameNumber,
                    AngleStatuses = new Dictionary<string, (double angle, string status, Color color)>()
                };

                // Combinar datos de todos los frames en el grupo
                foreach (var frame in group)
                {
                    foreach (var kvp in frame.AngleStatuses)
                    {
                        groupedFrame.AngleStatuses[kvp.Key] = kvp.Value;
                    }
                }
                groupedData.Add(groupedFrame);
            }

            var entriesCorrect = new List<ChartEntry>();
            var entriesWarning = new List<ChartEntry>();
            var entriesIncorrect = new List<ChartEntry>();

            foreach (var frame in groupedData)
            {
                int correctCount = 0;
                int warningCount = 0;
                int incorrectCount = 0;

                foreach (var angle in frame.AngleStatuses.Values)
                {
                    switch (angle.status)
                    {
                        case "Correcto": correctCount++; break;
                        case "Advertencia": warningCount++; break;
                        case "Incorrecto": incorrectCount++; break;
                    }
                }

                bool showLabel = groupedData.IndexOf(frame) % 5 == 0;

                entriesCorrect.Add(new ChartEntry(correctCount)
                {
                    Label = showLabel ? $"F{frame.FrameNumber}" : null,
                    ValueLabel = correctCount > 0 ? correctCount.ToString() : "",
                    Color = correctColor,
                    ValueLabelColor = correctColor
                });

                entriesWarning.Add(new ChartEntry(warningCount)
                {
                    Label = null,
                    ValueLabel = warningCount > 0 ? warningCount.ToString() : "",
                    Color = warningColor,
                    ValueLabelColor = warningColor
                });

                entriesIncorrect.Add(new ChartEntry(incorrectCount)
                {
                    Label = null,
                    ValueLabel = incorrectCount > 0 ? incorrectCount.ToString() : "",
                    Color = incorrectColor,
                    ValueLabelColor = incorrectColor
                });
            }

            Chart = new BarChart
            {
                Entries = entriesCorrect.Concat(entriesWarning).Concat(entriesIncorrect).ToList(),
                LabelTextSize = 20,
                ValueLabelTextSize = 16,
                ValueLabelOrientation = Orientation.Horizontal,
                Margin = 10,
                AnimationDuration = TimeSpan.Zero,
                BackgroundColor = SKColors.White,
            };
        }

        private void CreateAccumulativeChart(List<FrameData> frameData,
                                    SKColor correctColor,
                                    SKColor warningColor,
                                    SKColor incorrectColor)
        {
            _totalFrames = frameData.Count;
            var timelineEntries = new List<ChartEntry>();

            // Calcular precisión por frame
            foreach (var frame in frameData)
            {
                int correctCount = 0;
                int totalAngles = frame.AngleStatuses.Count;

                if (totalAngles == 0) continue; // Evitar división por cero

                foreach (var angle in frame.AngleStatuses.Values)
                {
                    if (angle.status == "Correcto") correctCount++;
                }

                float accuracy = (float)correctCount / totalAngles;
                SKColor color;

                // Determinar color basado en precisión
                if (accuracy >= 0.8f) color = correctColor;
                else if (accuracy >= 0.6f) color = warningColor;
                else color = incorrectColor;

                timelineSlider.Maximum = _framePlayer.TotalFrames > 0 ? _framePlayer.TotalFrames - 1 : 0;
                timelineSlider.Value = 0;
                lblCurrentFrame.Text = $"0/{_framePlayer.TotalFrames}";

                timelineEntries.Add(new ChartEntry(accuracy)
                {
                    Color = color,
                    ValueLabel = accuracy.ToString("P0"),
                    TextColor = SKColors.Transparent,
                    ValueLabelColor = SKColors.Transparent
                });
            }

            AccumulativeChart = new LineChart
            {
                Entries = timelineEntries,
                LineMode = LineMode.Straight,
                PointMode = PointMode.Circle,
                LineSize = 3,
                PointSize = 8,
                AnimationDuration = TimeSpan.Zero,
                MinValue = 0,
                MaxValue = 1
            };

            // Configurar controles de línea de tiempo
            timelineSlider.Maximum = _totalFrames - 1;
            timelineSlider.Value = 0;
            lblCurrentFrame.Text = $"0/{_totalFrames}";
        }

        private void CreateAngleComparisonChart(List<FrameData> frameData,
                                               SKColor correctColor,
                                               SKColor warningColor,
                                               SKColor incorrectColor)
        {
            // Agrupar por ángulo
            var angleStats = new Dictionary<string, (int correct, int warning, int incorrect)>();

            foreach (var frame in frameData)
            {
                foreach (var kvp in frame.AngleStatuses)
                {
                    if (!angleStats.ContainsKey(kvp.Key))
                    {
                        angleStats[kvp.Key] = (0, 0, 0);
                    }

                    var (correct, warning, incorrect) = angleStats[kvp.Key];
                    switch (kvp.Value.status)
                    {
                        case "Correcto":
                            angleStats[kvp.Key] = (correct + 1, warning, incorrect);
                            break;
                        case "Advertencia":
                            angleStats[kvp.Key] = (correct, warning + 1, incorrect);
                            break;
                        case "Incorrecto":
                            angleStats[kvp.Key] = (correct, warning, incorrect + 1);
                            break;
                    }
                }
            }

            // Crear entradas para cada ángulo
            var entries = new List<ChartEntry>();

            foreach (var kvp in angleStats)
            {
                entries.Add(new ChartEntry(kvp.Value.correct)
                {
                    Label = $"{kvp.Key} (C)",
                    ValueLabel = kvp.Value.correct.ToString(),
                    Color = correctColor
                });

                entries.Add(new ChartEntry(kvp.Value.warning)
                {
                    Label = $"{kvp.Key} (A)",
                    ValueLabel = kvp.Value.warning.ToString(),
                    Color = warningColor
                });

                entries.Add(new ChartEntry(kvp.Value.incorrect)
                {
                    Label = $"{kvp.Key} (I)",
                    ValueLabel = kvp.Value.incorrect.ToString(),
                    Color = incorrectColor
                });
            }

            AngleComparisonChart = new BarChart
            {
                Entries = entries,
                LabelTextSize = 20,
                ValueLabelTextSize = 16,
                ValueLabelOrientation = Orientation.Horizontal,
                Margin = 10,
                AnimationDuration = TimeSpan.Zero,
                BackgroundColor = SKColors.Transparent
            };
        }

        private void CreateTrendsChart(List<FrameData> frameData,
                                     SKColor correctColor,
                                     SKColor warningColor,
                                     SKColor incorrectColor)
        {
            var correctEntries = new List<ChartEntry>();
            var warningEntries = new List<ChartEntry>();
            var incorrectEntries = new List<ChartEntry>();

            int correctCount = 0;
            int warningCount = 0;
            int incorrectCount = 0;

            // Procesar cada frame individualmente
            foreach (var frame in frameData)
            {
                int frameCorrect = 0;
                int frameWarning = 0;
                int frameIncorrect = 0;

                foreach (var angle in frame.AngleStatuses.Values)
                {
                    switch (angle.status)
                    {
                        case "Correcto": frameCorrect++; break;
                        case "Advertencia": frameWarning++; break;
                        case "Incorrecto": frameIncorrect++; break;
                    }
                }

                correctCount += frameCorrect;
                warningCount += frameWarning;
                incorrectCount += frameIncorrect;

                // Mostrar etiqueta solo cada 10 frames para evitar saturación
                bool showLabel = frameData.IndexOf(frame) % 10 == 0;

                correctEntries.Add(new ChartEntry(correctCount)
                {
                    Label = showLabel ? $"F{frame.FrameNumber}" : null,
                    ValueLabel = showLabel ? correctCount.ToString() : "",
                    Color = correctColor,
                    ValueLabelColor = correctColor
                });

                warningEntries.Add(new ChartEntry(warningCount)
                {
                    Label = null,
                    ValueLabel = showLabel ? warningCount.ToString() : "",
                    Color = warningColor,
                    ValueLabelColor = warningColor
                });

                incorrectEntries.Add(new ChartEntry(incorrectCount)
                {
                    Label = null,
                    ValueLabel = showLabel ? incorrectCount.ToString() : "",
                    Color = incorrectColor,
                    ValueLabelColor = incorrectColor
                });
            }

            // Crear gráfica de líneas con todas las series
            TrendsChart = new LineChart
            {
                Entries = correctEntries.Concat(warningEntries).Concat(incorrectEntries).ToList(),
                LabelTextSize = 20,
                ValueLabelTextSize = 16,
                LineMode = LineMode.Straight,
                PointMode = PointMode.Circle,
                LineSize = 4,
                PointSize = 8,
                ValueLabelOrientation = Orientation.Horizontal,
                AnimationDuration = TimeSpan.Zero,
                EnableYFadeOutGradient = true,
                MinValue = 0
            };
        }

        // ==================================================================
        // MÉTODOS PARA LA LÍNEA DE TIEMPO INTERACTIVA
        // ==================================================================

        private void UpdatePlaybackPosition(object sender, ElapsedEventArgs e)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_currentFrameIndex >= _totalFrames - 1)
                {
                    StopPlayback();
                    return;
                }

                _currentFrameIndex++;
                UpdateTimelinePosition();
            });
        }

        private void UpdateTimelinePosition()
        {
            try
            {
                timelineSlider.Value = _currentFrameIndex;
                lblCurrentFrame.Text = $"{_currentFrameIndex + 1}/{_totalFrames}";

                // Mostrar el frame actual
                DisplayCurrentFrame();

                // Forzar redibujo de la gráfica
                accumulativeChartView.Chart = null;
                accumulativeChartView.Chart = AccumulativeChart;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en UpdateTimelinePosition: {ex}");
            }
        }

        private void StartPlayback()
        {
            _isPlaying = true;
            _playbackTimer.Start();
            btnPlayPause.Text = "?";
        }

        private void StopPlayback()
        {
            _isPlaying = false;
            _playbackTimer.Stop();
            btnPlayPause.Text = "?";
        }

        // ==================================================================
        // MÉTODOS DE NAVEGACIÓN
        // ==================================================================

        private void OnSummaryClicked(object sender, EventArgs e)
        {
            HideAllSections();
            SummarySection.IsVisible = true;
        }

        private void OnFrameDistributionClicked(object sender, EventArgs e)
        {
            HideAllSections();
            FrameDistributionSection.IsVisible = true;
        }

        private void OnAccumulativeClicked(object sender, EventArgs e)
        {
            HideAllSections();
            AccumulativeSection.IsVisible = true;

            // Forzar recarga de paths
            LoadFramePaths();

            // Asegurar que el contenedor de imagen sea visible
            currentFrameImage.IsVisible = true;

            // Actualizar UI
            Device.BeginInvokeOnMainThread(() =>
            {
                timelineSlider.Maximum = _framePlayer.TotalFrames > 0 ? _framePlayer.TotalFrames - 1 : 0;
                lblTotalFrames.Text = _framePlayer.TotalFrames.ToString();
                _framePlayer.SetCurrentFrame(0);
            });
        }

        private void OnAngleComparisonClicked(object sender, EventArgs e)
        {
            HideAllSections();
            AngleComparisonSection.IsVisible = true;
        }

        private void OnTrendsClicked(object sender, EventArgs e)
        {
            HideAllSections();
            TrendsSection.IsVisible = true;
            fullAnglesListView.ItemsSource = AllAngles;
        }

        private void HideAllSections()
        {
            SummarySection.IsVisible = false;
            FrameDistributionSection.IsVisible = false;
            AccumulativeSection.IsVisible = false;
            AngleComparisonSection.IsVisible = false;
            TrendsSection.IsVisible = false;
        }

        private void OnExportClicked(object sender, EventArgs e)
        {
            DisplayAlert("Exportar", "Datos exportados correctamente", "OK");
        }

        private void OnRefreshClicked(object sender, EventArgs e)
        {
            _isDataLoaded = false;
            LoadSessionData();
        }

        private byte[] RenderChartToPng(Chart chart, int width, int height)
        {
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            chart.Draw(surface.Canvas, width, height);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        // ==================================================================
        // MÉTODOS MODIFICADOS PARA LA LÍNEA DE TIEMPO INTERACTIVA
        // ==================================================================

        // Método para pantalla completa
        private async void OnFullScreenClicked(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_sessionFramesDirectory) && Directory.Exists(_sessionFramesDirectory))
            {
                await Navigation.PushAsync(new FullScreenVideoPage(_sessionFramesDirectory));
            }
            else
            {
                await DisplayAlert("Error", "No se encontraron frames para mostrar", "OK");
            }
        }

        private async void OnPointerEntered(object sender, PointerEventArgs e)
        {
            if (sender is Frame frame)
            {
                await frame.ScaleTo(1.02, 100, Easing.CubicInOut);
                frame.BackgroundColor = Color.FromArgb("#f0f0f0").WithAlpha(0.5f); // <-- semi-transparente
            }
        }
        
        private async void OnPointerExited(object sender, PointerEventArgs e)
        {
            if (sender is Frame frame)
            {
                await frame.ScaleTo(1.0, 100, Easing.CubicInOut);
                frame.BackgroundColor = Colors.Transparent;
            }
        }
    }
}