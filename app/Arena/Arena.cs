using System.Collections.Generic;
using Godot;

namespace VolleyLab.Arena;

public partial class Arena : Node3D
{
    private readonly record struct Solid(Vector3 Center, Vector3 Size, Color Color, float Tilt = 0);
    private const float RoofHeight = 11.6f;
    private static readonly Color LowerWall = new("10202e");
    private static readonly Color UpperWall = new("27384e");
    private static readonly Color Girder = new("18283b");
    private static readonly Color Metal = new("445a72");
    private static readonly Color Rail = new("597184");
    private static readonly Color ApronAccent = new("39d9df");
    private static readonly Color WarmAccent = new("eba452");
    private static readonly Color Lamp = new("dcedfd");
    private static readonly Color[] Seats =
    {
        new("24405e"), new("294b64"), new("34637a"), new("2c4a6b"), new("35657c"), new("254c62")
    };

    public override void _Ready()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Arena/ArenaStructure.gdshader") };
        var box = new BoxMesh { Size = Vector3.One, Material = material };
        AddBatch("RoofAndFrame", box, BuildRoof());
        AddBatch("EndStands", box, BuildEndStand());
        AddBatch("WestStands", box, BuildSide(-1));
        AddBatch("EastStands", box, BuildSide(1));
    }

    private static List<Solid> BuildRoof()
    {
        var parts = new List<Solid>
        {
            new(new(0, RoofHeight + 0.2f, 0), new(30, 0.35f, 40), new("152638")),
            new(new(0, 5.7f, 19.8f), new(30, 11.5f, 0.35f), UpperWall),
            new(new(0, 5.7f, -19.8f), new(30, 11.5f, 0.35f), UpperWall)
        };
        for (int bay = -3; bay <= 3; bay++)
        {
            float z = bay * 5.4f;
            parts.Add(new(new(0, 10.1f, z), new(29.5f, 0.20f, 0.24f), Girder));
            parts.Add(new(new(0, 11.25f, z), new(29.5f, 0.24f, 0.30f), Metal));
            for (int section = -6; section <= 6; section++)
            {
                float x = section * 2.2f;
                parts.Add(new(new(x, 10.68f, z), new(0.13f, 1.06f, 0.14f), Metal));
                if (section < 6)
                    parts.Add(new(new(x + 1.1f, 10.68f, z), new(2.42f, 0.11f, 0.14f),
                        Metal, section % 2 == 0 ? 0.46f : -0.46f));
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 4.65f;
                parts.Add(new(new(x, 9.83f, z), new(3.2f, 0.22f, 0.53f), Girder));
                parts.Add(new(new(x, 9.70f, z), new(2.94f, 0.04f, 0.40f), Lamp));
            }
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 6.0f;
            parts.Add(new(new(x, 9.40f, -1.15f), new(0.18f, 0.17f, 25.0f), Girder));
            parts.Add(new(new(x, 9.30f, -1.15f), new(0.075f, 0.034f, 24.7f), ApronAccent));
            float z = -1.15f + side * 12.5f;
            parts.Add(new(new(0, 9.40f, z), new(12.16f, 0.17f, 0.18f), Girder));
            parts.Add(new(new(0, 9.30f, z), new(12.06f, 0.034f, 0.075f), ApronAccent));
            for (int bay = -2; bay <= 2; bay++)
                parts.Add(new(new(x, 9.75f, bay * 5.4f), new(0.045f, 0.71f, 0.045f), Metal));
        }
        for (int span = -2; span <= 2; span++)
            parts.Add(new(new(span * 5.8f, 11.46f, 0), new(0.26f, 0.17f, 39.5f), Girder));
        return parts;
    }

    private static List<Solid> BuildEndStand()
    {
        var parts = new List<Solid>
        {
            new(new(0, 0.68f, -14.55f), new(29.5f, 1.36f, 0.24f), LowerWall),
            new(new(0, 1.33f, -14.40f), new(29.5f, 0.09f, 0.06f), ApronAccent),
            new(new(0, 1.95f, -14.60f), new(29.5f, 0.065f, 0.065f), Rail),
            new(new(0, 6.55f, -19.34f), new(10.7f, 3.58f, 0.26f), LowerWall),
            new(new(0, 4.76f, -19.18f), new(10.7f, 0.07f, 0.07f), ApronAccent),
            new(new(0, 8.34f, -19.18f), new(10.7f, 0.07f, 0.07f), WarmAccent)
        };
        for (int row = 0; row < 5; row++)
        {
            float level = 1.36f + row * 0.38f;
            float z = -15.0f - row * 0.85f;
            parts.Add(new(new(0, level / 2, z), new(29.4f, level, 0.86f), UpperWall));
            for (int seat = -22; seat <= 22; seat++)
            {
                if (seat % 12 is 0 or 1 or -1)
                    continue;
                float x = seat * 0.61f;
                var color = Seats[(seat + 24 + row / 2) % Seats.Length];
                parts.Add(new(new(x, level + 0.22f, z + 0.02f), new(0.44f, 0.08f, 0.40f), color));
                parts.Add(new(new(x, level + 0.39f, z - 0.17f), new(0.44f, 0.32f, 0.09f), color));
            }
        }
        for (int panel = -6; panel <= 6; panel++)
        {
            if (panel is >= -2 and <= 2)
                continue;
            float x = panel * 2.05f;
            parts.Add(new(new(x, 7.35f, -19.57f), new(1.48f, 2.9f, 0.10f), Girder));
            parts.Add(new(new(x, 7.35f, -19.50f), new(1.22f, 2.3f, 0.05f), new("6e95b3")));
            parts.Add(new(new(x, 7.35f, -19.43f), new(0.06f, 2.35f, 0.04f), Girder));
        }
        for (int post = -7; post <= 7; post++)
            parts.Add(new(new(post * 2.02f, 1.64f, -14.60f), new(0.055f, 0.61f, 0.055f), Rail));
        return parts;
    }

    private static List<Solid> BuildSide(int side)
    {
        var parts = new List<Solid>
        {
            new(new(side * 14.85f, 5.7f, 0), new(0.28f, 11.5f, 39.8f), UpperWall),
            new(new(side * 8.67f, 0.70f, 0), new(0.33f, 1.40f, 39.1f), LowerWall),
            new(new(side * 8.48f, 1.35f, 0), new(0.07f, 0.09f, 39.1f), ApronAccent),
            new(new(side * 8.64f, 2.01f, 0), new(0.065f, 0.065f, 39.1f), Rail),
            new(new(side * 14.57f, 5.33f, 0), new(0.23f, 0.15f, 39.4f), WarmAccent)
        };
        for (int bay = -3; bay <= 3; bay++)
        {
            float z = bay * 5.4f;
            parts.Add(new(new(side * 14.56f, 5.4f, z), new(0.46f, 10.73f, 0.28f), Girder));
            parts.Add(new(new(side * 14.29f, 5.95f, z), new(0.055f, 3.1f, 0.065f), ApronAccent));
            parts.Add(new(new(side * 14.62f, 7.7f, z + 1.6f), new(0.13f, 2.75f, 2.9f), Girder));
            for (int pane = 0; pane < 4; pane++)
            {
                float paneZ = z + 0.42f + pane * 0.76f;
                parts.Add(new(new(side * 14.52f, 7.76f, paneZ), new(0.09f, 2.38f, 0.66f), new("7f9dbd")));
                parts.Add(new(new(side * 14.46f, 7.13f, paneZ), new(0.035f, 0.90f, 0.66f), new("4e779c")));
            }
        }
        for (int row = 0; row < 6; row++)
        {
            float level = 1.4f + row * 0.39f;
            float x = side * (9.08f + row * 0.86f);
            parts.Add(new(new(x, level / 2, 0), new(0.87f, level, 39), UpperWall));
            for (int seat = -31; seat <= 31; seat++)
            {
                if (seat % 12 is 0 or 1 or -1)
                    continue;
                float z = seat * 0.61f;
                var color = Seats[(seat + 36 + row / 2) % Seats.Length];
                parts.Add(new(new(x, level + 0.22f, z), new(0.40f, 0.08f, 0.44f), color));
                parts.Add(new(new(x + side * 0.19f, level + 0.39f, z), new(0.09f, 0.32f, 0.44f), color));
            }
        }
        for (int post = -9; post <= 9; post++)
            parts.Add(new(new(side * 8.64f, 1.70f, post * 2.05f), new(0.055f, 0.61f, 0.055f), Rail));
        return parts;
    }

    private void AddBatch(string name, BoxMesh box, List<Solid> parts)
    {
        var batch = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = box,
            InstanceCount = parts.Count
        };
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var basis = new Basis(Vector3.Back, part.Tilt) * Basis.FromScale(part.Size);
            batch.SetInstanceTransform(i, new Transform3D(basis, part.Center));
            batch.SetInstanceColor(i, part.Color);
        }
        AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = batch,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
