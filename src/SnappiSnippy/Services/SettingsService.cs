using System.IO;
using System.Text.Json;
using SnappiSnippy.Models;

namespace SnappiSnippy.Services;

public class SettingsService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SnappiSnippy", "settings.json");

    public AppSettings Current { get; private set; } = new();

    /// <summary>Dev/test only: read and write settings from another file instead of %AppData%.</summary>
    public void UseFile(string path) => _path = path;

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new();
        }
        catch (Exception)
        {
            Current = new(); // corrupt file: fall back to defaults
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(Current, Options));
    }
}
