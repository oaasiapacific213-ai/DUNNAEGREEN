using DunnaePlayer.Models;
using DunnaePlayer.Services;
using Xunit;

namespace DunnaePlayer.Tests;

public class PlaylistTests
{
    private static Playlist Create(int count = 3)
    {
        var playlist = new Playlist(new Random(42));
        playlist.Add(Enumerable.Range(0, count).Select(i => $"/media/{i}.mp4"));
        playlist.SetCurrent(playlist.Items[0]);
        return playlist;
    }

    [Fact]
    public void Add_SkipsDuplicates()
    {
        var playlist = Create();
        Assert.Empty(playlist.Add(new[] { "/media/0.mp4", "/MEDIA/1.mp4" }));
        Assert.Equal(3, playlist.Items.Count);
    }

    [Fact]
    public void RepeatOff_StopsAtEnd()
    {
        var playlist = Create();
        playlist.SetCurrent(playlist.Items[2]);
        Assert.Null(playlist.Next(automatic: true));
        Assert.Null(playlist.Next(automatic: false));
    }

    [Fact]
    public void RepeatOne_ReplaysOnEnd_ButManualNextAdvances()
    {
        var playlist = Create();
        playlist.Repeat = RepeatMode.One;
        Assert.Same(playlist.Items[0], playlist.Next(automatic: true));
        Assert.Same(playlist.Items[1], playlist.Next(automatic: false));
    }

    [Fact]
    public void RepeatAll_WrapsBothWays()
    {
        var playlist = Create();
        playlist.Repeat = RepeatMode.All;
        Assert.Same(playlist.Items[2], playlist.Previous());
        playlist.SetCurrent(playlist.Items[2]);
        Assert.Same(playlist.Items[0], playlist.Next(automatic: true));
    }

    [Fact]
    public void Shuffle_VisitsEveryItemOnce()
    {
        var playlist = Create(8);
        playlist.Shuffle = true;
        var seen = new HashSet<PlaylistItem> { playlist.Current! };
        while (playlist.Next(automatic: true) is { } next)
        {
            Assert.True(seen.Add(next));
            playlist.SetCurrent(next);
        }
        Assert.Equal(8, seen.Count);
    }

    [Fact]
    public void ShuffleRepeatAll_DoesNotImmediatelyRepeat()
    {
        var playlist = Create(4);
        playlist.Shuffle = true;
        playlist.Repeat = RepeatMode.All;
        for (var i = 0; i < 20; i++)
        {
            var next = playlist.Next(automatic: true)!;
            Assert.NotSame(playlist.Current, next);
            playlist.SetCurrent(next);
        }
    }

    [Fact]
    public void RemoveCurrent_ReturnsSuccessor()
    {
        var playlist = Create();
        var successor = playlist.Remove(playlist.Items[0]);
        Assert.Equal("/media/1.mp4", successor!.Path);
        Assert.Null(playlist.Current);
    }
}
