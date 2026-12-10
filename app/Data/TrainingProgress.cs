using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using VolleyLab.Training;

namespace VolleyLab.Data;

internal sealed class TrainingProgress
{
    public sealed record Result(bool Block, int Contacts, int Successes, int Attempts = TrainingSeries.Length,
        DateTimeOffset? Date = null, int? Level = null, float? Reaction = null);
    public sealed record Snapshot(int Preparation, bool Fast, Result[] History,
        int Level = 0, int Attempts = TrainingSeries.Length);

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
                    Level = Math.Clamp(saved.Level, 0, 2),
                    Attempts = Math.Clamp(saved.Attempts, TrainingSeries.Minimum, TrainingSeries.Maximum),
                    History = saved.History.Where(result => result is
                        { Attempts: >= TrainingSeries.Minimum and <= TrainingSeries.Maximum, Contacts: >= 0, Successes: >= 0 }
                        && result.Contacts <= result.Attempts && result.Successes <= result.Contacts).TakeLast(5).ToArray()
                };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning("Не удалось прочитать настройки тренировки.");
        }
    }

    public float PreparationSeconds => _value.Preparation switch { 1 => 5f, 2 => 2f, _ => 3.25f };
    public bool Fast => _value.Fast;
    public int Level => _value.Level;
    public int Attempts => _value.Attempts;
    public Result[] History => _value.History;
    public static string LevelName(int level) => level switch { 2 => "Продвинутый", 1 => "Средний", _ => "Начальный" };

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

    public void CycleLevel()
    {
        _value = _value with { Level = (_value.Level + 1) % 3 };
        Save();
    }

    public void CycleAttempts()
    {
        int attempts = _value.Attempts switch { 3 => 5, 5 => 10, _ => 3 };
        _value = _value with { Attempts = attempts };
        Save();
    }

    public void ClearHistory()
    {
        _value = _value with { History = Array.Empty<Result>() };
        Save();
    }

    public void Record(bool block, TrainingSeries series)
    {
        var result = new Result(block, series.Contacts, series.Successes, series.Limit,
            DateTimeOffset.Now, Level, series.MeanReaction);
        _value = _value with { History = _value.History.Append(result).TakeLast(5).ToArray() };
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
