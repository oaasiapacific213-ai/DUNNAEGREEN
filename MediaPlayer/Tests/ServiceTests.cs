using System.IO.Compression;
using System.Text;
using DunnaePlayer.Models;
using DunnaePlayer.Services;
using Xunit;

namespace DunnaePlayer.Tests;

public class ServiceTests
{
    [Fact]
    public void Config_RoundTrips()
    {
        using var dir = new TempDir();
        var service = new ConfigService(Path.Combine(dir.Path, "nested", "config.json"));
        var config = new AppConfig
        {
            Volume = 35, Muted = true, Speed = 1.5, Repeat = RepeatMode.All, Shuffle = true,
            Aspect = AspectMode.Fill, Playlist = new() { "C:\\영상\\a.mp4" }, LastFile = "C:\\영상\\a.mp4", PositionMs = 12_345,
        };
        Assert.True(service.Save(config));

        var loaded = new ConfigService(service.FilePath).Load();
        Assert.Equal(35, loaded.Volume);
        Assert.True(loaded.Muted);
        Assert.Equal(1.5, loaded.Speed);
        Assert.Equal(RepeatMode.All, loaded.Repeat);
        Assert.Equal(AspectMode.Fill, loaded.Aspect);
        Assert.Equal("C:\\영상\\a.mp4", loaded.LastFile);
        Assert.Equal(12_345, loaded.PositionMs);
        Assert.Contains("\"volume\": 35", File.ReadAllText(service.FilePath));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"repeat\":\"sideways\"}")]
    public void Config_CorruptFileFallsBackToDefaults(string content)
    {
        using var dir = new TempDir();
        var path = dir.File("config.json", content);
        Assert.Equal(80, new ConfigService(path).Load().Volume);
    }

    [Fact]
    public void Config_ClampsInvalidValues()
    {
        using var dir = new TempDir();
        var path = dir.File("config.json", "{\"volume\":500,\"speed\":1.3,\"playlist\":null,\"positionMs\":-4,\"window\":null}");
        var config = new ConfigService(path).Load();
        Assert.Equal(100, config.Volume);
        Assert.Equal(1.25, config.Speed);
        Assert.Empty(config.Playlist);
        Assert.Equal(0, config.PositionMs);
        Assert.NotNull(config.Window);
    }

    [Fact]
    public void MediaFiles_ScansFoldersAndValidates()
    {
        using var dir = new TempDir();
        var a = dir.File("a.MP4");
        var b = dir.File("sub/b.flac");
        dir.File("notes.txt");
        var empty = dir.File("empty.mkv", "");

        Assert.Equal(new[] { a, empty, b }, MediaFiles.ScanFolder(dir.Path));
        Assert.Null(MediaFiles.Validate(a));
        Assert.NotNull(MediaFiles.Validate(empty));
        Assert.NotNull(MediaFiles.Validate(Path.Combine(dir.Path, "missing.mp4")));
        Assert.NotNull(MediaFiles.Validate("bad\0path"));
        Assert.Equal("1:05", MediaFiles.FormatTime(65_000));
        Assert.Equal("1:01:01", MediaFiles.FormatTime(3_661_000));
    }

    [Theory]
    [InlineData(".srt")]
    [InlineData(".ass")]
    [InlineData(".smi")]
    public void Subtitles_MatchSameBasename(string ext)
    {
        using var dir = new TempDir();
        var video = dir.File("movie.mkv");
        dir.File("other.srt");
        dir.File("movie.ko.srt");
        var exact = dir.File("movie" + ext);
        Assert.Equal(exact, SubtitleService.FindSidecar(video));
    }

    [Fact]
    public void Subtitles_ConvertCp949ToUtf8()
    {
        using var dir = new TempDir();
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = Path.Combine(dir.Path, "k.smi");
        File.WriteAllBytes(path, Encoding.GetEncoding(949).GetBytes("<SAMI>안녕하세요</SAMI>"));
        var prepared = SubtitleService.PrepareForPlayback(path, Path.Combine(dir.Path, "cache"));
        Assert.NotEqual(path, prepared);
        Assert.Equal("<SAMI>안녕하세요</SAMI>", File.ReadAllText(prepared, Encoding.UTF8));
    }

    [Fact]
    public void LibVlcExtractor_ExtractsOnceAndReuses()
    {
        using var dir = new TempDir();
        var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in new[] { "libvlc.dll", "libvlccore.dll", "plugins/codec/x.dll" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("x");
            }
        }
        var bytes = buffer.ToArray();
        var calls = 0;
        Stream Open() { calls++; return new MemoryStream(bytes); }

        var root = Path.Combine(dir.Path, "libvlc");
        var target = LibVlcExtractor.EnsureExtracted(Open, root, "1.0");
        Assert.True(File.Exists(Path.Combine(target, "plugins", "codec", "x.dll")));
        Assert.Equal(target, LibVlcExtractor.EnsureExtracted(Open, root, "1.0"));
        Assert.Equal(1, calls);
    }
}
