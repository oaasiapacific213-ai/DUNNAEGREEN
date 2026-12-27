using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DunnaePlayer.Models;
using DunnaePlayer.Services;

namespace DunnaePlayer.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private const string AppTitle = "둔내 미디어 플레이어";

    private readonly IConfigService _configService;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly string _subtitleCache;
    private IMediaEngine? _engine;
    private bool _loading;
    private int _generation;
    private long _pendingRestoreMs;
    private bool _restoring;
    private double _viewWidth;
    private double _viewHeight;
    private bool _isSeeking;
    private int _artworkProbes;
    private PlaylistItem? _pendingStart;

    public MainViewModel(IConfigService configService, IDialogService dialogs, IUiDispatcher dispatcher, string? subtitleCache = null)
    {
        _configService = configService;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        _subtitleCache = subtitleCache ?? AppPaths.SubtitleCache;
        Config = _configService.Load();
        Playlist = new Playlist();
        ApplyConfig(Config);
    }

    public AppConfig Config { get; }
    public Playlist Playlist { get; }
    public ObservableCollection<PlaylistItem> PlaylistItems => Playlist.Items;
    public IReadOnlyList<SpeedOption> Speeds => SpeedOption.All;
    public IReadOnlyList<AspectOption> Aspects => AspectOption.All;

    [ObservableProperty] private string _windowTitle = AppTitle;
    [ObservableProperty] private string _statusMessage = "플레이어를 준비하는 중입니다...";
    [ObservableProperty] private bool _isEngineReady;
    [ObservableProperty] private string? _engineError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMedia), nameof(ShowEmptyState), nameof(ShowAudioCard))]
    private string? _currentPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAudioCard))]
    private bool _isAudioOnly;

    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private double _positionMs;
    [ObservableProperty] private double _durationMs;
    [ObservableProperty] private string _timeText = "0:00 / 0:00";

    [ObservableProperty] private int _volume = 80;
    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private SpeedOption _selectedSpeed = SpeedOption.Nearest(1.0);
    [ObservableProperty] private AspectOption _selectedAspect = AspectOption.For(AspectMode.Default);

    [ObservableProperty] private bool _isShuffle;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RepeatLabel), nameof(IsRepeatOn))]
    private RepeatMode _repeatMode;

    [ObservableProperty] private bool _isPlaylistVisible = true;
    [ObservableProperty] private bool _isAlwaysOnTop;
    [ObservableProperty] private bool _isFullscreen;
    [ObservableProperty] private bool _areControlsVisible = true;
    [ObservableProperty] private bool _subtitlesEnabled = true;
    [ObservableProperty] private string? _subtitlePath;

    [ObservableProperty] private string _trackTitle = string.Empty;
    [ObservableProperty] private string _trackDetails = string.Empty;
    [ObservableProperty] private string? _artworkPath;

    public bool HasMedia => CurrentPath is not null;
    public bool ShowEmptyState => !HasMedia;
    public bool ShowAudioCard => HasMedia && IsAudioOnly;
    public bool IsRepeatOn => RepeatMode != RepeatMode.Off;

    public string RepeatLabel => RepeatMode switch
    {
        RepeatMode.One => "한 곡 반복",
        RepeatMode.All => "전체 반복",
        _ => "반복 끔",
    };

    // ---------------------------------------------------------------- lifecycle

    public void AttachEngine(IMediaEngine engine)
    {
        _engine = engine;
        engine.Playing += (_, _) => Post(OnEnginePlaying);
        engine.Paused += (_, _) => Post(OnEnginePaused);
        engine.Ended += (_, _) => Post(OnEngineEnded);
        engine.Failed += (_, _) => Post(OnEngineFailed);
        engine.TracksChanged += (_, _) => Post(OnTracksChanged);
        IsEngineReady = true;
        EngineError = null;
        StatusMessage = "파일을 열거나 이 창으로 끌어다 놓으세요.";
        Guard(() => engine.SetVolume(Volume, IsMuted));
    }

    public void ReportEngineFailure(Exception error)
    {
        IsEngineReady = false;
        EngineError = "미디어 엔진(LibVLC)을 초기화하지 못했습니다.\n" + error.Message;
        StatusMessage = "미디어 엔진을 초기화하지 못했습니다.";
    }

    /// <summary>Restore the previous session paused at the saved position.</summary>
    public void RestoreSession()
    {
        if (_engine is null || HasMedia) return;
        if (_pendingStart is { } pending)
        {
            _pendingStart = null;
            if (Playlist.Items.Contains(pending))
            {
                PlayItem(pending);
                return;
            }
        }
        if (Playlist.Current is null) return;
        var resume = string.Equals(Playlist.Current.Path, Config.LastFile, StringComparison.OrdinalIgnoreCase)
            ? Config.PositionMs
            : 0;
        PlayItem(Playlist.Current, resume, startPaused: true);
        if (HasMedia) StatusMessage = "이전 재생 위치와 설정을 복원했습니다.";
    }

    private void ApplyConfig(AppConfig config)
    {
        _loading = true;
        Volume = config.Volume;
        IsMuted = config.Muted;
        SelectedSpeed = SpeedOption.Nearest(config.Speed);
        SelectedAspect = AspectOption.For(config.Aspect);
        RepeatMode = config.Repeat;
        IsPlaylistVisible = config.PlaylistVisible;
        IsAlwaysOnTop = config.AlwaysOnTop;
        SubtitlesEnabled = config.SubtitlesEnabled;

        var existing = config.Playlist.Select(MediaFiles.TryNormalize).Where(MediaFiles.Exists).Cast<string>();
        Playlist.Add(existing);
        var last = MediaFiles.TryNormalize(config.LastFile);
        Playlist.SetCurrent((last is null ? null : Playlist.Find(last)) ?? Playlist.Items.FirstOrDefault());
        IsShuffle = config.Shuffle;
        Playlist.Shuffle = config.Shuffle;
        Playlist.Repeat = config.Repeat;
        _loading = false;
    }

    public void SaveConfig()
    {
        Config.Volume = Volume;
        Config.Muted = IsMuted;
        Config.Speed = SelectedSpeed.Rate;
        Config.Aspect = SelectedAspect.Mode;
        Config.Repeat = RepeatMode;
        Config.Shuffle = IsShuffle;
        Config.PlaylistVisible = IsPlaylistVisible;
        Config.AlwaysOnTop = IsAlwaysOnTop;
        Config.SubtitlesEnabled = SubtitlesEnabled;
        Config.Playlist = Playlist.Items.Select(i => i.Path).ToList();

        if (CurrentPath is not null)
        {
            Config.LastFile = CurrentPath;
            Config.PositionMs = _restoring ? _pendingRestoreMs : (long)PositionMs;
        }
        else if (_engine is not null)
        {
            Config.LastFile = Playlist.Current?.Path;
            Config.PositionMs = 0;
        }
        _configService.Save(Config);
    }

    // ---------------------------------------------------------------- files

    [RelayCommand]
    private void OpenFile()
    {
        var files = _dialogs.PickMediaFiles();
        if (files.Count > 0) AddFiles(files, playNow: true, allowUnknown: true);
    }

    [RelayCommand]
    private void OpenFolder()
    {
        var folder = _dialogs.PickFolder();
        if (folder is null) return;
        var files = MediaFiles.ScanFolder(folder);
        if (files.Count == 0)
        {
            StatusMessage = "이 폴더에서 재생할 수 있는 미디어 파일을 찾지 못했습니다.";
            return;
        }
        ClearPlaylist();
        AddFiles(files, playNow: true);
    }

    public void DropFiles(IEnumerable<string> paths)
    {
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list.Count == 0) return;

        if (list.Count == 1 && MediaFiles.IsSubtitle(list[0]))
        {
            LoadSubtitle(list[0]);
            return;
        }

        // Dropped files are appended; they start playing only when nothing is playing.
        AddFiles(list, playNow: !IsPlaying);
    }

    public void AddFiles(IEnumerable<string> paths, bool playNow, bool allowUnknown = false)
    {
        var files = MediaFiles.Collect(paths, allowUnknown);
        if (files.Count == 0)
        {
            StatusMessage = "추가할 수 있는 미디어 파일이 없습니다. 지원하는 형식인지 확인하세요.";
            return;
        }

        var added = Playlist.Add(files);
        if (playNow)
        {
            var first = Playlist.Find(files[0]);
            if (first is not null) PlayItem(first);
        }
        else
        {
            StatusMessage = added.Count > 0
                ? $"{added.Count}개 파일을 재생목록에 추가했습니다."
                : "이미 재생목록에 있는 파일입니다.";
        }
    }

    // ---------------------------------------------------------------- playback

    [RelayCommand]
    private void PlayPlaylistItem(PlaylistItem? item)
    {
        if (item is not null) PlayItem(item);
    }

    public void PlayItem(PlaylistItem item, long startMs = 0, bool startPaused = false)
    {
        if (_engine is null)
        {
            if (EngineError is null) _pendingStart = item;
            StatusMessage = EngineError is null ? "미디어 엔진을 준비하는 중입니다." : "미디어 엔진을 사용할 수 없습니다.";
            return;
        }

        var problem = MediaFiles.Validate(item.Path);
        if (problem is not null)
        {
            StatusMessage = problem;
            if (!MediaFiles.Exists(item.Path))
            {
                var wasCurrent = ReferenceEquals(Playlist.Current, item);
                var successor = Playlist.Remove(item);
                if (wasCurrent)
                {
                    ResetPlayback();
                    Playlist.SetCurrent(successor);
                }
            }
            return;
        }

        _generation++;
        Playlist.SetCurrent(item);

        var isAudio = MediaFiles.IsAudio(item.Path);
        var sidecar = isAudio ? null : SubtitleService.FindSidecar(item.Path);
        var prepared = sidecar is null ? null : SubtitleService.PrepareForPlayback(sidecar, _subtitleCache);

        _restoring = startPaused || startMs > 0;
        _pendingRestoreMs = startMs;

        try
        {
            _engine.Open(new MediaRequest(item.Path, prepared, startMs, startPaused));
        }
        catch (Exception ex)
        {
            ResetPlayback();
            StatusMessage = $"재생할 수 없습니다: {item.Name} ({ex.Message})";
            return;
        }

        CurrentPath = item.Path;
        IsAudioOnly = isAudio;
        SubtitlePath = sidecar;
        IsPlaying = !startPaused;
        WindowTitle = $"{item.Name} - {AppTitle}";
        TrackTitle = Path.GetFileNameWithoutExtension(item.Path);
        TrackDetails = string.Empty;
        ArtworkPath = null;
        _artworkProbes = 15;
        DurationMs = 0;
        UpdateTimeline(startMs, 0);
        StatusMessage = sidecar is null ? item.Name : $"{item.Name}  ·  자막: {Path.GetFileName(sidecar)}";

        ApplyPlaybackSettings();
        RefreshMetadata();
    }

    private void RefreshMetadata()
    {
        if (_engine is null || CurrentPath is not { } path) return;
        MediaMetadata meta;
        try { meta = _engine.ReadMetadata(); }
        catch (Exception) { return; }

        if (!string.IsNullOrWhiteSpace(meta.Title) && !meta.Title.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))
            TrackTitle = meta.Title;
        TrackDetails = string.Join(" · ", new[] { meta.Artist, meta.Album }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!IsAudioOnly && meta.HasVideo == false) IsAudioOnly = true;
        if (IsAudioOnly) ArtworkPath = meta.ArtworkPath ?? ArtworkPath ?? FindFolderArt(path);
    }

    private static string? FindFolderArt(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (directory is null) return null;
        foreach (var name in new[] { "cover.jpg", "cover.png", "folder.jpg", "folder.png", "front.jpg" })
        {
            var candidate = Path.Combine(directory, name);
            if (MediaFiles.Exists(candidate)) return candidate;
        }
        return null;
    }

    [RelayCommand]
    private void TogglePlay()
    {
        if (_engine is null) return;
        if (CurrentPath is null)
        {
            var item = Playlist.Current ?? Playlist.Items.FirstOrDefault();
            if (item is null) OpenFile();
            else PlayItem(item);
            return;
        }

        switch (_engine.State)
        {
            case PlaybackState.Playing:
            case PlaybackState.Opening:
                Guard(_engine.Pause);
                IsPlaying = false;
                break;
            case PlaybackState.Paused:
                if (_restoring) Tick();
                Guard(_engine.Resume);
                IsPlaying = true;
                break;
            default:
                if (Playlist.Current is { } current) PlayItem(current);
                break;
        }
    }

    [RelayCommand]
    private void Stop()
    {
        if (_engine is null) return;
        Guard(_engine.Stop);
        _restoring = false;
        IsPlaying = false;
        UpdateTimeline(0, DurationMs);
        if (HasMedia) StatusMessage = "정지됨";
    }

    [RelayCommand]
    private void Next()
    {
        var next = Playlist.Next(automatic: false);
        if (next is null) StatusMessage = "다음 파일이 없습니다.";
        else PlayItem(next);
    }

    [RelayCommand]
    private void Previous()
    {
        var previous = Playlist.Previous();
        if (previous is not null) PlayItem(previous);
    }

    [RelayCommand]
    private void SeekBy(string? seconds)
    {
        if (int.TryParse(seconds, out var value)) SeekRelative(value * 1000L);
    }

    public void SeekRelative(long deltaMs)
    {
        if (_engine is null || !HasMedia) return;
        var baseTime = _isSeeking ? (long)PositionMs : _engine.TimeMs;
        SeekTo(baseTime + deltaMs);
    }

    public void SeekTo(double ms)
    {
        if (_engine is null || !HasMedia) return;
        var length = _engine.LengthMs;
        if (length <= 0) return;
        var target = (long)Math.Clamp(ms, 0, Math.Max(0, length - 100));
        _restoring = false;
        Guard(() => _engine.Seek(target));
        UpdateTimeline(target, length);
    }

    public void BeginSeek() => _isSeeking = true;

    public void EndSeek() => _isSeeking = false;

    /// <summary>Called periodically by the view to refresh the timeline.</summary>
    public void Tick()
    {
        if (_engine is null || !HasMedia || _isSeeking) return;
        var state = _engine.State;
        if (state is not (PlaybackState.Playing or PlaybackState.Paused or PlaybackState.Opening)) return;

        // Embedded artwork can show up a little after playback starts.
        if (IsAudioOnly && _artworkProbes > 0)
        {
            _artworkProbes--;
            if (_artworkProbes % 5 == 0) RefreshMetadata();
        }

        var length = _engine.LengthMs;
        var time = _engine.TimeMs;
        if (_restoring)
        {
            if (length > 0 && state is PlaybackState.Playing or PlaybackState.Paused)
            {
                var target = Math.Min(_pendingRestoreMs, Math.Max(0, length - 500));
                if (target > 0 && Math.Abs(time - target) > 1000)
                {
                    Guard(() => _engine.Seek(target));
                    time = target;
                }
                _restoring = false;
            }
            else
            {
                time = _pendingRestoreMs;
            }
        }
        UpdateTimeline(time, length);
    }

    private void UpdateTimeline(double position, double duration)
    {
        DurationMs = Math.Max(0, duration);
        PositionMs = DurationMs > 0 ? Math.Clamp(position, 0, DurationMs) : Math.Max(0, position);
        TimeText = $"{MediaFiles.FormatTime((long)PositionMs)} / {MediaFiles.FormatTime((long)DurationMs)}";
    }

    private void ResetPlayback()
    {
        _generation++;
        if (_engine is not null) Guard(_engine.Stop);
        _restoring = false;
        CurrentPath = null;
        IsPlaying = false;
        IsAudioOnly = false;
        SubtitlePath = null;
        ArtworkPath = null;
        WindowTitle = AppTitle;
        UpdateTimeline(0, 0);
    }

    // ---------------------------------------------------------------- engine events

    private void Post(Action action)
    {
        var generation = Volatile.Read(ref _generation);
        _dispatcher.Post(() =>
        {
            if (generation == _generation && _engine is not null) action();
        });
    }

    private void OnEnginePlaying()
    {
        if (!HasMedia) return;
        IsPlaying = _engine!.State != PlaybackState.Paused;
        RefreshMetadata();
        ApplyPlaybackSettings();
        Tick();
    }

    private void OnEnginePaused()
    {
        if (!HasMedia) return;
        IsPlaying = false;
        RefreshMetadata();
        ApplyPlaybackSettings();
        Tick();
    }

    private void OnTracksChanged()
    {
        if (!HasMedia) return;
        RefreshMetadata();
        ApplyAspect();
        ApplySubtitles();
    }

    private void OnEngineEnded()
    {
        if (!HasMedia || _engine!.State != PlaybackState.Ended) return;

        // A file that ends without ever reporting a duration could not be decoded.
        if (DurationMs <= 0 && _engine.LengthMs <= 0)
        {
            OnEngineFailed();
            return;
        }

        var next = Playlist.Next(automatic: true);
        if (next is null)
        {
            Stop();
            StatusMessage = "재생이 끝났습니다.";
            return;
        }
        PlayItem(next);
    }

    private void OnEngineFailed()
    {
        if (CurrentPath is null) return;
        var name = Path.GetFileName(CurrentPath);
        Guard(_engine!.Stop);
        IsPlaying = false;
        _restoring = false;
        UpdateTimeline(0, 0);
        StatusMessage = $"재생할 수 없습니다: {name} (지원하지 않는 형식이거나 손상된 파일입니다)";
    }

    private void ApplyPlaybackSettings()
    {
        if (_engine is null) return;
        Guard(() =>
        {
            _engine.SetVolume(Volume, IsMuted);
            _engine.SetRate(SelectedSpeed.Rate);
        });
        ApplyAspect();
        ApplySubtitles();
    }

    // ---------------------------------------------------------------- volume & speed

    partial void OnVolumeChanged(int value)
    {
        if (_loading) return;
        if (value is < 0 or > 100)
        {
            Volume = Math.Clamp(value, 0, 100);
            return;
        }
        if (IsMuted && value > 0) IsMuted = false;
        else ApplyVolume();
    }

    partial void OnIsMutedChanged(bool value)
    {
        if (!_loading) ApplyVolume();
    }

    private void ApplyVolume()
    {
        if (_engine is not null) Guard(() => _engine.SetVolume(Volume, IsMuted));
    }

    public void AdjustVolume(int delta) => Volume = Math.Clamp(Volume + delta, 0, 100);

    [RelayCommand]
    private void ToggleMute() => IsMuted = !IsMuted;

    partial void OnSelectedSpeedChanged(SpeedOption value)
    {
        if (!_loading && _engine is not null && value is not null) Guard(() => _engine.SetRate(value.Rate));
    }

    // ---------------------------------------------------------------- display

    partial void OnSelectedAspectChanged(AspectOption value)
    {
        if (!_loading) ApplyAspect();
    }

    public void SetViewSize(double width, double height)
    {
        _viewWidth = width;
        _viewHeight = height;
        if (SelectedAspect.Mode == AspectMode.Fill) ApplyAspect();
    }

    private void ApplyAspect()
    {
        if (_engine is null || !HasMedia || IsAudioOnly) return;
        Guard(() => _engine.SetAspect(SelectedAspect.Mode, _viewWidth, _viewHeight));
    }

    [RelayCommand]
    private void ToggleFullscreen() => IsFullscreen = !IsFullscreen;

    partial void OnIsFullscreenChanged(bool value) => AreControlsVisible = true;

    [RelayCommand]
    private void ToggleAlwaysOnTop() => IsAlwaysOnTop = !IsAlwaysOnTop;

    [RelayCommand]
    private void TogglePlaylist() => IsPlaylistVisible = !IsPlaylistVisible;

    // ---------------------------------------------------------------- subtitles

    [RelayCommand]
    private void OpenSubtitle()
    {
        if (!HasMedia)
        {
            StatusMessage = "먼저 동영상을 재생하세요.";
            return;
        }
        var path = _dialogs.PickSubtitle();
        if (path is not null) LoadSubtitle(path);
    }

    public void LoadSubtitle(string path)
    {
        if (_engine is null || !HasMedia)
        {
            StatusMessage = "먼저 동영상을 재생하세요.";
            return;
        }
        if (IsAudioOnly)
        {
            StatusMessage = "오디오 파일에는 자막을 표시할 수 없습니다.";
            return;
        }
        var full = MediaFiles.TryNormalize(path);
        if (full is null || !MediaFiles.Exists(full) || !MediaFiles.IsSubtitle(full))
        {
            StatusMessage = "자막 파일을 열 수 없습니다. (SRT, ASS, SMI 지원)";
            return;
        }

        var prepared = SubtitleService.PrepareForPlayback(full, _subtitleCache);
        var ok = false;
        Guard(() => ok = _engine.AddSubtitle(prepared));
        if (!ok)
        {
            StatusMessage = $"자막을 불러오지 못했습니다: {Path.GetFileName(full)}";
            return;
        }
        SubtitlePath = full;
        SubtitlesEnabled = true;
        ApplySubtitles();
        StatusMessage = $"자막 적용: {Path.GetFileName(full)}";
    }

    [RelayCommand]
    private void ToggleSubtitles()
    {
        SubtitlesEnabled = !SubtitlesEnabled;
        StatusMessage = SubtitlesEnabled ? "자막 켜짐" : "자막 꺼짐";
    }

    partial void OnSubtitlesEnabledChanged(bool value)
    {
        if (!_loading) ApplySubtitles();
    }

    private void ApplySubtitles()
    {
        if (_engine is null || !HasMedia || IsAudioOnly) return;
        Guard(() => _engine.SetSubtitlesEnabled(SubtitlesEnabled));
    }

    // ---------------------------------------------------------------- playlist

    [RelayCommand]
    private void RemoveItem(PlaylistItem? item)
    {
        item ??= Playlist.Current;
        if (item is null) return;
        var wasCurrent = ReferenceEquals(item, Playlist.Current);
        var wasPlaying = IsPlaying;
        var successor = Playlist.Remove(item);
        if (!wasCurrent) return;

        ResetPlayback();
        if (successor is not null)
        {
            if (wasPlaying) PlayItem(successor);
            else Playlist.SetCurrent(successor);
        }
    }

    [RelayCommand]
    private void ClearPlaylist()
    {
        ResetPlayback();
        Playlist.Clear();
        StatusMessage = "재생목록을 비웠습니다.";
    }

    [RelayCommand]
    private void ToggleShuffle() => IsShuffle = !IsShuffle;

    partial void OnIsShuffleChanged(bool value)
    {
        if (_loading) return;
        Playlist.Shuffle = value;
        StatusMessage = value ? "셔플 켜짐" : "셔플 꺼짐";
    }

    [RelayCommand]
    private void CycleRepeat()
    {
        RepeatMode = RepeatMode switch
        {
            RepeatMode.Off => RepeatMode.One,
            RepeatMode.One => RepeatMode.All,
            _ => RepeatMode.Off,
        };
        StatusMessage = RepeatLabel;
    }

    partial void OnRepeatModeChanged(RepeatMode value) => Playlist.Repeat = value;

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { StatusMessage = $"재생 제어 중 오류가 발생했습니다: {ex.Message}"; }
    }

    public void Dispose()
    {
        _generation++;
        var engine = _engine;
        _engine = null;
        engine?.Dispose();
    }
}
