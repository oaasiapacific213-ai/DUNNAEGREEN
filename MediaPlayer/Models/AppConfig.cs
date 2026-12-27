namespace DunnaePlayer.Models;

/// <summary>User preferences persisted to config.json.</summary>
public sealed class AppConfig
{
    public int Volume { get; set; } = 80;
    public bool Muted { get; set; }
    public double Speed { get; set; } = 1.0;
    public RepeatMode Repeat { get; set; } = RepeatMode.Off;
    public bool Shuffle { get; set; }
    public bool AlwaysOnTop { get; set; }
    public AspectMode Aspect { get; set; } = AspectMode.Default;
    public bool PlaylistVisible { get; set; } = true;
    public bool SubtitlesEnabled { get; set; } = true;
    public List<string> Playlist { get; set; } = new();
    public string? LastFile { get; set; }
    public long PositionMs { get; set; }
    public WindowPlacement Window { get; set; } = new();

    /// <summary>Clamp out-of-range values so a hand-edited file cannot break startup.</summary>
    public AppConfig Normalize()
    {
        Volume = Math.Clamp(Volume, 0, 100);
        Speed = SpeedOption.Nearest(Speed).Rate;
        if (!Enum.IsDefined(Repeat)) Repeat = RepeatMode.Off;
        if (!Enum.IsDefined(Aspect)) Aspect = AspectMode.Default;
        Playlist = (Playlist ?? new List<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        PositionMs = Math.Max(0, PositionMs);
        Window ??= new WindowPlacement();
        if (!double.IsFinite(Window.Width) || Window.Width < 400) Window.Width = 1280;
        if (!double.IsFinite(Window.Height) || Window.Height < 300) Window.Height = 760;
        return this;
    }
}

public sealed class WindowPlacement
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 1280;
    public double Height { get; set; } = 760;
    public bool Maximized { get; set; }
}
