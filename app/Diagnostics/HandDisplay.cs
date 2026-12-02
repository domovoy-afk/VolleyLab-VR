using Godot;
using VolleyLab.Tracking;

namespace VolleyLab.Diagnostics;

public sealed class HandDisplay
{
    private static readonly (int, int)[] Connections =
    {
        (1, 2), (2, 3), (3, 4), (4, 5), (1, 6), (6, 7), (7, 8), (8, 9), (9, 10),
        (1, 11), (11, 12), (12, 13), (13, 14), (14, 15), (1, 16), (16, 17), (17, 18),
        (18, 19), (19, 20), (1, 21), (21, 22), (22, 23), (23, 24), (24, 25),
        (6, 11), (11, 16), (16, 21)
    };
    private readonly MeshInstance3D[] _points = new MeshInstance3D[OpenXrHands.JointCount];
    private readonly MeshInstance3D[] _bones = new MeshInstance3D[Connections.Length];
    private readonly StandardMaterial3D _handMaterial = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
    private readonly StandardMaterial3D _armMaterial = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
    private readonly MeshInstance3D _forearm;
    private readonly MeshInstance3D _elbow;

    public HandDisplay(Node3D parent)
    {
        var sphere = new SphereMesh { Radius = 0.007f, Height = 0.014f, RadialSegments = 8, Rings = 4 };
        var rod = new BoxMesh { Size = Vector3.One };
        for (int i = 0; i < _points.Length; i++)
            _points[i] = Add(parent, sphere, _handMaterial);
        _points[(int)XRHandTracker.HandJoint.Wrist].Scale = Vector3.One * 2.2f;
        _points[(int)XRHandTracker.HandJoint.Palm].Scale = Vector3.One * 1.6f;
        for (int i = 0; i < _bones.Length; i++)
            _bones[i] = Add(parent, rod, _handMaterial);
        _forearm = Add(parent, rod, _armMaterial);
        _elbow = Add(parent, sphere, _armMaterial);
        _elbow.Scale = Vector3.One * 2;
    }

    private static MeshInstance3D Add(Node3D parent, Mesh mesh, Material material)
    {
        var visual = new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = material, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(visual);
        return visual;
    }

    public void Show(Vector3?[] joints, HandPose hand, ArmPose arm, Color color)
    {
        _handMaterial.AlbedoColor = color;
        _armMaterial.AlbedoColor = arm.Source == PoseSource.RuntimeBody
            ? new Color("36d8ee") : new Color("b89de8");
        for (int i = 0; i < _points.Length; i++)
        {
            Vector3? point = joints[i];
            _points[i].Visible = point.HasValue;
            if (point is { } position)
                _points[i].Position = position;
        }
        for (int i = 0; i < Connections.Length; i++)
        {
            var (a, b) = Connections[i];
            SetRod(_bones[i], joints[a], joints[b], 0.006f);
        }
        _elbow.Visible = arm.Source != PoseSource.Unavailable;
        if (_elbow.Visible)
            _elbow.Position = OpenXrHands.ToGodot(arm.Elbow);
        Vector3? wrist = hand.Source != PoseSource.Unavailable ? OpenXrHands.ToGodot(hand.Wrist) : null;
        SetRod(_forearm, wrist, _elbow.Visible ? _elbow.Position : null, 0.018f);
    }

    private static void SetRod(Node3D rod, Vector3? from, Vector3? to, float thickness)
    {
        rod.Visible = false;
        if (from is not { } a || to is not { } b)
            return;
        var difference = b - a;
        if (difference.LengthSquared() < 0.000001f)
            return;
        rod.Position = (a + b) * 0.5f;
        rod.Quaternion = new Quaternion(Vector3.Up, difference.Normalized());
        rod.Scale = new Vector3(thickness, difference.Length(), thickness);
        rod.Visible = true;
    }
}
