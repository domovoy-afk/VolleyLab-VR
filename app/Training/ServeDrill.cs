using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using N = System.Numerics;
using VolleyLab.BallPhysics;
using VolleyLab.Calibration;
using VolleyLab.Tracking;

namespace VolleyLab.Training;

public partial class ServeDrill : Node3D
{
    private const int TraceCapacity = 360;
    private static readonly JsonSerializerOptions TraceJson = new() { IncludeFields = true };
    private sealed record TraceFrame(float Step, string Before, string After, N.Vector3 Ball,
        N.Vector3 Head, ContactSurface? Platform, string PoseState, bool Fresh, float SampleAge,
        bool SweepChecked, float? HitFraction, float? StopFraction);
    private sealed record ServeTrace(int DroppedFrames, TraceFrame[] Frames, bool Fast = false, bool Machine = false,
        N.Vector2 AimOffset = default);

    private readonly ServeTrial _trial = new();
    private readonly TrainingSeries _series = new();
    private MeshInstance3D _ball = null!;
    private MeshInstance3D _shadow = null!;
    private MeshInstance3D _landing = null!;
    private MeshInstance3D _contact = null!;
    private N.Vector3 _headPosition;
    private ContactSurface? _surface;
    private PlatformState _poseState;
    private bool _trackingAvailable;
    private float _sampleAge;
    private Queue<TraceFrame>? _trace;
    private string? _tracePath;
    private int _droppedFrames;
    private bool _interrupted;
    private bool _fast;
    private bool _paused;
    private int _level;
    private N.Vector2 _aimOffset;

    public override void _Ready()
    {
        _ball = GetNode<MeshInstance3D>("Ball");
        _shadow = GetNode<MeshInstance3D>("BallShadow");
        _landing = GetNode<MeshInstance3D>("Landing");
        _contact = GetNode<MeshInstance3D>("Contact");
        GetNode<Node3D>("Target").Position = OpenXrHands.ToGodot(ServeTrial.MachineTarget);
        GetNode<Node3D>("Source").Position = OpenXrHands.ToGodot(ServeTrial.MachineSource);
        SetActive(false, Vector3.Zero);
    }

    public void SetActive(bool enabled, Vector3 startPosition, int level = 0, int attempts = TrainingSeries.Length)
    {
        Position = startPosition with { Y = 0 };
        Clear();
        _series.Configure(attempts);
        _level = level;
        InvalidateTracking();
        Visible = enabled;
        SetPhysicsProcess(enabled);
    }

    public void Clear()
    {
        _series.Reset();
        _paused = false;
        _interrupted = false;
        _trial.Reset();
        _trace = null;
        _tracePath = null;
        Draw();
    }

    public void InvalidateTracking()
    {
        _surface = null;
        _poseState = PlatformState.Unavailable;
        _trackingAvailable = false;
        _sampleAge = 0;
        if (!_trial.Active)
            return;

        _interrupted = true;
        _trial.Reset();
        _trace = null;
        _tracePath = null;
        Draw();
    }

    public void Sample(PlatformPose? measured, PlatformState state, bool trackingAvailable, Vector3 headPosition)
    {
        _headPosition = OpenXrHands.ToNumerics(headPosition - Position);
        _trackingAvailable = trackingAvailable;
        _sampleAge = 0;
        _poseState = state;
        _surface = measured is { } pose
            ? ContactSurface.Create(pose.Center - OpenXrHands.ToNumerics(Position) + pose.Normal * ContactSurface.PoseOffset, pose.Normal, pose.Forward)
            : null;
    }

    internal event Action<TrainingSeries>? SeriesCompleted;
    internal TrainingSeries Series => _series;
    internal bool AttemptActive => _trial.Active;
    internal bool Paused => _paused;

    internal void TogglePause()
    {
        _paused = !_paused;
        _trial.ForgetMotion();
    }

    public void Serve(float headHeight, bool sessionFocused, string? tracePath, float preparation, bool fast)
    {
        if (_paused || _trial.Active || !sessionFocused || !float.IsFinite(headHeight))
            return;

        if (!Retrying)
        {
            int side = Random.Shared.Next(2) == 0 ? -1 : 1;
            _aimOffset = _level switch
            {
                1 => new(side * 0.10f, 0),
                2 => new(side * 0.19f, Random.Shared.Next(2) == 0 ? -0.06f : 0.05f),
                _ => default
            };
        }
        fast |= _level == 2;
        if (!_trial.Start(headHeight, sessionFocused, preparation, fast, machine: true, aimOffset: _aimOffset))
            return;
        if (_series.Finished)
            _series.Reset();
        _interrupted = false;
        _fast = fast;
        _tracePath = tracePath;
        _trace = tracePath is null ? null : new(TraceCapacity);
        _droppedFrames = 0;
    }

    private bool Fresh => _trackingAvailable && _sampleAge <= 0.06f;

    public override void _PhysicsProcess(double delta)
    {
        if (_paused)
            return;
        _sampleAge += (float)delta;
        bool fresh = Fresh;
        var before = _trial.State;
        var collider = fresh && _poseState == PlatformState.Recognized ? _surface : null;
        _trial.Tick((float)delta, fresh, collider, _headPosition);
        if (_trial.State != before)
        {
            _series.Record(_trial.State);
            if (_series.Finished)
                SeriesCompleted?.Invoke(_series);
        }
        if (_trace is not null && _trial.State != ServeState.Countdown)
            TraceStep((float)delta, before, fresh);
        Draw();
    }

