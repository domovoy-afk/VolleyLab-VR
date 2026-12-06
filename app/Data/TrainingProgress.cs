using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace VolleyLab.Data;

internal sealed class TrainingProgress
{
    public sealed record Result(bool Block, int Contacts, int Successes);
    public sealed record Snapshot(int Preparation, bool Fast, Result[] History);

    private readonly string _path;
    private Snapshot _value = new(0, false, Array.Empty<Result>());

    public TrainingProgress(bool simulated)
    {
        _path = CalibrationStorage.DiagnosticPath(simulated ? "simulated-training.json" : "training.json", simulated);
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(_path)) is
                { Preparation: >= 0 and <= 2, History: not null } saved)
                _value = saved with
                {
                    History = saved.History.Where(result => result is
                        { Contacts: >= 0 and <= 5, Successes: >= 0 } && result.Successes <= result.Contacts)
                        .TakeLast(5).ToArray()
                };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning("Не удалось прочитать настройки тренировки.");
        }
    }

    public float PreparationSeconds => _value.Preparation switch { 1 => 5f, 2 => 2f, _ => 3.25f };
    public bool Fast => _value.Fast;
    public Result[] History => _value.History;

    public void CyclePreparation()
    {
        _value = _value with { Preparation = (_value.Preparation + 1) % 3 };
        Save();
    }

    public void ToggleSpeed()
    {
        _value = _value with { Fast = !_value.Fast };
        Save();
    }

    public void Record(bool block, int contacts, int successes)
    {
        _value = _value with { History = _value.History.Append(new(block, contacts, successes)).TakeLast(5).ToArray() };
        Save();
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_value));
            File.Move(_path + ".tmp", _path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("Не удалось сохранить настройки или историю тренировки.");
        }
    }
}
