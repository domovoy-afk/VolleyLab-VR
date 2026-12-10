using Godot;
using VolleyLab.BallPhysics;

namespace VolleyLab.Training;

internal sealed class BlockAttacker
{
    private readonly MeshInstance3D _shirt;
    private readonly MeshInstance3D _shorts;
    private readonly MeshInstance3D _head;
    private readonly MeshInstance3D _hair;
    private readonly MeshInstance3D _hand;
    private readonly MeshInstance3D[] _upperArms = new MeshInstance3D[2];
    private readonly MeshInstance3D[] _forearms = new MeshInstance3D[2];
    private readonly MeshInstance3D[] _thighs = new MeshInstance3D[2];
    private readonly MeshInstance3D[] _calves = new MeshInstance3D[2];
    private readonly MeshInstance3D[] _shoes = new MeshInstance3D[2];

    public Node3D Root { get; } = new();

    public BlockAttacker(bool setter = false)
    {
        Root.Name = setter ? "Setter" : "Attacker";
        var skin = Material("d09d77");
        var jersey = Material(setter ? "45adba" : "fc8137");
        var navy = Material("203449");
        var white = Material("e7eefa");
        _shirt = Add(new BoxMesh { Size = new(0.44f, 0.49f, 0.25f) }, jersey);
        _shorts = Add(new BoxMesh { Size = new(0.36f, 0.22f, 0.24f) }, navy);
        _head = Add(Sphere(0.10f, 0.245f), skin);
        _hair = Add(Sphere(0.104f, 0.115f), Material("30251e"));
        _hand = Add(Sphere(0.061f, 0.122f), skin);
        _hand.Name = "StrikeHand";
        for (int i = 0; i < 2; i++)
        {
            _upperArms[i] = Add(Limb(0.064f), jersey);
            _forearms[i] = Add(Limb(0.048f), skin);
            _thighs[i] = Add(Limb(0.083f), navy);
            _calves[i] = Add(Limb(0.058f), skin);
            _shoes[i] = Add(new BoxMesh { Size = new(0.14f, 0.105f, 0.25f) }, white);
        }
        _shirt.AddChild(new Label3D
        {
            Text = setter ? "3" : "7", PixelSize = 0.0029f, FontSize = 52, OutlineSize = 0,
            Position = new Vector3(0, 0.03f, 0.128f)
        });
    }

    public Vector3 HandPosition => _hand.Position;

    public void Pose(Vector3 strike, float approach, float recovery, bool setting = false)
    {
        float run = Mathf.SmoothStep(0, 1, approach);
        float jump = Mathf.SmoothStep(0.65f, 1, approach) * (1 - Mathf.SmoothStep(0, 0.34f, recovery));
        float stride = Mathf.Sin(approach * Mathf.Tau * 1.45f) *
            Mathf.SmoothStep(0, 0.18f, approach) * (1 - Mathf.SmoothStep(0.64f, 0.94f, approach));
        float hitSide = strike.X < 0 ? -1 : 1;
        float lift = Mathf.Max(0, strike.Y - 1.94f) * jump;
        Vector3 position = new(strike.X - hitSide * 0.27f, setting ? 0 : lift,
            strike.Z - (setting ? 0.35f : 1.9f - 1.55f * run));
        _shirt.Position = position + Vector3.Up * 1.29f;
        _shorts.Position = position + Vector3.Up * 0.99f;
        _head.Position = position + Vector3.Up * 1.66f;
        _hair.Position = _head.Position + Vector3.Up * 0.074f;
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            var hip = position + new Vector3(side * 0.13f, 0.94f, 0);
            var ankle = position + new Vector3(side * 0.14f, 0.09f + Mathf.Max(0, side * stride) * 0.14f,
                side * stride * 0.35f - jump * 0.09f);
            var knee = (hip + ankle) * 0.5f + Vector3.Back * (0.08f + 0.09f * jump);
            SetLimb(_thighs[i], hip, knee);
            SetLimb(_calves[i], knee, ankle);
            _shoes[i].Position = ankle + new Vector3(0, -0.033f, 0.059f);

            var shoulder = position + new Vector3(side * 0.225f, 1.46f, 0);
            var wrist = position + new Vector3(side * 0.27f, 0.98f, -side * stride * 0.34f + 0.12f);
            if (side == hitSide)
            {
                var windup = position + new Vector3(side * 0.38f, 1.76f, -0.22f);
                wrist = wrist.Lerp(windup, Mathf.SmoothStep(0.45f, 0.78f, approach));
                var strikeHand = strike - Vector3.Back * BlockTrial.StrikeBallOffset;
                wrist = wrist.Lerp(strikeHand, Mathf.SmoothStep(0.80f, 1, approach) *
                    (1 - Mathf.SmoothStep(0, 0.35f, recovery)));
                _hand.Position = wrist;
            }
            var elbow = (shoulder + wrist) * 0.5f + new Vector3(side * 0.055f, 0, -0.055f);
            SetLimb(_upperArms[i], shoulder, elbow);
            SetLimb(_forearms[i], elbow, wrist);
        }
    }

    private MeshInstance3D Add(Mesh mesh, Material material)
    {
        var part = new MeshInstance3D
        {
            Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        Root.AddChild(part);
        return part;
    }

    private static SphereMesh Sphere(float radius, float height) =>
        new() { Radius = radius, Height = height, RadialSegments = 12, Rings = 6 };

    private static CylinderMesh Limb(float radius) =>
        new() { TopRadius = radius * 0.84f, BottomRadius = radius, Height = 1, RadialSegments = 8, Rings = 1 };

    private static StandardMaterial3D Material(string color) =>
        new() { AlbedoColor = new Color(color), Roughness = 0.87f };

    private static void SetLimb(MeshInstance3D part, Vector3 from, Vector3 to)
    {
        var direction = to - from;
        part.Transform = new Transform3D(new Basis(new Quaternion(Vector3.Up, direction.Normalized()))
            * Basis.FromScale(new Vector3(1, direction.Length(), 1)), (from + to) * 0.5f);
    }
}