    private void TraceStep(float step, ServeState before, bool fresh)
    {
        var trace = _trace!;
        if (trace.Count == TraceCapacity)
        {
            trace.Dequeue();
            _droppedFrames++;
        }
        var sweep = _trial.LastSweep;
        trace.Enqueue(new(step, before.ToString(), _trial.State.ToString(), _trial.Position,
            _headPosition, _surface, _poseState.ToString(), fresh, _sampleAge, sweep.HasValue,
            sweep?.Hit, sweep is { Limit: var limit } && float.IsFinite(limit) ? limit : null));
        if (_trial.Active)
            return;

        using var file = FileAccess.Open(_tracePath!, FileAccess.ModeFlags.Write);
        if (file is not null)
            file.StoreString(JsonSerializer.Serialize(new
            {
                Version = ProjectSettings.GetSetting("application/config/version").AsString(),
                RecordedAt = DateTimeOffset.UtcNow,
                DroppedFrames = _droppedFrames,
                Fast = _fast,
                Machine = true,
                AimOffset = _aimOffset,
                _trial.ContactPoint,
                _trial.Landing,
                _trial.StoppedNearPlayer,
                Frames = trace
            }, TraceJson));
        else
            GD.PushWarning("Не удалось записать журнал подачи");
        _trace = null;
        _tracePath = null;
    }

    internal static void ReplayLastServe(string path)
    {
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null || file.GetLength() > 262144)
        {
            GD.Print("VolleyLab replay: no readable serve trace");
            return;
        }

        ServeTrace? trace;
        try
        {
            trace = JsonSerializer.Deserialize<ServeTrace>(file.GetAsText(), TraceJson);
        }
        catch (JsonException)
        {
            GD.Print("VolleyLab replay: invalid serve trace");
            return;
        }
        if (trace is not { DroppedFrames: 0, Frames.Length: > 0 and <= TraceCapacity } ||
            trace.Frames[0] is not { Before: "Countdown", After: "Incoming", Platform: { } launch })
        {
            GD.Print("VolleyLab replay: full flight required");
            return;
        }

        const float step = 1f / 60;
        var replay = new ServeTrial();
        replay.Start(Math.Max(trace.Frames[0].Head.Y, launch.Center.Y + 0.18f), true,
            fast: trace.Fast, machine: trace.Machine, aimOffset: trace.AimOffset);
        for (int i = 0; i < 200 && !replay.WaitingForPlatform; i++)
            replay.Tick(step, true, null, trace.Frames[0].Head);

        int sweeps = 0, hits = 0;
        foreach (var frame in trace.Frames)
        {
            var collider = frame.Fresh && frame.PoseState == "Recognized" ? frame.Platform : null;
            replay.Tick(frame.Step, frame.Fresh, collider, frame.Head);
            if (replay.LastSweep is not { } sweep)
                continue;
            sweeps++;
            if (sweep.Hit.HasValue)
                hits++;
        }
        GD.Print($"VolleyLab replay: original={trace.Frames[^1].After}, replay={replay.State}, " +
            $"contact={replay.ContactPoint.HasValue}, sweeps={sweeps}, hits={hits}");
    }

    private void Draw()
    {
        _ball.Visible = _trial.Active;
        _shadow.Visible = _ball.Visible;
        if (_ball.Visible)
        {
            _ball.Position = OpenXrHands.ToGodot(_trial.Position);
            _shadow.Position = new Vector3(_ball.Position.X, 0.008f, _ball.Position.Z);
        }
        _contact.Visible = _trial.ContactPoint.HasValue;
        if (_trial.ContactPoint is { } contact)
            _contact.Position = OpenXrHands.ToGodot(contact);
        _landing.Visible = _trial.Landing.HasValue && _trial.State is ServeState.Target or ServeState.Outside;
        if (_landing.Visible && _trial.Landing is { } point)
            _landing.Position = new Vector3(point.X, 0.018f, point.Z);
    }

    private bool Retrying => _interrupted || _trial.State == ServeState.TrackingLost;

    internal bool InFlight => !_paused && (_trial.State is ServeState.Incoming or ServeState.Rebounded) && !_trial.PausedForTracking;

    public string ServeLabel => _series.Finished ? "Новая серия" : Retrying ? "Повтор" : "Подать";

    public string SeriesStatus
    {
        get
        {
            int current = _trial.Active || Retrying ? _series.Completed + 1 : Math.Max(1, _series.Completed);
            string progress = $"{(_series.Finished ? "Итог" : "Подача")} {current}/{_series.Limit}";
            string accuracy = _series.Finished ? $" ({(double)_series.Successes / _series.Limit:P0})" : "";
            return $"{progress} · Принято {_series.Contacts} · В цель {_series.Successes}{accuracy}";
        }
    }

    public string Status => _paused ? "Пауза · выберите «Продолжить»" :
        _trial.PausedForTracking ? "Пауза · верните кисти в поле зрения" :
        Retrying ? "Потерян трекинг · повторите подачу" : _trial.State switch
    {
        ServeState.Countdown when _trial.WaitingForPlatform => "Сведите кисти перед собой · ждём платформу",
        ServeState.Countdown => $"Подача через {Mathf.CeilToInt(_trial.Countdown)} с",
        ServeState.Incoming => "Мяч в полёте",
        ServeState.Rebounded => "Контакт · мяч отбит",
        ServeState.Target => "Попадание в зону",
        ServeState.Outside when !_trial.Landing.HasValue => "Контакт · отскок к игроку",
        ServeState.Outside => "Контакт · мяч вне зоны",
        ServeState.Miss when _trial.StoppedNearPlayer => "Без контакта · мяч остановлен у игрока",
        ServeState.Miss => "Подача без контакта",
        _ => "Выберите «Подать»"
    };
}
