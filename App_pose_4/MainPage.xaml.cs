using App_pose_4;
using CommunityToolkit.Maui.Camera;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microcharts;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using static App_pose_4.MainPage;

namespace App_pose_4
{

    public class WorkConfiguration
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public double ArmMin { get; set; }
        public double ArmMax { get; set; }
        public double LegMin { get; set; }
        public double LegMax { get; set; }
        public double BackMaxAngle { get; set; }
        public double ShoulderElevationMax { get; set; }
        public double TrunkFlexionMax { get; set; }
        public double WarningRatio { get; set; } = 0.8;
        public string WeightRange { get; set; } = "0-10kg";

        // Propiedad calculada para el ajuste de ángulos
        public int AngleAdjustment => WeightRange switch
        {
            "0-10kg" => 0,
            "11-17kg" => -10,
            "18-25kg" => -15,
            _ => 0
        };
    }
    public partial class MainPage : ContentPage
    {

        private string _lastProcessedVideoPath; // Almacena la ruta del último video procesado
        private InferenceSession _session;
        private readonly (int, int)[] POSE_PAIRS = new[]
        {
            (0, 1), (1, 3), (0, 2), (2, 4),        // Ojos y orejas
            (0, 5), (0, 6),                        // Cabeza a hombros
            (5, 7), (7, 9),                        // Brazo izquierdo
            (6, 8), (8, 10),                       // Brazo derecho
            (5, 6), (5, 11), (6, 12),              // Tronco
            (11, 12), (11, 13), (13, 15),          // Pierna izquierda
            (12, 14), (14, 16)                     // Pierna derecha
        };
        // Umbral de fatiga: 5 s × 30 FPS
        private const int ArmFatigueFrameThreshold = 5 * 30;
        private int _correctArmFrameCount = 0;

        private List<byte[]> _processedFrames = new();
        private CancellationTokenSource _processingCts;
        private bool _isProcessing;

        private ObservableCollection<ObservableCollection<AnglePart>> _anglesCollection = new();

        private List<Dictionary<string, double>> _angleData = new List<Dictionary<string, double>>();

        private string _lastProcessedDir; // Añadir con las otras variables privadas

        private readonly ICameraProvider? _cameraProvider;

        private List<WorkConfiguration> _workConfigs;
        private WorkConfiguration _currentConfig;

        private List<NormType> _normTypes;
        private List<WorkConfiguration> _currentWorkConfigs;

        private bool _isVideoProcessing = false;
        private bool _isVideoProcessed = false;

        // Cancelar
        private bool _isProcessingCancelled;
        private bool _isExtractingFrames;

        // Playback control
        private List<string> _processedFiles = new();
        private int _currentFrameIndex = 0;
        private CancellationTokenSource _playbackCts;
        private bool _isPlaying = false;
        private bool _isPaused = false;
        private string _currentFramesDir;

        
        public class NormType
        {
            public string Name { get; set; }
            public List<WorkConfiguration> WorkConfigs { get; set; }
        }

        public static class WorkConfigurations
        {
            public static List<NormType> GetConfigurations()
            {
                return new List<NormType>
        {
            new NormType
            {
                Name = "NOM-036",
                WorkConfigs = new List<WorkConfiguration>
                {
                    new WorkConfiguration
                    {
                        Name = "Levantamiento de cajas",
                        Description = "Carga de objetos desde posición recta",
                        ArmMin = 70,
                        ArmMax = 120,
                        LegMin = 90,
                        LegMax = 180,
                        BackMaxAngle = 20,
                        ShoulderElevationMax = double.MaxValue,
                        TrunkFlexionMax = double.MaxValue,
                        WeightRange = "0-10kg"
                    },
                    new WorkConfiguration
                    {
                        Name = "Carga sobre nivel del hombro",
                        Description = "Manipulación de objetos por encima de hombros",
                        ArmMin = 90,
                        ArmMax = 100,
                        LegMin = 90,
                        LegMax = 180,
                        BackMaxAngle = 20,
                        ShoulderElevationMax = 30,
                        TrunkFlexionMax = double.MaxValue,
                        WeightRange = "0-10kg"
                    },
                    new WorkConfiguration
                    {
                        Name = "Carga en superficies bajas",
                        Description = "Manipulación cerca del nivel del suelo",
                        ArmMin = 70,
                        ArmMax = 120,
                        LegMin = 80,
                        LegMax = 110,
                        BackMaxAngle = 20,
                        ShoulderElevationMax = double.MaxValue,
                        TrunkFlexionMax = 20,
                        WeightRange = "0-10kg"
                    }
                }
            },
            new NormType
            {
                Name = "REBA",
                WorkConfigs = new List<WorkConfiguration>
                {
                    new WorkConfiguration
                    {
                        Name = "Flexión tronco y brazos elevados",
                        Description = "Evaluación rápida de postura en tareas dinámicas",
                        ArmMin = 90,
                        ArmMax = 130,
                        LegMin = 90,
                        LegMax = 160,
                        BackMaxAngle = 20,
                        ShoulderElevationMax = 45,
                        TrunkFlexionMax = 20,
                        WeightRange = "0-10kg"
                    }
                }
            },
            new NormType
            {
                Name = "RULA",
                WorkConfigs = new List<WorkConfiguration>
                {
                    new WorkConfiguration
                    {
                        Name = "Trabajo de precisión",
                        Description = "Posturas estáticas con brazos extendidos",
                        ArmMin = 70,
                        ArmMax = 110,
                        LegMin = 90,
                        LegMax = 180,
                        BackMaxAngle = 10,
                        ShoulderElevationMax = 25,
                        TrunkFlexionMax = 10,
                        WeightRange = "0-10kg"
                    }
                }
            },
            new NormType
            {
                Name = "OWAS",
                WorkConfigs = new List<WorkConfiguration>
                {
                    new WorkConfiguration
                    {
                        Name = "Carga en cuclillas",
                        Description = "Espalda encorvada con piernas flexionadas",
                        ArmMin = 80,
                        ArmMax = 120,
                        LegMin = 50,
                        LegMax = 100,
                        BackMaxAngle = 40,
                        ShoulderElevationMax = 30,
                        TrunkFlexionMax = 40,
                        WeightRange = "0-10kg"
                    }
                }
            },
            new NormType
            {
                Name = "NIOSH",
                WorkConfigs = new List<WorkConfiguration>
                {
                    new WorkConfiguration
                    {
                        Name = "Levantamiento ideal",
                        Description = "Postura óptima para carga",
                        ArmMin = 70,
                        ArmMax = 120,
                        LegMin = 90,
                        LegMax = 150,
                        BackMaxAngle = 20,
                        ShoulderElevationMax = double.MaxValue,
                        TrunkFlexionMax = 20,
                        WeightRange = "0-10kg"
                    },
                    new WorkConfiguration
                    {
                        Name = "Carga lejana del cuerpo",
                        Description = "Distancia de carga reducida",
                        ArmMin = 110,
                        ArmMax = 150,
                        LegMin = 90,
                        LegMax = 180,
                        BackMaxAngle = 30,
                        ShoulderElevationMax = double.MaxValue,
                        TrunkFlexionMax = 30,
                        WeightRange = "0-10kg"
                    }
                }
            }
        };
            }
        }

        public MainPage(ICameraProvider cameraProvider)
        {
            InitializeComponent();
            LoadModel();
            AppData.Initialize();

            // Inicializar sistema de normas
            _normTypes = WorkConfigurations.GetConfigurations();
            normTypePicker.ItemsSource = _normTypes;

            // Configurar eventos para los pickers
            normTypePicker.SelectedIndexChanged += OnNormTypeChanged;
            workModePicker.SelectedIndexChanged += OnWorkModeChanged;

            // Seleccionar primera norma por defecto
            if (_normTypes.Count > 0)
            {
                normTypePicker.SelectedIndex = 0;

                // Activar el primer modo de trabajo automáticamente
                var firstNorm = _normTypes[0];
                _currentWorkConfigs = firstNorm.WorkConfigs;
                workModePicker.ItemsSource = _currentWorkConfigs;
                workModePicker.IsEnabled = true;

                if (_currentWorkConfigs.Count > 0)
                {
                    workModePicker.SelectedIndex = 0;
                    _currentConfig = _currentWorkConfigs[0];
                    statusLabel.Text = $"Modo: {_currentConfig.Name}";

                    // Actualizar UI de configuración
                    configDescriptionLabel.Text = _currentConfig.Description;
                    configDetailsLabel.Text =
                        $"Brazos: {_currentConfig.ArmMin}°-{_currentConfig.ArmMax}° | " +
                        $"Piernas: {_currentConfig.LegMin}°-{_currentConfig.LegMax}° | " +
                        $"Espalda: ≤{_currentConfig.BackMaxAngle}° | ";
                }

                UpdateStatusLabel();
            }
        }

        private void OnNormTypeChanged(object sender, EventArgs e)
        {
            if (normTypePicker.SelectedItem is null) return;

            var selectedNorm = normTypePicker.SelectedItem as NormType;
            if (selectedNorm != null && selectedNorm.WorkConfigs != null)
            {
                _currentWorkConfigs = selectedNorm.WorkConfigs;
                workModePicker.ItemsSource = _currentWorkConfigs;
                workModePicker.IsEnabled = true;

                if (_currentWorkConfigs.Count > 0)
                {
                    workModePicker.SelectedIndex = 0;
                    ChangeWorkConfiguration(_currentWorkConfigs[0]);
                }
            }
        }

        private void OnWorkModeChanged(object sender, EventArgs e)
        {
            if (workModePicker.SelectedItem is null) return;

            if (workModePicker.SelectedItem is WorkConfiguration selectedConfig)
            {
                ChangeWorkConfiguration(selectedConfig);
            }
        }

        private void ChangeWorkConfiguration(WorkConfiguration config)
        {
            if (config is null) return;

            _currentConfig = config;
            UpdateStatusLabel();

            // Actualizar UI solo si los controles existen
            if (statusLabel != null)
                statusLabel.Text = $"Modo: {config.Name}";

            if (configDescriptionLabel != null)
                configDescriptionLabel.Text = config.Description;

            if (configDetailsLabel != null)
            {
                configDetailsLabel.Text =
                    $"Brazos: {config.ArmMin}°-{config.ArmMax}° | " +
                    $"Piernas: {config.LegMin}°-{config.LegMax}° | " +
                    $"Espalda: ≤{config.BackMaxAngle}° | " +
                    $"Hombros: ≤{config.ShoulderElevationMax}°";
            }

            // Solo reprocesar si hay datos y la configuración cambió significativamente
            if (!string.IsNullOrEmpty(_lastProcessedDir) &&
                ConfigChangedSignificantly(_currentConfig, config))
            {
                _ = ProcessAllFrames(_lastProcessedDir);
            }
        }

        private bool ConfigChangedSignificantly(WorkConfiguration prev, WorkConfiguration current)
        {
            return prev.ArmMin != current.ArmMin ||
                   prev.ArmMax != current.ArmMax ||
                   prev.LegMin != current.LegMin ||
                   prev.LegMax != current.LegMax ||
                   prev.BackMaxAngle != current.BackMaxAngle ||
                   prev.WeightRange != current.WeightRange;
        }

        public class SkeletonResult
        {
            public byte[] SkeletonImage { get; set; }
            public List<SKPoint?> Keypoints { get; set; }
            public Dictionary<string, (double angle, string status, Color color)> AngleStatuses { get; set; }
        }

        public class AnglePart
        {
            public string Text { get; set; }
            public Color Color { get; set; }
            public FontAttributes FontWeight => Color == Colors.Red ? FontAttributes.Bold : FontAttributes.None;
        }

        private void LoadProcessedFiles(string framesDir)
        {
            var processedDir = Path.Combine(framesDir, "processed");
            if (!Directory.Exists(processedDir))
            {
                _processedFiles = new List<string>();
                return;
            }

            _processedFiles = Directory.GetFiles(processedDir, "*.png")
                                       .OrderBy(f => f)
                                       .ToList();

            _currentFrameIndex = 0;
            _currentFramesDir = framesDir;
        }
        
        private void ShowFrameAtIndex(int index)
        {
            if (_processedFiles == null || !_processedFiles.Any()) return;
            index = Math.Clamp(index, 0, _processedFiles.Count - 1);
            var file = _processedFiles[index];

            // Lee bytes inmediatamente (thread-safe)
            var bytes = File.ReadAllBytes(file);

            // ImageSource que crea un MemoryStream nuevo cada vez que se necesita
            var imgSource = ImageSource.FromStream(() => new MemoryStream(bytes));

            MainThread.BeginInvokeOnMainThread(() =>
            {
                skeletonOverlay.IsVisible = true;
                mediaElement.IsVisible = false;
                skeletonOverlay.Source = imgSource;
            });

            _currentFrameIndex = index;
        }

        private async Task PlayProcessedVideo(string framesDir, int fps = 30)
        {
            try
            {
                LoadProcessedFiles(framesDir);
                if (_processedFiles == null || !_processedFiles.Any()) return;

                // Cancela cualquier reproducción previa y crea token nuevo
                _playbackCts?.Cancel();
                _playbackCts = new CancellationTokenSource();
                var token = _playbackCts.Token;

                _isPlaying = true;
                _isPaused = false;

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    skeletonOverlay.IsVisible = true;
                    mediaElement.IsVisible = false;
                    // Ajustamos texto del botón si existe
                    if (btnPlayPause != null) btnPlayPause.Text = "⏸ Pausar";
                });

                int delayMs = (int)(1000.0 / Math.Max(1, fps));

                // Si por alguna razón estamos en el final, reiniciamos al inicio
                if (_currentFrameIndex >= _processedFiles.Count) _currentFrameIndex = 0;

                while (_currentFrameIndex < _processedFiles.Count && !token.IsCancellationRequested)
                {
                    // Si está en pausa, espera de a trozos hasta reanudar o cancelar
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
                    skeletonOverlay.IsVisible = false;
                    // restauramos texto del botón a estado inicial
                    if (btnPlayPause != null) btnPlayPause.Text = "▶ Reanudar";
                });
            }
        }

        private async void LoadModel()
        {
            try
            {
                // Paso 1: Copiar el modelo desde recursos a almacenamiento local
                var modelPath = Path.Combine(FileSystem.AppDataDirectory, "movenet_singlepose_lightning_4.onnx");

                if (!File.Exists(modelPath))
                {
                    using var stream = await FileSystem.OpenAppPackageFileAsync("movenet_singlepose_lightning_4.onnx");
                    using var destStream = File.Create(modelPath);
                    await stream.CopyToAsync(destStream);
                }

                // Paso 2: Configurar opciones de sesión
                var sessionOptions = new SessionOptions();

                // Forzar uso de CPU (compatible con todas las plataformas)
                sessionOptions.AppendExecutionProvider_CPU();
                sessionOptions.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;

                // Paso 3: Inicializar sesión
                _session = new InferenceSession(modelPath, sessionOptions);

                // Verificar entradas del modelo
                if (_session.InputMetadata.Count == 0)
                {
                    throw new InvalidOperationException("El modelo no tiene entradas definidas.");
                }

                Debug.WriteLine("✅ Modelo cargado correctamente");
                Debug.WriteLine($"Input Name: {_session.InputMetadata.Keys.First()}");
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", $"Error inicializando modelo: {ex.Message}", "OK");
                _session = null;
            }
        }

        private async void OnCaptureClicked(object sender, EventArgs e)
        {
            // Verificar si ya hay procesamiento en curso
            if (_isProcessing || _isExtractingFrames)
            {
                await DisplayAlert("Advertencia", "Ya hay un procesamiento en curso", "OK");
                return;
            }

            // Evitar procesamiento múltiple
            if (_isProcessing) return;
            _isProcessing = true;
            loadingIndicator.IsVisible = true;

            try
            {

                var video = await MediaPicker.CaptureVideoAsync(new MediaPickerOptions
                {
                    Title = "Graba un video de hasta 1 minuto"
                });

                if (video != null)
                {
                    await ProcessVideo(video);
                }
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", ex.Message, "OK");
            }
            finally
            {

                _isProcessing = false;
                loadingIndicator.IsVisible = false;
            }
        }

        private async Task ProcessVideo(FileResult video)
        {
            try
            {
                // 1. Resetear estado de cancelación
                _isProcessingCancelled = false;

                // 2. Establecer banderas de procesamiento
                _isProcessing = true;
                _isVideoProcessing = true;

                // 3. Actualizar UI
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    loadingIndicator.IsVisible = true;
                    processingProgressBar.IsVisible = true;
                    btnCancel.IsVisible = true;
                    statusLabel.Text = "Iniciando procesamiento...";
                    btnNewSession.IsVisible = false;
                });

                // 4. LIMPIAR DATOS ANTERIORES (nueva sesión)
                AppData.ClearCurrentSession();
                _anglesCollection.Clear();
                mediaElement.IsVisible = false;
                skeletonOverlay.IsVisible = false;


                // 5. Guardar ruta temporal del video
                string tempVideoPath = await SaveVideoToCache(video);
                _lastProcessedVideoPath = tempVideoPath;

                // 6. INICIAR NUEVA SESIÓN
                AppData.StartNewSession(_currentConfig, tempVideoPath);

                // 7. Manejar diferentes tipos de videos
                if (video.FileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                {
                    // Si ya es MP4, copiar directamente
                    tempVideoPath = Path.Combine(FileSystem.CacheDirectory, video.FileName);
                    using var stream = await video.OpenReadAsync();
                    using var fileStream = File.Create(tempVideoPath);
                    await stream.CopyToAsync(fileStream);
                }
                else
                {
                    // Para videos recién grabados
                    tempVideoPath = await SaveVideoToCache(video);
                }

                // 8. Extraer frames del video
                _isExtractingFrames = true;
                var framesDir = await ExtractVideoFrames(tempVideoPath);

                // Verificar si se canceló durante la extracción
                if (_isProcessingCancelled)
                {
                    Debug.WriteLine("Extracción de frames cancelada");
                    return;
                }

                if (Directory.GetFiles(framesDir, "*.png").Length == 0)
                {
                    await DisplayAlert("Error", "No se extrajeron frames del video", "OK");
                    return;
                }

                // 9. Procesar todos los frames
                _isExtractingFrames = false;
                await ProcessAllFrames(framesDir);

                // Verificar si se canceló durante el procesamiento
                if (_isProcessingCancelled)
                {
                    Debug.WriteLine("Procesamiento de frames cancelado");
                    return;
                }

                // 10. Reproducir resultado
                await PlayProcessedVideo(framesDir);

                // 11. Actualizar estado final
                _isVideoProcessed = true;
                _isVideoProcessing = false;

                // 12. Actualizar UI al completar
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    btnNewSession.IsVisible = true;
                    statusLabel.Text = $"Procesamiento completo: {_currentConfig.Name}";
                });
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("Procesamiento cancelado por el usuario");
                // No mostrar error, ya que fue cancelación intencional
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error procesando video: {ex}");
                await DisplayAlert("Error", $"Error procesando video: {ex.Message}", "OK");
            }
            finally
            {
                // 13. Limpiar estado de procesamiento
                _isProcessing = false;
                _isExtractingFrames = false;

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    loadingIndicator.IsVisible = false;
                    processingProgressBar.IsVisible = false;
                    btnCancel.IsVisible = false;

                    // Si no se completó, habilitar botones de nuevo
                    if (!_isVideoProcessed)
                    {
                        statusLabel.Text = "Procesamiento cancelado";
                    }
                });
            }
        }

        private async Task<string> SaveVideoToCache(FileResult video)
        {
            var tempFilePath = Path.Combine(FileSystem.CacheDirectory, "input_video.mp4");

            using (var sourceStream = await video.OpenReadAsync())
            using (var fileStream = File.Create(tempFilePath))
            {
                await sourceStream.CopyToAsync(fileStream);
            }

            return tempFilePath;
        }

        private async Task<string> ExtractVideoFrames(string videoPath)
        {
            // 1. Crear carpeta única para este video (usando timestamp + GUID)
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var sessionId = $"{timestamp}_{Guid.NewGuid().ToString("N").Substring(0, 4)}";
            var framesDir = Path.Combine(FileSystem.AppDataDirectory, "frames", sessionId);

            try
            {
                Directory.CreateDirectory(framesDir);
                Debug.WriteLine($"📁 Carpeta de frames creada: {framesDir}");

                // 2. Configurar FFmpeg
                var ffmpegPath = Path.Combine(AppContext.BaseDirectory, "FFmpeg", "ffmpeg.exe");

                // Validar que FFmpeg existe
                if (!File.Exists(ffmpegPath))
                {
                    throw new FileNotFoundException($"🚨 FFmpeg no encontrado en: {ffmpegPath}");
                }
                // 3. Parámetros para FFmpeg:
                // - -t 60: Limitar a 60 segundos (1 minuto)
                // - -vf fps=30: 30 frames por segundo
                // - -q:v 2: Calidad de imagen (2=alta, 31=baja)
                var arguments = $"-y -i \"{videoPath}\" -t 60 -vf fps=20 -q:v 2 \"{framesDir}/frame_%05d.png\"";

                var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = ffmpegPath,
                        Arguments = arguments,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true
                    },
                    EnableRaisingEvents = true
                };

                // 4. Capturar logs de FFmpeg
                var outputBuilder = new StringBuilder();
                process.ErrorDataReceived += (sender, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        Debug.WriteLine($"FFmpeg: {e.Data}");
                        outputBuilder.AppendLine(e.Data);
                    }
                };

                // 5. Ejecutar y esperar con posibilidad de cancelación
                Debug.WriteLine("🎬 Iniciando extracción de frames...");
                process.Start();
                process.BeginErrorReadLine();

                // Crear un token de cancelación vinculado al token global de procesamiento
                using (var ffmpegCts = new CancellationTokenSource())
                {
                    // Vincular la cancelación del proceso FFmpeg al token de cancelación global
                    _processingCts?.Token.Register(() => ffmpegCts.Cancel());

                    // Crear tarea de espera con posibilidad de cancelación
                    var processCompletion = process.WaitForExitAsync(ffmpegCts.Token);
                    var cancellationTask = Task.Delay(Timeout.Infinite, ffmpegCts.Token);

                    // Esperar a que termine el proceso o se cancele
                    await Task.WhenAny(processCompletion, cancellationTask);

                    // Si se solicitó cancelación
                    if (ffmpegCts.IsCancellationRequested)
                    {
                        // Intentar terminar el proceso amablemente
                        if (!process.HasExited)
                        {
                            try
                            {
                                process.Kill();
                                Debug.WriteLine("🔴 Proceso FFmpeg cancelado por el usuario");
                            }
                            catch (Exception ex)
                            {
                                Debug.WriteLine($"⚠️ Error al terminar FFmpeg: {ex.Message}");
                            }
                        }

                        // Lanzar excepción de cancelación
                        throw new OperationCanceledException("Extracción de frames cancelada");
                    }
                }

                // 6. Verificar resultados
                var frameFiles = Directory.GetFiles(framesDir, "*.png");
                if (frameFiles.Length == 0)
                {
                    throw new InvalidOperationException(
                        $"❌ No se generaron frames. Logs de FFmpeg:\n{outputBuilder.ToString()}"
                    );
                }

                Debug.WriteLine($"✅ {frameFiles.Length} frames extraídos en: {framesDir}");
                return framesDir;
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("🔴 Extracción de frames cancelada");
                // Limpiar en caso de cancelación
                if (Directory.Exists(framesDir))
                {
                    try
                    {
                        Directory.Delete(framesDir, recursive: true);
                        Debug.WriteLine($"🗑️ Directorio temporal eliminado: {framesDir}");
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"⚠️ Error al limpiar directorio: {ex.Message}");
                    }
                }
                throw; // Relanzar para manejo superior
            }
            catch (Exception ex)
            {
                // Limpiar en caso de error
                if (Directory.Exists(framesDir))
                {
                    Directory.Delete(framesDir, recursive: true);
                }

                Debug.WriteLine($"🔥 Error en ExtractVideoFrames: {ex}");
                throw; // Relanzar para manejo superior
            }
        }

        private async Task ProcessAllFrames(string framesDir)
        {
            try
            {
                // 1. Obtener lista de frames primero
                var frameFiles = Directory.GetFiles(framesDir, "*.png")
                                          .OrderBy(f => f)
                                          .ToList();

                // Guardar la sesión completa al finalizar
                AppData.SaveSession(AppData.CurrentSession);

                // 3. Limpiar solo la colección de UI
                _anglesCollection.Clear();
                var processedDir = Path.Combine(framesDir, "processed");
                Directory.CreateDirectory(processedDir);

                // 4. Generar miniatura para la sesión
                if (frameFiles.Count > 0 && !_isProcessingCancelled)
                {
                    var firstFrame = frameFiles.First();
                    var thumbnailPath = Path.Combine(framesDir, "thumbnail.jpg");
                    AppData.CurrentSession.ThumbnailPath = thumbnailPath;

                    using var bitmap = SKBitmap.Decode(firstFrame);
                    using var scaled = bitmap.Resize(new SKImageInfo(300, 300), SKFilterQuality.Medium);
                    using var image = SKImage.FromBitmap(scaled);
                    using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
                    using var stream = File.Create(thumbnailPath);
                    data.SaveTo(stream);

                    AppData.SaveSession(AppData.CurrentSession);
                }

                // Optimizar actualización de UI
                var uiUpdateInterval = Math.Max(1, frameFiles.Count / 10); // Actualizar 10 veces durante el procesamiento

                for (int i = 0; i < frameFiles.Count; i++)
                {
                    // VERIFICAR CANCELACIÓN - Punto crítico 1
                    if (_processingCts?.IsCancellationRequested ?? false || _isProcessingCancelled)
                    {
                        throw new OperationCanceledException();
                    }

                    var file = frameFiles[i];
                    var outputPath = Path.Combine(processedDir, $"processed_{Path.GetFileName(file)}");

                    using var bitmap = SKBitmap.Decode(File.ReadAllBytes(file));
                    var result = await ProcessFrame(bitmap);

                    // VERIFICAR CANCELACIÓN - Punto crítico 2
                    if (_isProcessingCancelled)
                    {
                        throw new OperationCanceledException();
                    }

                    var angleStatuses = result.AngleStatuses;
                    UpdateArmFatigue(angleStatuses);
                    File.WriteAllBytes(outputPath, result.SkeletonImage);
                    File.WriteAllText(Path.Combine(processedDir, ".keep"), string.Empty);

                    // Actualizar UI
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        var angleEntry = FormatAngleEntry(result.AngleStatuses, i);
                        _anglesCollection.Add(angleEntry);

                    });

                    AppData.AddFrameData(new FrameData
                    {
                        FrameNumber = i + 1,
                        AngleStatuses = result.AngleStatuses
                    });

                    // Actualizar progreso
                    var progress = (double)(i + 1) / frameFiles.Count;
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        processingProgressBar.Progress = progress;
                        statusLabel.Text = $"Procesando: {i + 1}/{frameFiles.Count} frames";
                    });

                    // Guardado intermedio solo si no está cancelado
                    if (i % 10 == 0 && !_isProcessingCancelled)
                    {
                        AppData.SaveSession(AppData.CurrentSession);
                        Debug.WriteLine($"💾 Guardado intermedio: frame {i}");
                    }

                    // Actualizar UI con menos frecuencia
                    if ((i % uiUpdateInterval == 0 || i == frameFiles.Count - 1) && !_isProcessingCancelled)
                    {
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            processingProgressBar.Progress = (double)(i + 1) / frameFiles.Count;
                        });
                    }
                }

                // Solo guardar si no fue cancelado
                if (!_isProcessingCancelled)
                {
                    _lastProcessedDir = framesDir; // Guardar para pantalla completa

                    // Al finalizar con éxito:
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        btnNewSession.IsVisible = true;
                        btnCancel.IsVisible = false;
                        statusLabel.Text = $"Modo: {_currentConfig.Name}";
                    });

                    // Guardar final
                    AppData.SaveSession(AppData.CurrentSession);
                    Debug.WriteLine("✅ Sesión guardada correctamente con todos los datos");
                }
            }
            catch (OperationCanceledException)
            {
                Debug.WriteLine("Procesamiento de frames cancelado por el usuario");

                // Restaurar UI
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    statusLabel.Text = "Procesamiento cancelado";
                    processingProgressBar.IsVisible = false;
                    loadingIndicator.IsVisible = false;
                    btnCancel.IsVisible = false;
                });

                // Limpiar recursos temporales
                try
                {
                    if (Directory.Exists(framesDir))
                    {
                        Directory.Delete(framesDir, recursive: true);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Error limpiando recursos: {ex.Message}");
                }

                // Resetear estado
                _isProcessing = false;
                _isProcessingCancelled = false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en ProcessAllFrames: {ex}");
                await DisplayAlert("Error", $"Error procesando frames: {ex.Message}", "OK");

                // Restaurar UI en caso de error
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    btnCancel.IsVisible = false;
                    loadingIndicator.IsVisible = false;
                    processingProgressBar.IsVisible = false;
                });

                // Resetear estado
                _isProcessing = false;
                _isProcessingCancelled = false;
            }
            finally
            {
                // Asegurarse de limpiar el estado de procesamiento
                if (_isProcessingCancelled)
                {
                    _isProcessing = false;
                    _isProcessingCancelled = false;
                }
            }
        }

        private async Task<SkeletonResult> ProcessFrame(SKBitmap frame)
        {
            return await Task.Run(() =>
            {
                if (_session == null)
                {
                    throw new InvalidOperationException("El modelo no está inicializado.");
                }

                var inputTensor = PreprocessImage(frame);

                // Obtener nombre de la entrada
                var inputName = _session.InputMetadata.Keys.First();

                // Crear entrada para el modelo
                var inputs = new List<NamedOnnxValue>
                    {
                        NamedOnnxValue.CreateFromTensor(inputName, inputTensor)
                    };

                // Ejecutar inferencia
                using var outputs = _session.Run(inputs);

                // Procesar salida (MoveNet Lightning: [1, 1, 17, 3])
                var keypoints = ProcessMoveNetOutput(outputs[0].AsTensor<float>(), frame.Width, frame.Height);

                // Calcular ángulos
                var angleStatuses = CalculateAngles(keypoints);

                return new SkeletonResult
                {
                    SkeletonImage = DrawSkeletonOverlay(frame, keypoints, angleStatuses),
                    Keypoints = keypoints,
                    AngleStatuses = angleStatuses
                };
            });
        }

        // Método para cancelar el procesamiento
        private void OnCancelClicked(object sender, EventArgs e)
        {
            try
            {
                if (_isProcessing || _isExtractingFrames)
                {
                    // 1. Cancelar procesamiento
                    _isProcessingCancelled = true;
                    _processingCts?.Cancel();

                    // 2. Resetear todas las banderas y estados
                    _isVideoProcessing = false;
                    _isVideoProcessed = false;
                    _isProcessing = false;
                    _isExtractingFrames = false;

                    // 3. Limpiar datos de sesión actual
                    AppData.ClearCurrentSession();
                    _anglesCollection.Clear();
                    _lastProcessedDir = null;
                    _lastProcessedVideoPath = null;
                    _correctArmFrameCount = 0;

                    // 4. Limpiar UI
                    MainThread.BeginInvokeOnMainThread(() =>
                    {
                        mediaElement.Source = null;
                        skeletonOverlay.Source = null;
                        skeletonOverlay.IsVisible = false;
                        processingProgressBar.Progress = 0;
                        processingProgressBar.IsVisible = false;
                        loadingIndicator.IsVisible = false;
                        btnCancel.IsVisible = false;
                        statusLabel.Text = "Procesamiento cancelado";


                        // 6. Mostrar botón de nueva sesión (opcional)
                        btnNewSession.IsVisible = true;
                    });

                    // 7. Resetear el token de cancelación
                    _processingCts?.Dispose();
                    _processingCts = new CancellationTokenSource();

                    Debug.WriteLine("Procesamiento cancelado y sesión reiniciada");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error al cancelar: {ex.Message}");
            }
            finally
            {
                // 8. Forzar recolección de basura
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        private List<SKPoint?> ProcessMoveNetOutput(Tensor<float> output, int originalWidth, int originalHeight)
        {
            var keypoints = new List<SKPoint?>();
            // Formato de salida: [1, 1, 17, 3] (batch, pose, keypoint, [y, x, score])
            for (int k = 0; k < 17; k++)
            {
                var y = output[0, 0, k, 0]; // Coordenada Y normalizada (0-1)
                var x = output[0, 0, k, 1]; // Coordenada X normalizada (0-1)
                var score = output[0, 0, k, 2]; // Confianza

                keypoints.Add(score > 0.3f
                    ? new SKPoint(x * originalWidth, y * originalHeight)
                    : null);
            }
            return keypoints;
        }

        private Dictionary<string, (double angle, string status, Color color)> CalculateAngles(List<SKPoint?> keypoints)
        {
            var angles = new Dictionary<string, (double, string, Color)>();

            // 1. Codos
            if (TryGetValidPoints(keypoints, 6, 8, 10, out var a, out var b, out var c))
            {
                var angle = CalculateAngle(a, b, c);
                var status = GetAngleStatus(angle, _currentConfig.ArmMin, _currentConfig.ArmMax);
                angles["Codo Derecho"] = (angle, status.status, status.color);
            }

            if (TryGetValidPoints(keypoints, 5, 7, 9, out a, out b, out c))
            {
                var angle = CalculateAngle(a, b, c);
                var status = GetAngleStatus(angle, _currentConfig.ArmMin, _currentConfig.ArmMax);
                angles["Codo Izquierdo"] = (angle, status.status, status.color);
            }

            // 2. Rodillas
            if (TryGetValidPoints(keypoints, 12, 14, 16, out a, out b, out c))
            {
                var angle = CalculateAngle(a, b, c);
                var status = GetAngleStatus(angle, _currentConfig.LegMin, _currentConfig.LegMax);
                angles["Rodilla Derecha"] = (angle, status.status, status.color);
            }

            if (TryGetValidPoints(keypoints, 11, 13, 15, out a, out b, out c))
            {
                var angle = CalculateAngle(a, b, c);
                var status = GetAngleStatus(angle, _currentConfig.LegMin, _currentConfig.LegMax);
                angles["Rodilla Izquierda"] = (angle, status.status, status.color);
            }

            // 3. Espalda - Postura vertical
            if (keypoints[11].HasValue && keypoints[5].HasValue)
            {
                var hipL = keypoints[11].Value;
                var shoulderL = keypoints[5].Value;
                var verticalRefL = new SKPoint(hipL.X, hipL.Y - 100); // Referencia vertical
                double angleL = CalculateAngle(shoulderL, hipL, verticalRefL);
                var statL = GetBackStatus(angleL);
                angles["Espalda Izquierda"] = (angleL, statL.status, statL.color);
            }

            if (keypoints[12].HasValue && keypoints[6].HasValue)
            {
                var hipR = keypoints[12].Value;
                var shoulderR = keypoints[6].Value;
                var verticalRefR = new SKPoint(hipR.X, hipR.Y - 100); // Referencia vertical
                double angleR = CalculateAngle(shoulderR, hipR, verticalRefR);
                var statR = GetBackStatus(angleR);
                angles["Espalda Derecha"] = (angleR, statR.status, statR.color);
            }

            // 4. Flexión del tronco (para carga en superficies bajas)
            if (keypoints[11].HasValue && keypoints[12].HasValue && keypoints[5].HasValue && keypoints[6].HasValue)
            {
                var hipCenter = new SKPoint(
                    (keypoints[11].Value.X + keypoints[12].Value.X) / 2,
                    (keypoints[11].Value.Y + keypoints[12].Value.Y) / 2
                );

                var shoulderCenter = new SKPoint(
                    (keypoints[5].Value.X + keypoints[6].Value.X) / 2,
                    (keypoints[5].Value.Y + keypoints[6].Value.Y) / 2
                );

                var verticalRef = new SKPoint(hipCenter.X, hipCenter.Y - 100);
                double trunkAngle = CalculateAngle(shoulderCenter, hipCenter, verticalRef);

                var status = trunkAngle > _currentConfig.TrunkFlexionMax
                    ? ("Incorrecto", Colors.Red)
                    : trunkAngle > _currentConfig.TrunkFlexionMax * 0.8
                        ? ("Advertencia", Colors.Orange)
                        : ("Correcto", Colors.Green);

                angles["Flexión Tronco"] = (trunkAngle, status.Item1, status.Item2);
            }

            // 5. Elevación de hombros (para trabajo sobre nivel hombros)
            if (keypoints[5].HasValue && keypoints[6].HasValue && keypoints[0].HasValue)
            {
                var leftShoulder = keypoints[5].Value;
                var rightShoulder = keypoints[6].Value;
                var head = keypoints[0].Value;

                var shoulderCenter = new SKPoint(
                    (leftShoulder.X + rightShoulder.X) / 2,
                    (leftShoulder.Y + rightShoulder.Y) / 2
                );

                // Calcular ángulo entre hombros y cabeza
                double elevationAngle = CalculateAngle(
                    new SKPoint(shoulderCenter.X, shoulderCenter.Y - 100), // Referencia vertical
                    shoulderCenter,
                    head
                );

                var status = elevationAngle > _currentConfig.ShoulderElevationMax
                    ? ("Incorrecto", Colors.Red)
                    : elevationAngle > _currentConfig.ShoulderElevationMax * 0.8
                        ? ("Advertencia", Colors.Orange)
                        : ("Correcto", Colors.Green);

                angles["Elevación Hombros"] = (elevationAngle, status.Item1, status.Item2);
            }

            return angles;
        }

        // Métodos auxiliares (añadir a la clase)
        private bool TryGetValidPoints(List<SKPoint?> keypoints, int i1, int i2, int i3,
                                      out SKPoint p1, out SKPoint p2, out SKPoint p3)
        {
            p1 = p2 = p3 = SKPoint.Empty;
            if (!keypoints[i1].HasValue || !keypoints[i2].HasValue || !keypoints[i3].HasValue)
                return false;

            p1 = keypoints[i1].Value;
            p2 = keypoints[i2].Value;
            p3 = keypoints[i3].Value;
            return true;
        }

        private double CalculateAngle(SKPoint a, SKPoint b, SKPoint c)
        {
            var ba = new SKPoint(a.X - b.X, a.Y - b.Y);
            var bc = new SKPoint(c.X - b.X, c.Y - b.Y);

            double dotProduct = (ba.X * bc.X) + (ba.Y * bc.Y);
            double magnitudeBA = Math.Sqrt(ba.X * ba.X + ba.Y * ba.Y);
            double magnitudeBC = Math.Sqrt(bc.X * bc.X + bc.Y * bc.Y);

            double angleRad = Math.Acos(dotProduct / (magnitudeBA * magnitudeBC));
            return angleRad * (180.0 / Math.PI); // Convertir a grados
        }

        private DenseTensor<int> PreprocessImage(SKBitmap bitmap)
        {
            const int targetSize = 192; // Tamaño requerido por MoveNet Lightning
            using var resized = bitmap.Resize(new SKImageInfo(targetSize, targetSize), SKFilterQuality.High);

            // Formato del tensor: [1, height, width, channels] (NHWC)
            var tensor = new DenseTensor<int>(new[] { 1, targetSize, targetSize, 3 });

            for (int y = 0; y < targetSize; y++)
            {
                for (int x = 0; x < targetSize; x++)
                {
                    var color = resized.GetPixel(x, y);
                    tensor[0, y, x, 0] = color.Red;    // Canal R
                    tensor[0, y, x, 1] = color.Green;  // Canal G
                    tensor[0, y, x, 2] = color.Blue;   // Canal B
                }
            }
            return tensor;
        }

        private byte[] DrawSkeletonOverlay(
            SKBitmap original,
            List<SKPoint?> keypoints,
            Dictionary<string, (double angle, string status, Color color)> angleStatuses)
        {
            using var surface = SKSurface.Create(new SKImageInfo(original.Width, original.Height));
            var canvas = surface.Canvas;

            // 1. Dibujar imagen original de fondo
            canvas.DrawBitmap(original, 0, 0);

            // 2. Mapeo de conexiones a partes del cuerpo con sus colores
            var limbColors = new Dictionary<(int, int), (string angleKey, Color defaultColor)>
            {
                // Cara (gris por defecto)
                [(0, 1)] = ("", Colors.Gray),
                [(1, 3)] = ("", Colors.Gray),
                [(0, 2)] = ("", Colors.Gray),
                [(2, 4)] = ("", Colors.Gray),

                // Brazos
                [(5, 7)] = ("Codo Izquierdo", Colors.Gray),
                [(7, 9)] = ("Codo Izquierdo", Colors.Gray),
                [(6, 8)] = ("Codo Derecho", Colors.Gray),
                [(8, 10)] = ("Codo Derecho", Colors.Gray),

                // Torso
                [(5, 6)] = ("", Colors.Gray),
                [(5, 11)] = ("", Colors.Gray),
                [(6, 12)] = ("", Colors.Gray),

                // Piernas
                [(11, 13)] = ("Rodilla Izquierda", Colors.Gray),
                [(13, 15)] = ("Rodilla Izquierda", Colors.Gray),
                [(12, 14)] = ("Rodilla Derecha", Colors.Gray),
                [(14, 16)] = ("Rodilla Derecha", Colors.Gray)
            };

            // 3. Dibujar conexiones óseas
            foreach (var (from, to) in POSE_PAIRS)
            {
                if (!limbColors.TryGetValue((from, to), out var limbInfo) ||
                    !keypoints[from].HasValue ||
                    !keypoints[to].HasValue)
                {
                    continue;
                }

                // Obtener color basado en ángulo
                var color = !string.IsNullOrEmpty(limbInfo.angleKey) &&
                            angleStatuses.TryGetValue(limbInfo.angleKey, out var status)
                            ? status.color
                            : limbInfo.defaultColor;

                using var paint = new SKPaint
                {
                    Color = color.ToSKColor().WithAlpha(0x90), // 90% opacidad
                    StrokeWidth = 6,
                    Style = SKPaintStyle.Stroke,
                    StrokeCap = SKStrokeCap.Round,
                    IsAntialias = true
                };

                canvas.DrawLine(keypoints[from].Value, keypoints[to].Value, paint);
            }
            // 4. Dibujar puntos de articulación
            using var jointPaint = new SKPaint
            {
                Color = SKColors.Blue.WithAlpha(0xB0), // Azul semi-transparente
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };

            foreach (var point in keypoints)
            {
                if (point.HasValue)
                {
                    canvas.DrawCircle(point.Value, 6, jointPaint);
                }
            }

            // 5. Línea de referencia postural
            if (keypoints[0].HasValue && keypoints[5].HasValue && keypoints[6].HasValue)
            {
                var cabeza = keypoints[0].Value;
                var referencia = new SKPoint(cabeza.X, cabeza.Y + 150);

                using var referencePaint = new SKPaint
                {
                    Color = SKColors.Lime.WithAlpha(0x60),
                    StrokeWidth = 3,
                    Style = SKPaintStyle.Stroke,
                    PathEffect = SKPathEffect.CreateDash(new[] { 10f, 5f }, 0)
                };

                canvas.DrawLine(cabeza, referencia, referencePaint);
            }

            // Dibujar vertical de referencia en cada cadera
            using var refPaint = new SKPaint
            {
                Color = SKColors.Lime.WithAlpha(0x60),
                StrokeWidth = 3,
                Style = SKPaintStyle.Stroke,
                PathEffect = SKPathEffect.CreateDash(new[] { 10f, 5f }, 0)
            };

            if (keypoints[11].HasValue)
            {
                var hL = keypoints[11].Value;
                // Antes: new SKPoint(hL.X, hL.Y + 150)
                var refUpL = new SKPoint(hL.X, hL.Y - 150);
                canvas.DrawLine(hL, refUpL, refPaint);
            }
            if (keypoints[12].HasValue)
            {
                var hR = keypoints[12].Value;
                // Antes: new SKPoint(hR.X, hR.Y + 150)
                var refUpR = new SKPoint(hR.X, hR.Y - 150);
                canvas.DrawLine(hR, refUpR, refPaint);
            }

            // 6. Convertir a PNG
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        private ObservableCollection<AnglePart> FormatAngleEntry(
    Dictionary<string, (double angle, string status, Color color)> angles,
    int frameNumber)
        {
            var parts = new ObservableCollection<AnglePart>
    {
        new AnglePart { Text = $"{frameNumber + 1:000} | ", Color = Colors.Black }
    };

            foreach (var angle in angles.OrderBy(a => a.Key))
            {
                parts.Add(new AnglePart
                {
                    Text = $"{angle.Key}: {angle.Value.angle:F1}°",
                    Color = angle.Value.color
                });

                if (angle.Key != angles.Last().Key)
                    parts.Add(new AnglePart { Text = " | ", Color = Colors.Black });
            }

            return parts;
        }

        private async void OnOpenVideoFolderClicked(object sender, EventArgs e)
        {
            var cacheDir = FileSystem.CacheDirectory;
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = cacheDir,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", $"No se pudo abrir: {ex.Message}", "OK");
            }
        }

        private void OnReplayClicked(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_lastProcessedDir))
            {
                _ = PlayProcessedVideo(_lastProcessedDir);
            }
        }

        private void OnPlayPauseClicked(object sender, EventArgs e)
        {
            // Si no hay carpeta de frames conocida, no hacemos nada
            if (string.IsNullOrEmpty(_lastProcessedDir)) return;

            // Si no estamos reproduciendo, arrancamos la reproducción.
            if (!_isPlaying)
            {
                // Cargamos la lista si cambió o está vacía
                if (_currentFramesDir != _lastProcessedDir || _processedFiles == null || !_processedFiles.Any())
                    LoadProcessedFiles(_lastProcessedDir);

                // Si ya estábamos al final, reiniciamos
                if (_currentFrameIndex >= _processedFiles.Count) _currentFrameIndex = 0;

                // Lanzamos reproducción (no await para mantener UI responsiva)
                _ = PlayProcessedVideo(_lastProcessedDir);

                // Ajusta texto del botón
                if (sender is Button btn) MainThread.BeginInvokeOnMainThread(() => btn.Text = "⏸ Pausar");
                return;
            }

            // Si ya se está reproduciendo, hacemos toggle pause/resume
            _isPaused = !_isPaused;

            if (sender is Button b)
            {
                var text = _isPaused ? "▶ Reanudar" : "⏸ Pausar";
                MainThread.BeginInvokeOnMainThread(() => b.Text = text);
            }
        }


        protected override void OnDisappearing()
        {
            _processingCts?.Cancel();
            base.OnDisappearing();
        }

        private async void OnShowGraphClicked(object sender, EventArgs e)
        {
            // Obtener el botón desde el sender
            var button = sender as Button;

            if (button != null)
            {
                button.IsEnabled = false;
            }

            try
            {
                // Verificar si hay datos en la sesión actual
                if (AppData.CurrentSession == null || AppData.CurrentSession.Frames.Count == 0)
                {
                    await DisplayAlert("Información", "Primero procesa un video para ver las gráficas", "OK");
                    return;
                }

                await Navigation.PushAsync(new Mostrargrafica());
            }
            finally
            {
                if (button != null)
                {
                    button.IsEnabled = true;
                }
            }
        }

        private async void OnSelectExistingVideoClicked(object sender, EventArgs e)
        {
            // Verificar si ya hay procesamiento en curso
            if (_isProcessing || _isExtractingFrames)
            {
                await DisplayAlert("Advertencia",
                    "Hay un procesamiento en curso. Cancélalo primero o espera a que termine.",
                    "OK");
                return;
            }


            if (_isProcessing) return;

            try
            {
                _isProcessing = true;
                loadingIndicator.IsVisible = true;

                var video = await MediaPicker.Default.PickVideoAsync();
                if (video != null)
                {
                    await ProcessVideo(video);
                }
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", $"No se pudo seleccionar el video: {ex.Message}", "OK");
            }
            finally
            {

                _isProcessing = false;
                loadingIndicator.IsVisible = false;
            }
        }

        private (string status, Color color) GetAngleStatus(
            double current,
            double min,
            double max,
            bool reverse = false)
        {
            // Usar la configuración actual para el ratio de advertencia
            double warningRatio = _currentConfig.WarningRatio;

            if (reverse)
            {
                double threshold = max * warningRatio;
                return current <= threshold
                    ? ("Correcto", Colors.Green)
                    : current <= max
                        ? ("Advertencia", Colors.Orange)
                        : ("Incorrecto", Colors.Red);
            }
            
            // Aplicar ajuste por peso solo a los valores máximos
            double adjustedMax = max + _currentConfig.AngleAdjustment;

            double thresholdMin = min + (max - min) * (1 - warningRatio);
            double thresholdMax = max - (max - min) * (1 - warningRatio);

            return current switch
            {
                _ when current < min || current > max => ("Incorrecto", Colors.Red),
                _ when current <= thresholdMin || current >= thresholdMax => ("Advertencia", Colors.Orange),
                _ => ("Correcto", Colors.Green)
            };
        }
        
        private (string status, Color color) GetBackStatus(double angle)
        {
            // Aplicar ajuste por peso
            double adjustedMax = _currentConfig.BackMaxAngle + _currentConfig.AngleAdjustment;

            return angle > _currentConfig.BackMaxAngle
                ? ("Incorrecto", Colors.Red)
                : angle > _currentConfig.BackMaxAngle * _currentConfig.WarningRatio
                    ? ("Advertencia", Colors.Orange)
                    : ("Correcto", Colors.Green);
        }

        private async void OnFullScreenClicked(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_lastProcessedDir))
            {
                await DisplayAlert("Error", "No hay video procesado", "OK");
                return;
            }
            await Navigation.PushAsync(new FullScreenVideoPage(_lastProcessedDir));
        }

        private async void OnCreateVideoClicked(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(_lastProcessedDir))
            {
                await DisplayAlert("Error", "Primero procesa un video", "OK");
                return;
            }

            var processedDir = Path.Combine(_lastProcessedDir, "processed");
            if (!Directory.Exists(processedDir))
            {
                await DisplayAlert("Error", "No hay frames procesados", "OK");
                return;
            }

            loadingIndicator.IsVisible = true;

            try
            {
                var outputVideoPath = Path.Combine(_lastProcessedDir, "posture_analysis.mp4");
                await CreateVideoFromFrames(processedDir, outputVideoPath);

                await DisplayAlert("Éxito", $"Video creado en:\n{outputVideoPath}", "OK");

                // Opcional: Abrir el video creado
                mediaElement.Source = outputVideoPath;
                mediaElement.IsVisible = true;
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", $"Error creando video: {ex.Message}", "OK");
            }
            finally
            {
                loadingIndicator.IsVisible = false;
            }
        }

        private void UpdateArmFatigue(Dictionary<string, (double angle, string status, Color color)> angles)
        {
            // Asegurarnos de que existen las claves
            if (!angles.ContainsKey("Codo Derecho") || !angles.ContainsKey("Codo Izquierdo"))
                return;

            var right = angles["Codo Derecho"];
            var left = angles["Codo Izquierdo"];

            // ¿Ambos en "Correcto"?
            if (right.status == "Correcto" && left.status == "Correcto")
            {
                _correctArmFrameCount++;
                if (_correctArmFrameCount >= ArmFatigueFrameThreshold)
                {
                    // Marcar fatiga: pasar a Advertencia (amarillo)
                    var fatigue = ("Advertencia", Colors.Orange);
                    angles["Codo Derecho"] = (right.angle, fatigue.Item1, fatigue.Item2);
                    angles["Codo Izquierdo"] = (left.angle, fatigue.Item1, fatigue.Item2);
                }
            }
            else
            {
                // Rompemos la cadena de postura correcta
                _correctArmFrameCount = 0;
            }
        }

        private async Task CreateVideoFromFrames(string framesDir, string outputPath)
        {
            var ffmpegPath = Path.Combine(AppContext.BaseDirectory, "FFmpeg", "ffmpeg.exe");
            if (!File.Exists(ffmpegPath))
                throw new FileNotFoundException("FFmpeg no encontrado");

            // Asumiendo que tus archivos procesados se llaman:
            //   processed_frame_00001.png, processed_frame_00002.png, ...
            var inputPattern = Path.Combine(framesDir, "processed_frame_%05d.png");

            // -framerate 30: fuerza a FFmpeg a tomar 30 imágenes por segundo
            // -i "{inputPattern}": patrón de entrada (imagen2 demuxer)
            // el resto igual que antes
            var arguments =
              $"-y -framerate 30 -i \"{inputPattern}\" -c:v libx264 -pix_fmt yuv420p \"{outputPath}\"";

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                }
            };

            var outputBuilder = new StringBuilder();
            process.ErrorDataReceived += (s, e) =>
            {
                if (!string.IsNullOrEmpty(e.Data))
                    outputBuilder.AppendLine(e.Data);
            };

            process.Start();
            process.BeginErrorReadLine();
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
                throw new Exception($"FFmpeg falló [{process.ExitCode}]:\n{outputBuilder}");
        }

        private bool isSidePanelVisible = false;
        
        private async void OnToggleSidePanelClicked(object sender, EventArgs e)
        {
            if (!isSidePanelVisible)
            {
                SidePanel.IsVisible = true;
                await SidePanel.TranslateTo(0, 0, 250, Easing.CubicOut);
                isSidePanelVisible = true;
            }
            else
            {
                await SidePanel.TranslateTo(-250, 0, 250, Easing.CubicIn);
                SidePanel.IsVisible = false;
                isSidePanelVisible = false;
            }
        }

        private async void OnShowHistoryClicked(object sender, EventArgs e)
        {
            await Navigation.PushAsync(new SessionHistoryPage());
        }

        private void OnWeightChanged(object sender, EventArgs e)
        {
            if (weightPicker.SelectedItem == null || _currentConfig == null) return;

            _currentConfig.WeightRange = weightPicker.SelectedItem.ToString();
            UpdateStatusLabel();

            // Actualizar UI
            UpdateConfigDisplay();

            // Reprocesar si hay datos existentes
            if (!string.IsNullOrEmpty(_lastProcessedDir))
            {
                _ = ProcessAllFrames(_lastProcessedDir);
            }
        }

        private void UpdateConfigDisplay()
        {
            if (_currentConfig == null) return;

            int adjustment = _currentConfig.AngleAdjustment;
            string adjustmentText = adjustment == 0 ? "" : $" (Ajuste: {adjustment}°)";

            configDetailsLabel.Text =
                $"Brazos: {_currentConfig.ArmMin}°-{_currentConfig.ArmMax + adjustment}° | " +
                $"Piernas: {_currentConfig.LegMin}°-{_currentConfig.LegMax + adjustment}° | " +
                $"Peso: {_currentConfig.WeightRange}{adjustmentText}";
        }

        //para mostrar pesos
        private void UpdateStatusLabel()
        {
            if (_currentConfig == null) return;

            string normName = normTypePicker.SelectedItem is NormType selectedNorm
                ? selectedNorm.Name
                : "Sin norma";

            string weightInfo = _currentConfig.WeightRange != "0-10kg"
                ? $" | Peso: {_currentConfig.WeightRange}"
                : "";

            statusLabel.Text = $"Modo: {_currentConfig.Name} ({normName}){weightInfo}";
        }

        private void OnNewSessionClicked(object sender, EventArgs e)
        {
            try
            {
                // 1. Cancelar cualquier procesamiento en curso
                _isProcessingCancelled = true;
                _processingCts?.Cancel();

                // 2. Resetear todas las banderas y estados
                _isVideoProcessing = false;
                _isVideoProcessed = false;
                _isProcessing = false;
                _isExtractingFrames = false;
                _isProcessingCancelled = false;

                // 3. Limpiar datos de sesión anterior
                AppData.ClearCurrentSession();
                _anglesCollection.Clear();
                _lastProcessedDir = null;
                _lastProcessedVideoPath = null;
                mediaElement.Source = null;
                _correctArmFrameCount = 0;

                // 4. Limpiar UI
                skeletonOverlay.IsVisible = false;
                processingProgressBar.Progress = 0;
                processingProgressBar.IsVisible = false;
                statusLabel.Text = "Listo para nueva sesión";
                loadingIndicator.IsVisible = false;
                btnCancel.IsVisible = false;

                // 5. Ocultar botón de nueva sesión
                btnNewSession.IsVisible = false;

                // 7. Resetear el token de cancelación
                _processingCts?.Dispose();
                _processingCts = new CancellationTokenSource();

            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error en nueva sesión: {ex.Message}");
            }
            finally
            {
                // 9. Forzar recolección de basura para liberar memoria
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        
        //sombreado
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