using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using VolleyLab.BallPhysics;
using VolleyLab.Tracking;
using N = System.Numerics;

namespace VolleyLab.Training;

public partial class BlockDrill : Node3D
{
    private const int TraceCapacity = 300;
    private static readonly JsonSerializerOptions TraceJson = new() { IncludeFields = true };
    private sealed record TraceFrame(float Step, string Before, string After, N.Vector3 BallFrom,
        N.Vector3 BallTo, N.Vector3 Head, ContactSurface? Left, ContactSurface? Right, bool Fresh,
        float? LeftHit, float? RightHit, float? StopFraction);

    private readonly BlockTrial _trial = new();
    private readonly TrainingSeries _series = new();
    private readonly BlockAttacker _attacker = new();
    private readonly BlockAttacker _rightAttacker = new();
    private readonly BlockAttacker _setter = new(setter: true);
    private static readonly Vector3 LeftStrike = new(-0.78f, 2.25f, -3.4f);
    private static readonly Vector3 RightStrike = new(0.78f, 2.25f, -3.4f);
    private static readonly Vector3 SetOrigin = new(0.27f, 2.02f, -4.35f);
    private MeshInstance3D _ball = null!;
    private MeshInstance3D _contact = null!;
    private MeshInstance3D _net = null!;
    private MeshInstance3D _tape = null!;
    private MeshInstance3D _westPost = null!;
    private MeshInstance3D _eastPost = null!;
    private MeshInstance3D _leftShape = null!;
    private MeshInstance3D _rightShape = null!;
    private ContactSurface? _left;
    private ContactSurface? _right;
    private Vector3 _head;
    private float _age;
    private string? _tracePath;
    private Queue<TraceFrame>? _trace;
    private float _recovery;
    private bool _paused;

