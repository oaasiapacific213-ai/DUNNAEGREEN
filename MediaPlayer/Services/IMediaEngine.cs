using DunnaePlayer.Models;

namespace DunnaePlayer.Services;

public sealed record MediaRequest(string Path, string? SubtitlePath, long StartMs, bool StartPaused);

/// <summary>Playback backend. Events may be raised on background threads.</summary>
public interface IMediaEngine : IDisposable
{
    event EventHandler? Playing;
    event EventHandler? Paused;
    event EventHandler? Ended;
    event EventHandler? Failed;
    event EventHandler? TracksChanged;

    PlaybackState State { get; }
    long TimeMs { get; }
    long LengthMs { get; }

    void Open(MediaRequest request);
    void Resume();
    void Pause();
    void Stop();
    void Seek(long ms);
    void SetVolume(int volume, bool muted);
    void SetRate(double rate);
    void SetAspect(AspectMode mode, double viewWidth, double viewHeight);
    bool AddSubtitle(string path);
    void SetSubtitlesEnabled(bool enabled);
    /// <summary>Metadata of the media currently open, available once playback has started.</summary>
    MediaMetadata ReadMetadata();
}

public interface IDialogService
{
    IReadOnlyList<string> PickMediaFiles();
    string? PickFolder();
    string? PickSubtitle();
}

public interface IUiDispatcher
{
    void Post(Action action);
}
