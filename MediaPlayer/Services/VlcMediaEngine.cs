using DunnaePlayer.Models;
using LibVLCSharp.Shared;
using VlcPlayer = LibVLCSharp.Shared.MediaPlayer;

namespace DunnaePlayer.Services;

/// <summary>LibVLCSharp implementation of <see cref="IMediaEngine"/>.</summary>
public sealed class VlcMediaEngine : IMediaEngine
{
    private readonly LibVLC _libVlc;
    private Media? _media;
    private bool _disposed;
    private int _lastSpu = -1;

    public VlcMediaEngine(string? libVlcDirectory, params string[] extraOptions)
    {
        if (libVlcDirectory is not null)
        {
            Environment.SetEnvironmentVariable("VLC_PLUGIN_PATH", Path.Combine(libVlcDirectory, "plugins"));
            Core.Initialize(libVlcDirectory);
        }
        else
        {
            Core.Initialize();
        }

        var options = new List<string>
        {
            "--no-video-title-show",
            "--no-snapshot-preview",
            "--no-sub-autodetect-file",
            "--quiet",
        };
        options.AddRange(extraOptions);

        _libVlc = new LibVLC(options.ToArray());
        try
        {
            Player = new VlcPlayer(_libVlc)
            {
                EnableKeyInput = false,
                EnableMouseInput = false,
            };
        }
        catch
        {
            _libVlc.Dispose();
            throw;
        }

        Player.Playing += (_, _) => Raise(Playing);
        Player.Paused += (_, _) => Raise(Paused);
        Player.EndReached += (_, _) => Raise(Ended);
        Player.EncounteredError += (_, _) => Raise(Failed);
        Player.Vout += (_, _) => Raise(TracksChanged);
        Player.ESAdded += (_, _) => Raise(TracksChanged);
    }

    public VlcPlayer Player { get; }

    public event EventHandler? Playing;
    public event EventHandler? Paused;
    public event EventHandler? Ended;
    public event EventHandler? Failed;
    public event EventHandler? TracksChanged;

    public PlaybackState State => _disposed ? PlaybackState.Idle : Player.State switch
    {
        VLCState.Opening or VLCState.Buffering => PlaybackState.Opening,
        VLCState.Playing => PlaybackState.Playing,
        VLCState.Paused => PlaybackState.Paused,
        VLCState.Stopped => PlaybackState.Stopped,
        VLCState.Ended => PlaybackState.Ended,
        VLCState.Error => PlaybackState.Error,
        _ => PlaybackState.Idle,
    };

    public long TimeMs => _disposed ? 0 : Math.Max(0, Player.Time);

    public long LengthMs => _disposed ? 0 : Math.Max(0, Player.Length);

    public void Open(MediaRequest request)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Player.Stop();
        _media?.Dispose();
        _media = null;
        _lastSpu = -1;

        var media = new Media(_libVlc, request.Path, FromType.FromPath);
        if (MediaFiles.IsAudio(request.Path)) media.AddOption(":no-video");
        if (request.StartMs > 0)
            media.AddOption(":start-time=" + (request.StartMs / 1000.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        if (request.StartPaused) media.AddOption(":start-paused");
        if (request.SubtitlePath is not null)
            media.AddSlave(MediaSlaveType.Subtitle, 4, ToUri(request.SubtitlePath));

        _media = media;
        if (!Player.Play(media)) throw new InvalidOperationException("재생을 시작할 수 없습니다.");
    }

    public void Resume()
    {
        if (_disposed) return;
        if (Player.State == VLCState.Paused) Player.SetPause(false);
        else Player.Play();
    }

    public void Pause()
    {
        if (!_disposed) Player.SetPause(true);
    }

    public void Stop()
    {
        if (!_disposed) Player.Stop();
    }

    public void Seek(long ms)
    {
        if (!_disposed) Player.Time = Math.Max(0, ms);
    }

    public void SetVolume(int volume, bool muted)
    {
        if (_disposed) return;
        Player.Volume = Math.Clamp(volume, 0, 100);
        Player.Mute = muted;
    }

    public void SetRate(double rate)
    {
        if (!_disposed) Player.SetRate((float)rate);
    }

    public void SetAspect(AspectMode mode, double viewWidth, double viewHeight)
    {
        if (_disposed) return;
        Player.Scale = 0;
        switch (mode)
        {
            case AspectMode.Wide:
                Player.CropGeometry = string.Empty;
                Player.AspectRatio = "16:9";
                break;
            case AspectMode.Standard:
                Player.CropGeometry = string.Empty;
                Player.AspectRatio = "4:3";
                break;
            case AspectMode.Fill when viewWidth >= 1 && viewHeight >= 1:
                // Crop to the view's shape so the picture covers the whole area without distortion.
                Player.AspectRatio = null;
                Player.CropGeometry = $"{(int)Math.Round(viewWidth)}:{(int)Math.Round(viewHeight)}";
                break;
            default:
                Player.CropGeometry = string.Empty;
                Player.AspectRatio = null;
                break;
        }
    }

    public bool AddSubtitle(string path)
    {
        if (_disposed) return false;
        _lastSpu = -1;
        return Player.AddSlave(MediaSlaveType.Subtitle, ToUri(path), true);
    }

    public void SetSubtitlesEnabled(bool enabled)
    {
        if (_disposed) return;
        var current = Player.Spu;
        if (!enabled)
        {
            if (current >= 0)
            {
                _lastSpu = current;
                Player.SetSpu(-1);
            }
            return;
        }

        if (current >= 0) return;
        var tracks = Player.SpuDescription.Where(t => t.Id >= 0).Select(t => t.Id).ToList();
        if (tracks.Count == 0) return;
        // Prefer the previously shown track, otherwise the most recently added one.
        Player.SetSpu(tracks.Contains(_lastSpu) ? _lastSpu : tracks[^1]);
    }

    public MediaMetadata ReadMetadata()
    {
        // Read from the playing media itself; parsing a second Media concurrently
        // while player events are hooked can crash LibVLC.
        var media = _media;
        if (_disposed || media is null) return new MediaMetadata(null, null, null, null, null);

        string? artwork = null;
        var art = media.Meta(MetadataType.ArtworkURL);
        if (!string.IsNullOrEmpty(art) && Uri.TryCreate(art, UriKind.Absolute, out var uri) && uri.IsFile && File.Exists(uri.LocalPath))
            artwork = uri.LocalPath;

        var tracks = media.Tracks;
        bool? hasVideo = tracks.Length == 0 ? null : tracks.Any(t => t.TrackType == TrackType.Video);
        return new MediaMetadata(
            media.Meta(MetadataType.Title),
            media.Meta(MetadataType.Artist),
            media.Meta(MetadataType.Album),
            artwork,
            hasVideo);
    }

    private static string ToUri(string path) => new Uri(Path.GetFullPath(path)).AbsoluteUri;

    private void Raise(EventHandler? handler)
    {
        if (_disposed) return;
        try { handler?.Invoke(this, EventArgs.Empty); }
        catch (Exception) { /* Never throw back into native LibVLC code. */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { Player.Stop(); } catch (Exception) { }
        Player.Dispose();
        _media?.Dispose();
        _media = null;
        _libVlc.Dispose();
    }
}
