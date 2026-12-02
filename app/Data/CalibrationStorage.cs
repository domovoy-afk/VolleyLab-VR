using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using VolleyLab.Calibration;

namespace VolleyLab.Data;

public static class CalibrationStorage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = true, IgnoreReadOnlyProperties = true, WriteIndented = true
    };

    private sealed record SavedProfiles(int Version, Profile[] Profiles);

    public static Profile[] Load(bool simulated)
    {
        var path = PathFor(simulated);
        if (!File.Exists(path))
            return Array.Empty<Profile>();
        try
        {
            var file = JsonSerializer.Deserialize<SavedProfiles>(File.ReadAllText(path), Options);
            return file is { Version: 1, Profiles: not null }
                ? file.Profiles.Where(p => p.IsValid).Take(3).ToArray() : Array.Empty<Profile>();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning($"Не удалось прочитать калибровку: {e.GetType().Name}");
            return Array.Empty<Profile>();
        }
    }

    public static bool Save(Profile[] profiles, bool simulated)
    {
        var path = PathFor(simulated);
        try
        {
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new SavedProfiles(1, profiles), Options));
            File.Move(path + ".tmp", path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Не удалось сохранить калибровку: {e.GetType().Name}");
            return false;
        }
    }

    private static string PathFor(bool simulated) =>
            DiagnosticPath(simulated ? "simulated-calibration.json" : "calibration.json", simulated);

    public static string DiagnosticPath(string name, bool simulated)
    {
        var testDirectory = simulated ? OS.GetEnvironment("VOLLEYLAB_TEST_DATA") : "";
        return Path.IsPathFullyQualified(testDirectory)
            ? Path.Combine(testDirectory, name) : ProjectSettings.GlobalizePath("user://" + name);
    }
}
