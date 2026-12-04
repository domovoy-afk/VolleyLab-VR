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
        N.Vector3 Head, ContactSurface? Platform, string PoseState, bool Fresh, float SampleAge);

    private readonly ServeTrial _trial = new();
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

    public override void _Ready()
    {
        _ball = GetNode<MeshInstance3D>("Ball");
        _shadow = GetNode<MeshInstance3D>("BallShadow");
        _landing = GetNode<MeshInstance3D>("Landing");
        _contact = GetNode<MeshInstance3D>("Contact");
        GetNode<Node3D>("Target").Position = OpenXrHands.ToGodot(ServeTrial.TargetCenter);
        GetNode<Node3D>("Source").Position = OpenXrHands.ToGodot(ServeTrial.Source);
        SetActive(false, Vector3.Zero);
    }

    public void SetActive(bool enabled, Vector3 startPosition)
    {
        Position = startPosition with { Y = 0 };
        Clear();
        Visible = enabled;
        SetPhysicsProcess(enabled);
    }

    public void Clear()
    {
        _trial.Reset();
        _surface = null;
        _poseState = PlatformState.Unavailable;
        _trackingAvailable = false;
        _sampleAge = 0;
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

    public void Serve(float headHeight, string? tracePath)
    {
        if (!_trial.Start(headHeight, Fresh))
            return;
        _tracePath = tracePath;
        _trace = tracePath is null ? null : new(TraceCapacity);
        _droppedFrames = 0;
    }

    private bool Fresh => _trackingAvailable && _sampleAge <= 0.06f;

    public override void _PhysicsProcess(double delta)
    {
        _sampleAge += (float)delta;
        bool fresh = Fresh;
        var before = _trial.State;
        var collider = fresh && _poseState == PlatformState.Recognized ? _surface : null;
        _trial.Tick((float)delta, fresh, collider, _headPosition);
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
        trace.Enqueue(new(step, before.ToString(), _trial.State.ToString(), _trial.Position,
            _headPosition, _surface, _poseState.ToString(), fresh, _sampleAge));
        if (_trial.Active)
            return;

        using var file = FileAccess.Open(_tracePath!, FileAccess.ModeFlags.Write);
        if (file is not null)
            file.StoreString(JsonSerializer.Serialize(new
            {
                Version = ProjectSettings.GetSetting("application/config/version").AsString(),
                RecordedAt = DateTimeOffset.UtcNow,
                DroppedFrames = _droppedFrames,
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

    public string Status => _trial.PausedForTracking ? "Пауза · верните кисти в поле зрения" : _trial.State switch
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
        ServeState.TrackingLost => "Попытка прервана · потерян трекинг",
        _ => "Выберите «Подать»"
    };
}
