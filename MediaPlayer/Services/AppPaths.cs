namespace DunnaePlayer.Services;

/// <summary>User-writable locations for settings and extracted native libraries.</summary>
public static class AppPaths
{
    public const string AppFolder = "DunnaeMediaPlayer";

    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolder);

    public static string ConfigFile => Path.Combine(DataDirectory, "config.json");

    public static string LibVlcRoot => Path.Combine(DataDirectory, "libvlc");

    public static string SubtitleCache => Path.Combine(Path.GetTempPath(), AppFolder, "subtitles");
}
