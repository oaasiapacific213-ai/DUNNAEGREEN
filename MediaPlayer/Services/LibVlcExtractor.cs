using System.IO.Compression;

namespace DunnaePlayer.Services;

/// <summary>Extracts the embedded LibVLC archive into a user-writable folder.</summary>
public static class LibVlcExtractor
{
    private const string MarkerFile = ".complete";

    public static string EnsureExtracted(Func<Stream?> openArchive, string root, string version)
    {
        var target = Path.Combine(root, version);
        if (IsComplete(target)) return target;

        Directory.CreateDirectory(root);
        using var mutex = new Mutex(false, @"Local\DunnaeMediaPlayer.LibVlcExtract");
        var owned = false;
        try
        {
            try { owned = mutex.WaitOne(TimeSpan.FromMinutes(2)); }
            catch (AbandonedMutexException) { owned = true; }
            if (!owned) throw new IOException("LibVLC 압축 해제를 기다리는 중 시간이 초과되었습니다.");

            if (IsComplete(target)) return target;

            using var archive = openArchive() ?? throw new InvalidOperationException("내장된 LibVLC 파일을 찾을 수 없습니다.");
            var staging = target + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                ZipFile.ExtractToDirectory(archive, staging);
                File.WriteAllText(Path.Combine(staging, MarkerFile), version);
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                Directory.Move(staging, target);
            }
            finally
            {
                TryDelete(staging);
            }

            foreach (var old in Directory.EnumerateDirectories(root))
            {
                if (!string.Equals(old, target, StringComparison.OrdinalIgnoreCase)) TryDelete(old);
            }

            if (!IsComplete(target)) throw new IOException("LibVLC 파일이 올바르게 추출되지 않았습니다.");
            return target;
        }
        finally
        {
            if (owned) mutex.ReleaseMutex();
        }
    }

    private static bool IsComplete(string directory) =>
        File.Exists(Path.Combine(directory, MarkerFile)) &&
        File.Exists(Path.Combine(directory, "libvlc.dll")) &&
        File.Exists(Path.Combine(directory, "libvlccore.dll")) &&
        Directory.Exists(Path.Combine(directory, "plugins"));

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another running instance may still hold these files.
        }
    }
}
