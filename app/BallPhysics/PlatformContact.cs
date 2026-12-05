using System;
using System.Numerics;

namespace VolleyLab.BallPhysics;

public readonly record struct ContactSurface(Vector3 Center, Vector3 Normal, Vector3 Forward)
{
    public const float HalfWidth = 0.105f;
    public const float HalfLength = 0.13f;
    public const float HalfThickness = 0.004f;
    public const float PoseOffset = 0.012f;

    public Vector3 Right => Vector3.Normalize(Vector3.Cross(Forward, Normal));

    public static ContactSurface Create(Vector3 center, Vector3 normal, Vector3 forward)
    {
        normal = Vector3.Normalize(normal);
        forward = Vector3.Normalize(forward - normal * Vector3.Dot(forward, normal));
        return new(center, normal, forward);
    }
}

public readonly record struct BallContact(float Fraction, Vector3 Normal);

public static class PlatformContact
{
    public static bool TrySweep(Vector3 from, Vector3 to, ContactSurface surface, Vector3 movement,
        float radius, out BallContact contact) => TrySweep(from, to, surface, movement, radius,
            new(ContactSurface.HalfWidth, ContactSurface.HalfThickness, ContactSurface.HalfLength), out contact);

    internal static bool TrySweep(Vector3 from, Vector3 to, ContactSurface surface, Vector3 movement,
        float radius, Vector3 halfSize, out BallContact contact)
    {
        contact = default;
        var right = surface.Right;

        // Sweep in the translating platform's frame. Orientation is held for one fixed tick.
        var start = Local(from - surface.Center + movement, right, surface);
        var end = Local(to - surface.Center, right, surface);
        if (Outside(start.X, end.X, halfSize.X + radius) ||
            Outside(start.Y, end.Y, halfSize.Y + radius) ||
            Outside(start.Z, end.Z, halfSize.Z + radius))
            return false;

        var travel = end - start;
        float radiusSquared = radius * radius;
        float firstHit = 0f;
        if (DistanceSquared(start, travel, 0, halfSize) > radiusSquared)
        {
            float hi = 1;
            if (DistanceSquared(start, travel, hi, halfSize) > radiusSquared)
            {
                // Squared distance to the box is convex on the sweep segment.
                float lo = 0;
                for (int i = 0; i < 22; i++)
                {
                    float a = (2 * lo + hi) / 3;
                    float b = (lo + 2 * hi) / 3;
                    if (DistanceSquared(start, travel, a, halfSize) <= DistanceSquared(start, travel, b, halfSize))
                        hi = b;
                    else
                        lo = a;
                }
                hi = (lo + hi) * 0.5f;
                if (DistanceSquared(start, travel, hi, halfSize) > radiusSquared)
                    return false;
            }

            float outside = 0;
            for (int i = 0; i < 16; i++)
            {
                float midpoint = (outside + hi) * 0.5f;
                if (DistanceSquared(start, travel, midpoint, halfSize) <= radiusSquared)
                    hi = midpoint;
                else
                    outside = midpoint;
            }
            firstHit = hi;
        }

        var center = new Vector3(start.X + travel.X * firstHit, start.Y + travel.Y * firstHit,
            start.Z + travel.Z * firstHit);
        var offset = new Vector3(AxisOffset(center.X, halfSize.X),
            AxisOffset(center.Y, halfSize.Y), AxisOffset(center.Z, halfSize.Z));
        float lengthSquared = Dot(offset, offset);
        var localNormal = lengthSquared > 0.000001f
            ? offset / MathF.Sqrt(lengthSquared) : NearestFaceNormal(center, halfSize);
        if (Dot(travel, localNormal) >= 0)
            return false;

        contact = new(firstHit,
            right * localNormal.X + surface.Normal * localNormal.Y + surface.Forward * localNormal.Z);
        return true;
    }

    private static Vector3 NearestFaceNormal(Vector3 p, Vector3 halfSize)
    {
        float x = halfSize.X - MathF.Abs(p.X);
        float y = halfSize.Y - MathF.Abs(p.Y);
        float z = halfSize.Z - MathF.Abs(p.Z);
        if (y <= x && y <= z)
            return Vector3.UnitY * (p.Y < 0 ? -1 : 1);
        if (x <= z)
            return Vector3.UnitX * (p.X < 0 ? -1 : 1);
        return Vector3.UnitZ * (p.Z < 0 ? -1 : 1);
    }

    private static bool Outside(float start, float end, float limit) =>
        (start > limit && end > limit) || (start < -limit && end < -limit);

    private static float AxisOffset(float coordinate, float halfExtent) =>
        coordinate < -halfExtent ? coordinate + halfExtent : coordinate > halfExtent ? coordinate - halfExtent : 0;

    private static float DistanceSquared(Vector3 start, Vector3 travel, float fraction, Vector3 halfSize)
    {
        float x = AxisOffset(start.X + travel.X * fraction, halfSize.X);
        float y = AxisOffset(start.Y + travel.Y * fraction, halfSize.Y);
        float z = AxisOffset(start.Z + travel.Z * fraction, halfSize.Z);
        return x * x + y * y + z * z;
    }

    private static float Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static Vector3 Local(Vector3 delta, Vector3 right, ContactSurface surface) =>
        new(Dot(delta, right), Dot(delta, surface.Normal), Dot(delta, surface.Forward));

    public static Vector3 Bounce(Vector3 incoming, Vector3 normal, Vector3 surfaceVelocity)
    {
        var relative = incoming - surfaceVelocity;
        float closingSpeed = Vector3.Dot(relative, normal);
        if (closingSpeed >= 0)
            return incoming;

        const float restitution = 0.65f;
        const float tangentRetention = 0.62f;
        var tangent = relative - normal * closingSpeed;
        return surfaceVelocity + tangent * tangentRetention - normal * closingSpeed * restitution;
    }
}
