using System.IO;

namespace ResolucaoValorant;

public sealed class AppSettings
{
    public string DeviceName { get; set; } = string.Empty;
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 960;
    public bool StartWithWindows { get; set; }
    public bool RunMinimized { get; set; }
    public List<DisplayResolution> SavedResolutionProfiles { get; set; } = new();
    public List<CrosshairProfile> CrosshairProfiles { get; set; } = new();

    public static AppSettings Default => new();
}

public sealed class CrosshairProfile
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public byte[]? PreviewImage { get; set; }
}

public sealed class SettingsStore
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ResolucaoValorant",
        "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            return AppSettings.Default;
        }

        var json = File.ReadAllText(_settingsPath);
        return System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
               ?? throw new System.Text.Json.JsonException("O arquivo de configurações está vazio ou inválido.");
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        var json = System.Text.Json.JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(_settingsPath, json);
    }
}
