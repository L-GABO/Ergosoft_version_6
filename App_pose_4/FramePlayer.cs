using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Timers;

public class FramePlayer : IDisposable
{
    public int TotalFrames { get; private set; }
    public int CurrentFrameIndex { get; private set; }
    public bool IsPlaying { get; private set; }

    private readonly System.Timers.Timer _frameTimer;
    private List<string> _framePaths;
    private readonly Dictionary<int, string> _frameCache = new Dictionary<int, string>();
    private string _framesDirectory;

    public event Action FrameChanged;
    public event Action PlayStateChanged;

    public FramePlayer()
    {
        _frameTimer = new System.Timers.Timer(33); // 30 FPS
        _frameTimer.Elapsed += UpdateFrame;
    }

    public void LoadFrames(string framesDirectory)
    {
        _framesDirectory = framesDirectory;
        _frameCache.Clear();

        // Cargar paths de los frames
        _framePaths = Directory.GetFiles(framesDirectory, "*.png")
                             .OrderBy(f => {
                                 var name = Path.GetFileNameWithoutExtension(f);
                                 var numStr = name.Replace("processed_frame_", "");
                                 return int.TryParse(numStr, out int num) ? num : 0;
                             })
                             .ToList();

        TotalFrames = _framePaths.Count;
    }

    public string GetFramePath(int index)
    {
        if (index < 0 || index >= TotalFrames)
            return null;

        // Usar caché para evitar múltiples lecturas de disco
        if (!_frameCache.TryGetValue(index, out var framePath))
        {
            framePath = _framePaths[index];
            _frameCache[index] = framePath;
        }

        return framePath;
    }

    public void SetCurrentFrame(int index)
    {
        if (TotalFrames == 0) return;

        CurrentFrameIndex = Math.Clamp(index, 0, TotalFrames - 1);
        FrameChanged?.Invoke();
    }

    public void Play()
    {
        if (TotalFrames == 0 || CurrentFrameIndex >= TotalFrames - 1)
            return;

        IsPlaying = true;
        _frameTimer.Start();
        PlayStateChanged?.Invoke();
    }

    public void Pause()
    {
        IsPlaying = false;
        _frameTimer.Stop();
        PlayStateChanged?.Invoke();
    }

    public void TogglePlayPause()
    {
        if (IsPlaying) Pause();
        else Play();
    }

    public void Seek(int deltaFrames)
    {
        SetCurrentFrame(CurrentFrameIndex + deltaFrames);
    }

    private void UpdateFrame(object sender, ElapsedEventArgs e)
    {
        if (CurrentFrameIndex < TotalFrames - 1)
        {
            SetCurrentFrame(CurrentFrameIndex + 1);
        }
        else
        {
            Pause();
        }
    }

    public void Dispose()
    {
        _frameTimer?.Stop();
        _frameTimer?.Dispose();
        _frameCache.Clear();
    }
}