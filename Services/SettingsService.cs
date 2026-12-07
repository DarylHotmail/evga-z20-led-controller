using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using EvgaZ20Controller.Models;

namespace EvgaZ20Controller.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SettingsDirectory { get; }
    public string SettingsPath { get; }

    public SettingsService()
    {
        SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EvgaZ20Controller");
        SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Normalize(loaded);
                    return loaded;
                }
            }
        }
        catch
        {
            // Fallback to clean defaults if settings file is corrupted.
        }

        var defaults = new AppSettings();
        Normalize(defaults);
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            Normalize(settings);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Best-effort persistence.
        }
    }

    private static void Normalize(AppSettings s)
    {
        s.Lighting ??= new LightingState();
        s.Lighting.Colors ??= [];
        string[] fallback = ["#FF0000", "#FF7F00", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#8B00FF", "#FF00FF"];
        while (s.Lighting.Colors.Count < 8)
            s.Lighting.Colors.Add(fallback[s.Lighting.Colors.Count % fallback.Length]);

        s.CustomZones ??= new CustomZoneState();
        s.Tof ??= new TofState();
        s.KeepAliveSeconds = Math.Clamp(s.KeepAliveSeconds, 5, 300);
        if (s.SelectedProfile < 1 || s.SelectedProfile > 9)
            s.SelectedProfile = 1;
    }
}
