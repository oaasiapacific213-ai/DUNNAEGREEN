using DunnaePlayer.Models;
using DunnaePlayer.ViewModels;
using Xunit;

namespace DunnaePlayer.Tests;

public class MainViewModelTests
{
    [Fact]
    public void OpenFile_PlaysAndMatchesSubtitle()
    {
        using var h = new Harness();
        var video = h.Dir.File("clip.mp4");
        var sub = h.Dir.File("clip.srt", "1\n00:00:00,000 --> 00:00:01,000\nhi\n");
        h.Dialogs.Files.Add(video);

        h.Vm.OpenFileCommand.Execute(null);

        Assert.Equal(video, h.Vm.CurrentPath);
        Assert.True(h.Vm.IsPlaying);
        Assert.Equal(sub, h.Engine.Opened.Single().SubtitlePath);
        Assert.False(h.Vm.ShowAudioCard);
    }

    [Fact]
    public void AudioFile_ShowsTitleCardWithoutSubtitle()
    {
        using var h = new Harness();
        var song = h.Dir.File("song.mp3");
        h.Dir.File("song.srt");
        h.Vm.AddFiles(new[] { song }, playNow: true);

        Assert.True(h.Vm.ShowAudioCard);
        Assert.Null(h.Engine.Opened.Single().SubtitlePath);
        Assert.Equal("song", h.Vm.TrackTitle);
        Assert.Equal("Artist · Album", h.Vm.TrackDetails);
    }

    [Fact]
    public void TransportAndSeek()
    {
        using var h = new Harness();
        h.Vm.AddFiles(new[] { h.Dir.File("a.mp4") }, playNow: true);

        h.Vm.SeekByCommand.Execute("10");
        h.Vm.SeekByCommand.Execute("5");
        Assert.Equal(15_000, h.Engine.TimeMs);
        h.Vm.SeekByCommand.Execute("-10");
        Assert.Equal(5_000, h.Engine.TimeMs);
        h.Vm.SeekTo(30_000);
        Assert.Equal("0:30 / 1:00", h.Vm.TimeText);
        h.Vm.SeekRelative(-100_000);
        Assert.Equal(0, h.Engine.TimeMs);

        h.Vm.TogglePlayCommand.Execute(null);
        Assert.False(h.Vm.IsPlaying);
        h.Vm.TogglePlayCommand.Execute(null);
        Assert.True(h.Vm.IsPlaying);
        h.Vm.StopCommand.Execute(null);
        Assert.Equal(PlaybackState.Stopped, h.Engine.State);
        h.Vm.TogglePlayCommand.Execute(null);
        Assert.True(h.Vm.IsPlaying);
    }

    [Fact]
    public void VolumeMuteSpeedAndAspect()
    {
        using var h = new Harness();
        h.Vm.AddFiles(new[] { h.Dir.File("a.mp4") }, playNow: true);

        h.Vm.AdjustVolume(50);
        Assert.Equal(100, h.Engine.Volume);
        h.Vm.ToggleMuteCommand.Execute(null);
        Assert.True(h.Engine.Muted);
        h.Vm.AdjustVolume(-5);
        Assert.False(h.Engine.Muted);
        Assert.Equal(95, h.Engine.Volume);

        Assert.Equal(new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 }, h.Vm.Speeds.Select(s => s.Rate));
        h.Vm.SelectedSpeed = h.Vm.Speeds[^1];
        Assert.Equal(2.0, h.Engine.Rate);

