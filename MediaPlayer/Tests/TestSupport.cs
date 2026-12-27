using DunnaePlayer.Models;
using DunnaePlayer.Services;
using DunnaePlayer.ViewModels;

namespace DunnaePlayer.Tests;

public sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dunnae-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name, string content = "data")
    {
        var full = System.IO.Path.Combine(Path, name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content);
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
    }
}

public sealed class FakeEngine : IMediaEngine
{
    public event EventHandler? Playing;
    public event EventHandler? Paused;
    public event EventHandler? Ended;
    public event EventHandler? Failed;
    public event EventHandler? TracksChanged;

    public List<MediaRequest> Opened { get; } = new();
    public PlaybackState State { get; private set; } = PlaybackState.Idle;
    public long TimeMs { get; set; }
    public long LengthMs { get; set; } = 60_000;
    public int Volume { get; private set; }
    public bool Muted { get; private set; }
    public double Rate { get; private set; } = 1;
    public AspectMode Aspect { get; private set; }
    public bool SubtitlesOn { get; private set; } = true;
    public List<string> AddedSubtitles { get; } = new();
    public bool ThrowOnOpen { get; set; }

    public void Open(MediaRequest request)
    {
        if (ThrowOnOpen) throw new InvalidOperationException("boom");
        Opened.Add(request);
        TimeMs = request.StartMs;
        State = request.StartPaused ? PlaybackState.Paused : PlaybackState.Playing;
        (request.StartPaused ? Paused : Playing)?.Invoke(this, EventArgs.Empty);
        TracksChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Resume() { State = PlaybackState.Playing; Playing?.Invoke(this, EventArgs.Empty); }
    public void Pause() { State = PlaybackState.Paused; Paused?.Invoke(this, EventArgs.Empty); }
    public void Stop() { State = PlaybackState.Stopped; TimeMs = 0; }
    public void Seek(long ms) => TimeMs = ms;
    public void SetVolume(int volume, bool muted) { Volume = volume; Muted = muted; }
    public void SetRate(double rate) => Rate = rate;
    public void SetAspect(AspectMode mode, double viewWidth, double viewHeight) => Aspect = mode;
    public bool AddSubtitle(string path) { AddedSubtitles.Add(path); return true; }
    public void SetSubtitlesEnabled(bool enabled) => SubtitlesOn = enabled;
    public MediaMetadata ReadMetadata() =>
        new(null, "Artist", "Album", null, !MediaFiles.IsAudio(Opened[^1].Path));

    public void Finish() { State = PlaybackState.Ended; Ended?.Invoke(this, EventArgs.Empty); }
    public void Fail() { State = PlaybackState.Error; Failed?.Invoke(this, EventArgs.Empty); }
    public void Dispose() { }
}

public sealed class FakeDialogs : IDialogService
{
    public List<string> Files { get; } = new();
    public string? Folder { get; set; }
    public string? Subtitle { get; set; }
    public IReadOnlyList<string> PickMediaFiles() => Files;
    public string? PickFolder() => Folder;
    public string? PickSubtitle() => Subtitle;
}

public sealed class InlineDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

public sealed class Harness : IDisposable
{
    public TempDir Dir { get; } = new();
    public FakeEngine Engine { get; } = new();
    public FakeDialogs Dialogs { get; } = new();
    public ConfigService Config { get; }
    public MainViewModel Vm { get; private set; }

    public Harness()
    {
        Config = new ConfigService(Path.Combine(Dir.Path, "settings", "config.json"));
        Vm = Create(Engine);
    }

    public MainViewModel Create(FakeEngine engine)
    {
        var vm = new MainViewModel(Config, Dialogs, new InlineDispatcher(), Path.Combine(Dir.Path, "subs"));
        vm.AttachEngine(engine);
        return vm;
    }

    public void Dispose() => Dir.Dispose();
}
