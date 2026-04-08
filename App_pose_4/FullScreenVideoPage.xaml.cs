using SkiaSharp;
using System.Timers;

namespace App_pose_4
{
    public partial class FullScreenVideoPage : ContentPage
    {
        private readonly System.Timers.Timer _frameTimer;
        private List<string> _framePaths;
        private int _currentFrameIndex;
        private bool _isPlaying = false;
        private int _totalFrames = 0;
        
        public string FramesDirectory { get; }
        public FullScreenVideoPage(string framesDirectory)
        {
            InitializeComponent();
            FramesDirectory = Path.Combine(framesDirectory, "processed");
            BindingContext = this;

            _frameTimer = new System.Timers.Timer(33); // 30 FPS
            _frameTimer.Elapsed += UpdateFrame;

            LoadFrames();
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            // Inicializar con el primer frame
            if (_framePaths.Count > 0)
            {
                _currentFrameIndex = 0;
                DisplayFrame();
                UpdateFrameCounter();
            }
        }

        protected override void OnDisappearing()
        {
            StopAnimation();
            base.OnDisappearing();
        }

        private void LoadFrames()
        {
            _framePaths = Directory.GetFiles(FramesDirectory, "*.png")
                                 .OrderBy(f => f)
                                 .ToList();
            _totalFrames = _framePaths.Count;
        }

        private void StartAnimation()
        {
            _isPlaying = true;
            _frameTimer.Start();
        }

        private void StopAnimation()
        {
            _isPlaying = false;
            _frameTimer.Stop();
        }

        private void UpdateFrame(object sender, ElapsedEventArgs e)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_currentFrameIndex >= _framePaths.Count - 1)
                {
                    StopAnimation();
                    btnPlayPause.Text = "▶";
                    return;
                }

                _currentFrameIndex++;
                DisplayFrame();
                UpdateFrameCounter();
            });
        }

        private void DisplayFrame()
        {
            frameImage.Source = ImageSource.FromFile(_framePaths[_currentFrameIndex]);
        }

        private void UpdateFrameCounter()
        {
            lblCurrentFrame.Text = $"{_currentFrameIndex + 1}/{_totalFrames}";
            progressBar.Progress = (double)(_currentFrameIndex + 1) / _totalFrames;
        }

        private void OnPlayPauseClicked(object sender, EventArgs e)
        {
            if (_isPlaying)
            {
                StopAnimation();
                btnPlayPause.Text = "▶";
            }
            else
            {
                // Si estamos al final, reiniciamos
                if (_currentFrameIndex >= _framePaths.Count - 1)
                {
                    _currentFrameIndex = 0;
                    DisplayFrame();
                    UpdateFrameCounter();
                }
                StartAnimation();
                btnPlayPause.Text = "⏸";
            }
        }

        private void OnRewindFramesClicked(object sender, EventArgs e)
        {
            // Retroceder 10 frames
            _currentFrameIndex = Math.Max(0, _currentFrameIndex - 10);
            DisplayFrame();
            UpdateFrameCounter();
        }

        private void OnFastForwardFramesClicked(object sender, EventArgs e)
        {
            // Adelantar 10 frames
            _currentFrameIndex = Math.Min(_framePaths.Count - 1, _currentFrameIndex + 10);
            DisplayFrame();
            UpdateFrameCounter();
        }

        private void OnCloseClicked(object sender, EventArgs e)
        {
            Navigation.PopAsync();
        }

        private void OnToggleFullScreenClicked(object sender, EventArgs e)
        {
            // Ya estamos en pantalla completa, así que salimos
            Navigation.PopAsync();
        }
    }
}