        h.Vm.SelectedAspect = AspectOption.For(AspectMode.Wide);
        Assert.Equal(AspectMode.Wide, h.Engine.Aspect);
    }

    [Fact]
    public void SubtitleToggleAndManualLoad()
    {
        using var h = new Harness();
        h.Vm.AddFiles(new[] { h.Dir.File("a.mp4") }, playNow: true);
        h.Vm.ToggleSubtitlesCommand.Execute(null);
        Assert.False(h.Engine.SubtitlesOn);

        var sub = h.Dir.File("other.ass");
        h.Vm.DropFiles(new[] { sub });
        Assert.Equal(sub, h.Engine.AddedSubtitles.Single());
        Assert.True(h.Vm.SubtitlesEnabled);
    }

    [Fact]
    public void PlaylistNavigationRepeatAndRemoval()
    {
        using var h = new Harness();
        var a = h.Dir.File("lib/a.mp4");
        var b = h.Dir.File("lib/b.mp4");
        h.Dialogs.Folder = Path.GetDirectoryName(a);
        h.Vm.OpenFolderCommand.Execute(null);
        Assert.Equal(a, h.Vm.CurrentPath);

        h.Vm.Tick();
        h.Engine.Finish();
        Assert.Equal(b, h.Vm.CurrentPath);

        h.Vm.PreviousCommand.Execute(null);
        Assert.Equal(a, h.Vm.CurrentPath);
        h.Vm.NextCommand.Execute(null);
        Assert.Equal(b, h.Vm.CurrentPath);

        h.Vm.CycleRepeatCommand.Execute(null);
        Assert.Equal(RepeatMode.One, h.Vm.RepeatMode);
        h.Vm.Tick();
        h.Engine.Finish();
        Assert.Equal(b, h.Vm.CurrentPath);

        h.Vm.CycleRepeatCommand.Execute(null);
        h.Vm.Tick();
        h.Engine.Finish();
        Assert.Equal(a, h.Vm.CurrentPath);

        h.Vm.RemoveItemCommand.Execute(h.Vm.PlaylistItems[1]);
        Assert.Single(h.Vm.PlaylistItems);
        h.Vm.ClearPlaylistCommand.Execute(null);
        Assert.Empty(h.Vm.PlaylistItems);
        Assert.True(h.Vm.ShowEmptyState);
    }

    [Fact]
    public void DropWhilePlaying_Appends()
    {
        using var h = new Harness();
        var a = h.Dir.File("a.mp4");
        h.Vm.DropFiles(new[] { a });
        Assert.Equal(a, h.Vm.CurrentPath);
        h.Vm.DropFiles(new[] { h.Dir.File("b.mp4") });
        Assert.Equal(a, h.Vm.CurrentPath);
        Assert.Equal(2, h.Vm.PlaylistItems.Count);
    }

    [Fact]
    public void Errors_AreReportedWithoutThrowing()
    {
        using var h = new Harness();
        h.Vm.AddFiles(new[] { Path.Combine(h.Dir.Path, "nope.mp4"), "bad\0path" }, playNow: true);
        Assert.False(h.Vm.HasMedia);

        var file = h.Dir.File("gone.mp4");
        h.Vm.AddFiles(new[] { file }, playNow: false);
        File.Delete(file);
        h.Vm.PlayPlaylistItemCommand.Execute(h.Vm.PlaylistItems[0]);
        Assert.Contains("찾을 수 없습니다", h.Vm.StatusMessage);
        Assert.Empty(h.Vm.PlaylistItems);

        h.Vm.AddFiles(new[] { h.Dir.File("broken.mkv") }, playNow: true);
        h.Engine.Fail();
        Assert.False(h.Vm.IsPlaying);
        Assert.Contains("broken.mkv", h.Vm.StatusMessage);

        h.Engine.ThrowOnOpen = true;
        h.Vm.AddFiles(new[] { h.Dir.File("x.avi") }, playNow: true);
        Assert.Contains("boom", h.Vm.StatusMessage);
    }

    [Fact]
    public void EngineInitFailure_IsShown()
    {
        using var dir = new TempDir();
        var vm = new MainViewModel(new DunnaePlayer.Services.ConfigService(Path.Combine(dir.Path, "c.json")), new FakeDialogs(), new InlineDispatcher());
        vm.ReportEngineFailure(new DllNotFoundException("libvlc"));
        vm.AddFiles(new[] { dir.File("a.mp4") }, playNow: true);
        vm.TogglePlayCommand.Execute(null);
        Assert.False(vm.IsEngineReady);
        Assert.Contains("libvlc", vm.EngineError);
    }

    [Fact]
    public void Session_IsSavedAndRestoredPaused()
    {
        using var h = new Harness();
        var a = h.Dir.File("a.mp4");
        h.Vm.AddFiles(new[] { a, h.Dir.File("b.mp4") }, playNow: true);
        h.Vm.Volume = 42;
        h.Vm.SelectedSpeed = SpeedOption.Nearest(1.25);
        h.Vm.CycleRepeatCommand.Execute(null);
        h.Vm.SeekTo(20_000);
        h.Vm.SaveConfig();

        var engine = new FakeEngine();
        var restored = h.Create(engine);
        restored.RestoreSession();

        var request = engine.Opened.Single();
        Assert.Equal(a, request.Path);
        Assert.Equal(20_000, request.StartMs);
        Assert.True(request.StartPaused);
        Assert.False(restored.IsPlaying);
        Assert.Equal(42, engine.Volume);
        Assert.Equal(1.25, engine.Rate);
        Assert.Equal(RepeatMode.One, restored.Playlist.Repeat);
        Assert.Equal(2, restored.PlaylistItems.Count);
    }

    [Fact]
    public void FullscreenExit_ShowsControls()
    {
        using var h = new Harness();
        h.Vm.ToggleFullscreenCommand.Execute(null);
        h.Vm.AreControlsVisible = false;
        h.Vm.ToggleFullscreenCommand.Execute(null);
        Assert.True(h.Vm.AreControlsVisible);
    }
}
