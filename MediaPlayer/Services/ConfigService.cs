using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DunnaePlayer.Models;

namespace DunnaePlayer.Services;

public interface IConfigService
{
    AppConfig Load();
    bool Save(AppConfig config);
}

public sealed class ConfigService : IConfigService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private string? _lastWritten;

    public ConfigService(string path) => FilePath = path;

    public string FilePath { get; }

    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppConfig();
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Options);
            return (config ?? new AppConfig()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new AppConfig();
        }
    }

    public bool Save(AppConfig config)
    {
        var temp = FilePath + ".tmp";
        try
        {
            var json = JsonSerializer.Serialize(config, Options);
            if (json == _lastWritten && File.Exists(FilePath)) return true;

            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            // Write to a temp file first so a crash cannot leave a truncated config.
            File.WriteAllText(temp, json);
            File.Move(temp, FilePath, overwrite: true);
            _lastWritten = json;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return false;
        }
    }
}
