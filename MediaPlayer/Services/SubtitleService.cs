using System.Text;

namespace DunnaePlayer.Services;

public static class SubtitleService
{
    static SubtitleService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Find a subtitle next to the media that shares its basename (movie.srt, movie.ko.srt).</summary>
    public static string? FindSidecar(string mediaPath)
    {
        try
        {
            var directory = Path.GetDirectoryName(mediaPath);
            var stem = Path.GetFileNameWithoutExtension(mediaPath);
            if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(stem) || !Directory.Exists(directory))
                return null;

            string? best = null;
            var bestRank = int.MaxValue;
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (!MediaFiles.IsSubtitle(file)) continue;
                var name = Path.GetFileNameWithoutExtension(file);
                int match;
                if (name.Equals(stem, StringComparison.OrdinalIgnoreCase)) match = 0;
                else if (name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase) ||
                         name.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase)) match = 100;
                else continue;

                var ext = Path.GetExtension(file).ToLowerInvariant();
                var rank = match + MediaFiles.SubtitleExtensions.ToList().IndexOf(ext);
                if (rank < bestRank || (rank == bestRank && string.CompareOrdinal(file, best) < 0))
                {
                    best = file;
                    bestRank = rank;
                }
            }
            return best;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Return a path LibVLC can read as UTF-8. Legacy Korean (CP949) subtitles are
    /// converted into a temporary UTF-8 copy.
    /// </summary>
    public static string PrepareForPlayback(string subtitlePath, string cacheDirectory)
    {
        try
        {
            var info = new FileInfo(subtitlePath);
            if (info.Length > 20 * 1024 * 1024) return subtitlePath;
            var bytes = File.ReadAllBytes(subtitlePath);

            string? text = null;
            if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            {
                var encoding = bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode;
                text = encoding.GetString(bytes, 2, bytes.Length - 2);
            }
            else
            {
                try
                {
                    new UTF8Encoding(false, true).GetString(bytes);
                    return subtitlePath;
                }
                catch (DecoderFallbackException)
                {
                    text = Encoding.GetEncoding(949).GetString(bytes);
                }
            }

            Directory.CreateDirectory(cacheDirectory);
            var target = Path.Combine(cacheDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(subtitlePath));
            File.WriteAllText(target, text, new UTF8Encoding(false));
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return subtitlePath;
        }
    }
}