    public override void _Ready()
    {
        _ball = AddMesh(new SphereMesh { Radius = ServeTrial.BallRadius, Height = 2 * ServeTrial.BallRadius },
            new Color("fff0d6"));
        _ball.Name = "Ball";
        _contact = AddMesh(new SphereMesh { Radius = 0.028f, Height = 0.056f }, new Color("ff9c40"));
        _net = AddMesh(new BoxMesh(), new Color(0.35f, 0.66f, 0.82f, 0.20f));
        _net.MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://Arena/PracticeNet.gdshader") };
        _tape = AddMesh(new BoxMesh { Size = new(2 * BlockTrial.NetHalfWidth, 0.027f, 0.02f) }, new Color("b8e4ff"));
        var post = new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, RadialSegments = 12 };
        _westPost = AddMesh(post, new Color("26767f"));
        _eastPost = AddMesh(post, new Color("26767f"));
        var palm = new BoxMesh { Size = OpenXrHands.ToGodot(BlockTrial.PalmHalfSize * 2) };
        _leftShape = AddMesh(palm, new Color(0.3f, 1, 0.65f, 0.35f));
        _rightShape = AddMesh(palm, new Color(0.3f, 1, 0.65f, 0.35f));
        AddChild(_attacker.Root);
        _rightAttacker.Root.Name = "RightAttacker";
        AddChild(_rightAttacker.Root);
        AddChild(_setter.Root);
        SetActive(false, Vector3.Zero, 1.6f);
    }

    private MeshInstance3D AddMesh(Mesh mesh, Color color)
    {
        var node = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = color.A < 1 ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(node);
        return node;
    }

    public void SetActive(bool enabled, Vector3 origin, float headHeight, int attempts = TrainingSeries.Length)
    {
        Position = origin;
        Visible = enabled;
        SetPhysicsProcess(enabled);
        Reset();
        _series.Configure(attempts);
        InvalidateTracking();
        SetNetHeight(BlockTrial.HeightFor(headHeight));
    }

    private void SetNetHeight(float height)
    {
        ((BoxMesh)_net.Mesh).Size = new(2 * BlockTrial.NetHalfWidth, height, 0.012f);
        _net.Position = new(0, height * 0.5f, BlockTrial.NetZ);
        _tape.Position = new(0, height, BlockTrial.NetZ);
        ((CylinderMesh)_westPost.Mesh).Height = height + 0.06f;
        _westPost.Position = new(-BlockTrial.NetHalfWidth, (height + 0.06f) / 2, BlockTrial.NetZ);
        _eastPost.Position = new(BlockTrial.NetHalfWidth, (height + 0.06f) / 2, BlockTrial.NetZ);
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

    public void Start(float height, string? tracePath, float preparation, bool fast)
    {
        if (_paused || _trial.Active || !float.IsFinite(height))
            return;
        if (_series.Finished)
            _series.Reset();
        _trial.Start(height, aimRight: _series.Completed % 2 == 1, preparation, fast);
        _recovery = 0;
        ResetPlayers();
        SetNetHeight(_trial.NetHeight);
        _tracePath = tracePath;
        _trace = tracePath is null ? null : new(TraceCapacity);
    }

    public void Reset()
    {
        _trial.Reset();
        _paused = false;
        _recovery = 0;
        _series.Reset();
        _trace = null;
        _tracePath = null;
        _ball.Visible = _contact.Visible = false;
        ResetPlayers();
    }

    private void ResetPlayers()
    {
        _attacker.Pose(LeftStrike, 0, 0);
        _rightAttacker.Pose(RightStrike, 0, 0);
        _setter.Pose(SetOrigin, 0, 0, setting: true);
    }

    public void InvalidateTracking()
    {
        _left = _right = null;
        if (_trial.Active)
            _trial.Reset(interrupted: true);
        _trace = null;
        _tracePath = null;
    }

    public void Sample(HandPose left, Vector3?[] leftJoints, HandPose right, Vector3?[] rightJoints,
        Vector3 head, bool reliable)
    {
        _head = head - Position;
        _age = 0;
        _left = reliable && HasPalmJoints(left, leftJoints) ? Palm(leftJoints, true) : null;
        _right = reliable && HasPalmJoints(right, rightJoints) ? Palm(rightJoints, false) : null;
    }

    private static bool HasPalmJoints(HandPose hand, Vector3?[] joints) =>
        hand.Source is (PoseSource.Optical or PoseSource.RuntimeHand or PoseSource.Simulated) &&
        joints[0].HasValue && joints[1].HasValue && joints[7].HasValue &&
        joints[12].HasValue && joints[22].HasValue;

    private ContactSurface? Palm(Vector3?[] joints, bool left)
    {
        var center = joints[0]!.Value - Position;
        var fingers = joints[12]!.Value - joints[1]!.Value;
        var across = joints[7]!.Value - joints[22]!.Value;
        var cross = across.Cross(fingers);
        if (cross.LengthSquared() < 0.000001f)
            return null;

        var normal = cross.Normalized() * (left ? -1 : 1);
        return ContactSurface.Create(OpenXrHands.ToNumerics(center),
            OpenXrHands.ToNumerics(normal), OpenXrHands.ToNumerics(fingers));
    }

    private bool ReadyPalm(ContactSurface? surface) => surface is { } palm &&
        palm.Normal.Z <= -0.5f && palm.Forward.Y >= 0.55f &&
        Mathf.Abs(palm.Center.X - _head.X) <= 0.55f &&
        palm.Center.Y >= _head.Y - 0.31f && palm.Center.Y <= _head.Y + 0.18f &&
        palm.Center.Z is >= -0.85f and <= -0.36f;

    private bool Fresh => _age <= 0.06f && _left.HasValue && _right.HasValue;

    public override void _PhysicsProcess(double delta)
    {
        if (_paused)
            return;
        _age += (float)delta;
        bool fresh = Fresh;
        bool leftReady = ReadyPalm(_left);
        bool rightReady = ReadyPalm(_right);
        var before = _trial.State;
        var from = _trial.Position;
        var head = OpenXrHands.ToNumerics(_head);
        _trial.Tick((float)delta, head, fresh, _left, _right, leftReady && rightReady);
        if (_trial.State != before)
        {
            _series.Record(_trial.State, _trial.ReactionSeconds);
            if (_series.Finished)
                SeriesCompleted?.Invoke(_series);
        }
        if (_trace is not null && _trial.State != BlockState.Waiting)
            TraceStep((float)delta, before, from, head, fresh);

        float approach = _trial.ApproachProgress;
        const float releaseAt = 0.22f;
        _ball.Visible = InFlight || _trial.Paused || _trial.Approaching;
        _ball.Position = OpenXrHands.ToGodot(_trial.Position);
        var strike = OpenXrHands.ToGodot(_trial.StrikeOrigin);
        var attacker = _trial.AimRight ? _rightAttacker : _attacker;
        if (_trial.Approaching)
        {
            _setter.Pose(SetOrigin, Mathf.Min(1, approach / releaseAt), Mathf.Max(0, approach - releaseAt), setting: true);
            float toss = Mathf.Clamp((approach - releaseAt) / (1 - releaseAt), 0, 1);
            var release = SetOrigin - Vector3.Back * BlockTrial.StrikeBallOffset + Vector3.Up * 0.08f;
            _ball.Position = approach < releaseAt ? _setter.HandPosition + Vector3.Up * 0.08f :
                release.Lerp(strike, toss) + Vector3.Up * (0.62f * Mathf.Sin(toss * Mathf.Pi));
            attacker.Pose(strike, approach, 0);
        }
        if (_trial.State is BlockState.Incoming or BlockState.Rebounded or BlockState.Returned or BlockState.Outside or BlockState.Miss)
        {
            if (_recovery < 0.4f)
            {
                attacker.Pose(strike, 1, _recovery);
                _recovery += (float)delta;
            }
        }
        _contact.Visible = _trial.Contact.HasValue;
        if (_trial.Contact is { } point)
            _contact.Position = OpenXrHands.ToGodot(point);
        bool inFlight = _trial.State is BlockState.Incoming or BlockState.Rebounded;
        ShowPalm(_leftShape, fresh && (inFlight || leftReady) ? _left : null);
        ShowPalm(_rightShape, fresh && (inFlight || rightReady) ? _right : null);
    }

    private void TraceStep(float step, BlockState before, N.Vector3 from, N.Vector3 head, bool fresh)
    {
        var trace = _trace!;
        if (trace.Count == TraceCapacity)
            trace.Dequeue();
        var sweep = _trial.LastSweep;
        trace.Enqueue(new(step, before.ToString(), _trial.State.ToString(), from, _trial.Position,
            head, _left, _right, fresh, sweep?.Left, sweep?.Right, sweep?.Stop));
        if (_trial.Active)
            return;

        using var file = FileAccess.Open(_tracePath!, FileAccess.ModeFlags.Write);
        if (file is not null)
            file.StoreString(JsonSerializer.Serialize(new
            {
                Version = ProjectSettings.GetSetting("application/config/version").AsString(),
                RecordedAt = DateTimeOffset.UtcNow,
                _trial.Contact,
                Frames = trace
            }, TraceJson));
        else
            GD.PushWarning("Не удалось записать журнал блока");
        _trace = null;
        _tracePath = null;
    }

    private static void ShowPalm(MeshInstance3D mesh, ContactSurface? surface)
    {
        mesh.Visible = surface.HasValue;
        if (surface is not { } palm)
            return;
        mesh.Position = OpenXrHands.ToGodot(palm.Center);
        mesh.Basis = new Basis(OpenXrHands.ToGodot(palm.Right), OpenXrHands.ToGodot(palm.Normal),
            -OpenXrHands.ToGodot(palm.Forward));
    }

    public string PoseStatus => _trial.ContactRight is { } right ?
        $"{(right ? "Правая" : "Левая")} ладонь" + (_trial.ContactSeconds is { } time ? $" · удар — контакт {time * 1000:F0} мс" : "") :
        !Fresh ? "Покажите обе кисти" :
        _trial.State is BlockState.Incoming or BlockState.Rebounded ? "Ладони отслеживаются" :
        ReadyPalm(_left) && ReadyPalm(_right) ? "Ладони готовы" : "Ладони к сетке · пальцы вверх";

    public string StartLabel => _series.Finished ? "Новая серия" : _trial.State == BlockState.TrackingLost ? "Повтор" :
        !_trial.Active && _series.Completed > 0 ? "Следующая" : "Пуск";

    internal bool InFlight => !_paused && (_trial.State is BlockState.Incoming or BlockState.Rebounded) && !_trial.Paused;
    internal float? SeriesReaction => _series.Finished ? _series.MeanReaction : null;

    public string SeriesStatus
    {
        get
        {
            int current = _trial.Active || _trial.State == BlockState.TrackingLost
                ? _series.Completed + 1 : Math.Max(1, _series.Completed);
            string progress = $"{(_series.Finished ? "Итог" : "Атака")} {current}/{_series.Limit}";
            string accuracy = _series.Finished ? $" ({(double)_series.Successes / _series.Limit:P0})" : "";
            return $"{progress} · Касания {_series.Contacts} · За сетку {_series.Successes}{accuracy}";
        }
    }

    public string Status => _paused ? "Пауза · выберите «Продолжить»" :
        _trial.Paused ? "Пауза · верните кисти" : _trial.State switch
    {
        BlockState.Waiting when _trial.WaitingForPalms => "Ждём обе ладони",
        BlockState.Waiting when _trial.Approaching => "Нападающий разбегается",
        BlockState.Waiting => $"Мяч через {_trial.Countdown} с",
        BlockState.Incoming => "Мяч в полёте",
        BlockState.Rebounded => "Контакт · мяч отбит",
        BlockState.Returned => "Блок · мяч вернулся за сетку",
        BlockState.Outside => "Контакт · мяч остался вне зоны блока",
        BlockState.Miss => "Промах · без контакта",
        BlockState.TrackingLost => "Трекинг потерян · выберите «Повтор»",
        _ => "Выберите «Пуск»"
    };
}
