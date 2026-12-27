using System.Globalization;

namespace DunnaePlayer.Models;

public enum RepeatMode
{
    Off,
    One,
    All,
}

public enum AspectMode
{
    Default,
    Wide,
    Standard,
    Fill,
}

public enum PlaybackState
{
    Idle,
    Opening,
    Playing,
    Paused,
    Stopped,
    Ended,
    Error,
}

public sealed record SpeedOption(double Rate)
{
    public string Label => Rate.ToString("0.0#", CultureInfo.InvariantCulture) + "x";

    public static IReadOnlyList<SpeedOption> All { get; } =
        new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 }.Select(r => new SpeedOption(r)).ToArray();

    public static SpeedOption Nearest(double rate) =>
        double.IsFinite(rate) ? All.MinBy(o => Math.Abs(o.Rate - rate))! : All[2];

    public override string ToString() => Label;
}

public sealed record AspectOption(AspectMode Mode, string Label)
{
    public static IReadOnlyList<AspectOption> All { get; } = new[]
    {
        new AspectOption(AspectMode.Default, "기본 비율"),
        new AspectOption(AspectMode.Wide, "16:9"),
        new AspectOption(AspectMode.Standard, "4:3"),
        new AspectOption(AspectMode.Fill, "채우기"),
    };

    public static AspectOption For(AspectMode mode) => All.FirstOrDefault(o => o.Mode == mode) ?? All[0];

    public override string ToString() => Label;
}

public sealed record MediaMetadata(string? Title, string? Artist, string? Album, string? ArtworkPath, bool? HasVideo);
