namespace DunnaePlayer.Services;

/// <summary>File type detection, folder scanning and path validation.</summary>
public static class MediaFiles
{
    public static readonly IReadOnlySet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v", ".mpg", ".mpeg",
        ".3gp", ".ts", ".m2ts", ".mts", ".vob", ".ogv", ".divx", ".asf", ".rmvb",
    };

    public static readonly IReadOnlySet<string> AudioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".aac", ".ogg", ".opus", ".wma", ".m4a", ".aiff", ".aif",
        ".ape", ".wv", ".mka", ".oga", ".ac3", ".dts", ".mid", ".midi", ".alac",
    };

    public static readonly IReadOnlyList<string> SubtitleExtensions =
        new[] { ".srt", ".ass", ".ssa", ".smi", ".sami", ".vtt" };

    public static string? TryNormalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static bool Exists(string? path)
    {
        try { return !string.IsNullOrEmpty(path) && File.Exists(path); }
        catch (Exception) { return false; }
    }

    public static bool IsVideo(string path) => VideoExtensions.Contains(Extension(path));
    public static bool IsAudio(string path) => AudioExtensions.Contains(Extension(path));
    public static bool IsMedia(string path) => IsVideo(path) || IsAudio(path);
    public static bool IsSubtitle(string path) =>
        SubtitleExtensions.Contains(Extension(path), StringComparer.OrdinalIgnoreCase);

    private static string Extension(string path)
    {
        try { return Path.GetExtension(path); }
        catch (ArgumentException) { return string.Empty; }
    }

    /// <summary>Returns a user-facing reason when a file cannot be opened, otherwise null.</summary>
    public static string? Validate(string? path)
    {
        var full = TryNormalize(path);
        if (full is null) return "잘못된 파일 경로입니다.";
        if (!Exists(full)) return $"파일을 찾을 수 없습니다: {full}";
        try
        {
            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length == 0) return $"빈 파일은 재생할 수 없습니다: {Path.GetFileName(full)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"파일을 읽을 수 없습니다: {Path.GetFileName(full)} ({ex.Message})";
        }
        return null;
    }

    public static List<string> ScanFolder(string folder)
    {
        var result = new List<string>();
        var full = TryNormalize(folder);
        if (full is null || !Directory.Exists(full)) return result;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };
        try
        {
            foreach (var file in Directory.EnumerateFiles(full, "*", options))
            {
                if (IsMedia(file)) result.Add(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Keep whatever was found before the failure.
        }

        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    /// <summary>Expand files and folders into a de-duplicated list of media files.</summary>
    public static List<string> Collect(IEnumerable<string> paths, bool allowUnknownFiles = false)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in paths)
        {
            var full = TryNormalize(raw);
            if (full is null) continue;

            IEnumerable<string> candidates;
            if (Directory.Exists(full)) candidates = ScanFolder(full);
            else if (Exists(full) && (IsMedia(full) || (allowUnknownFiles && !IsSubtitle(full)))) candidates = new[] { full };
            else continue;

            foreach (var candidate in candidates)
            {
                if (seen.Add(candidate)) result.Add(candidate);
            }
        }
        return result;
    }

    public static string DialogFilter()
    {
        static string Pattern(IEnumerable<string> exts) => string.Join(";", exts.Select(e => "*" + e));
        return $"미디어 파일|{Pattern(VideoExtensions.Concat(AudioExtensions))}" +
               $"|동영상|{Pattern(VideoExtensions)}|오디오|{Pattern(AudioExtensions)}|모든 파일|*.*";
    }

    public static string SubtitleFilter() =>
        $"자막 파일|{string.Join(";", SubtitleExtensions.Select(e => "*" + e))}|모든 파일|*.*";

    public static string FormatTime(long ms)
    {
        var span = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes}:{span.Seconds:00}";
    }
}
