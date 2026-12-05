using Godot;
using VolleyLab.BallPhysics;
using VolleyLab.Tracking;

namespace VolleyLab.Training;

public partial class BlockDrill : Node3D
{
    private readonly BlockTrial _trial = new();
    private MeshInstance3D _ball = null!;
    private MeshInstance3D _contact = null!;
    private MeshInstance3D _net = null!;
    private MeshInstance3D _tape = null!;
    private MeshInstance3D _leftShape = null!;
    private MeshInstance3D _rightShape = null!;
    private ContactSurface? _left;
    private ContactSurface? _right;
    private Vector3 _head;
    private bool _tracked;
    private float _age;

    public override void _Ready()
    {
        _ball = AddMesh(new SphereMesh { Radius = ServeTrial.BallRadius, Height = 2 * ServeTrial.BallRadius },
            new Color("fff0d6"));
        _contact = AddMesh(new SphereMesh { Radius = 0.028f, Height = 0.056f }, new Color("ff9c40"));
        _net = AddMesh(new BoxMesh(), new Color(0.35f, 0.66f, 0.82f, 0.20f));
        _tape = AddMesh(new BoxMesh { Size = new(2 * BlockTrial.NetHalfWidth, 0.027f, 0.02f) }, new Color("b8e4ff"));
        var palm = new BoxMesh { Size = OpenXrHands.ToGodot(BlockTrial.PalmHalfSize * 2) };
        _leftShape = AddMesh(palm, new Color(0.3f, 1, 0.65f, 0.35f));
        _rightShape = AddMesh(palm, new Color(0.3f, 1, 0.65f, 0.35f));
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

    public void SetActive(bool enabled, Vector3 origin, float headHeight)
    {
        Position = origin;
        Visible = enabled;
        SetPhysicsProcess(enabled);
        Reset();
        InvalidateTracking();
        SetNetHeight(BlockTrial.HeightFor(headHeight));
    }

    private void SetNetHeight(float height)
    {
        ((BoxMesh)_net.Mesh).Size = new(2 * BlockTrial.NetHalfWidth, height, 0.012f);
        _net.Position = new(0, height * 0.5f, BlockTrial.NetZ);
        _tape.Position = new(0, height, BlockTrial.NetZ);
    }

    public void Start(float height)
    {
        _trial.Start(height);
        SetNetHeight(_trial.NetHeight);
    }

    public void Reset() => _trial.Reset();

    public void InvalidateTracking()
    {
        _tracked = false;
        if (_trial.Active)
            _trial.Reset(interrupted: true);
    }

    public void Sample(HandPose left, Vector3?[] leftJoints, HandPose right, Vector3?[] rightJoints,
        Vector3 head, bool reliable)
    {
        _head = head - Position;
        _tracked = reliable && HasPalmJoints(left, leftJoints) && HasPalmJoints(right, rightJoints);
        _age = 0;
        _left = _tracked ? Palm(leftJoints, true) : null;
        _right = _tracked ? Palm(rightJoints, false) : null;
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
        var normal = across.Cross(fingers).Normalized() * (left ? -1 : 1);
        if (normal.Z > -0.5f || fingers.Normalized().Y < 0.55f ||
            Mathf.Abs(center.X - _head.X) > 0.55f || center.Y < _head.Y - 0.31f ||
            center.Y > _head.Y + 0.18f || center.Z is < -0.85f or > -0.36f)
            return null;

        return ContactSurface.Create(OpenXrHands.ToNumerics(center),
            OpenXrHands.ToNumerics(normal), OpenXrHands.ToNumerics(fingers));
    }

    private bool Fresh => _tracked && _age <= 0.06f;

    public override void _PhysicsProcess(double delta)
    {
        _age += (float)delta;
        _trial.Tick((float)delta, OpenXrHands.ToNumerics(_head), Fresh, _left, _right);
        _ball.Visible = _trial.Active;
        _ball.Position = OpenXrHands.ToGodot(_trial.Position);
        _contact.Visible = _trial.Contact.HasValue;
        if (_trial.Contact is { } point)
            _contact.Position = OpenXrHands.ToGodot(point);
        ShowPalm(_leftShape, Fresh ? _left : null);
        ShowPalm(_rightShape, Fresh ? _right : null);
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

    public string PoseStatus => !Fresh ? "Покажите обе кисти" : _left.HasValue && _right.HasValue
        ? "Ладони готовы" : "Ладони к сетке · пальцы вверх";

    public string Status => _trial.Paused ? "Пауза · верните кисти" : _trial.State switch
    {
        BlockState.Waiting when _trial.Countdown > 0 => $"Мяч через {_trial.Countdown} с",
        BlockState.Waiting => "Ждём обе ладони",
        BlockState.Incoming => "Мяч в полёте",
        BlockState.Rebounded => "Контакт · мяч отбит",
        BlockState.Returned => "Блок · мяч вернулся за сетку",
        BlockState.Outside => "Контакт · мяч остался вне зоны блока",
        BlockState.Miss => "Промах · без контакта",
        BlockState.TrackingLost => "Трекинг потерян · можно повторить",
        _ => "Выберите «Пуск»"
    };
}
