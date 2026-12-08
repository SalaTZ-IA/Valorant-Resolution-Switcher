using System.IO;
using System.Text.Json;

namespace ResolucaoValorant;

public sealed record PendingDisplayResolution(string DeviceName, int Width, int Height);

public sealed class DisplayResolutionStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _statePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ResolucaoValorant", "pending-display-resolution.json");

    public PendingDisplayResolution? Load()
    {
        if (!File.Exists(_statePath))
        {
            return null;
        }

        var json = File.ReadAllText(_statePath);
        var state = JsonSerializer.Deserialize<PendingDisplayResolution>(json, JsonOptions)
                    ?? throw new JsonException("O estado pendente da resolução está inválido.");
        if (string.IsNullOrWhiteSpace(state.DeviceName) || state.Width <= 0 || state.Height <= 0)
        {
            throw new JsonException("O estado pendente da resolução contém dados inválidos.");
        }

        return state;
    }

    public void Save(PendingDisplayResolution state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
        var json = JsonSerializer.Serialize(state, JsonOptions);
        var temporaryPath = $"{_statePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _statePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public void Clear()
    {
        if (File.Exists(_statePath))
        {
            File.Delete(_statePath);
        }
    }
}
