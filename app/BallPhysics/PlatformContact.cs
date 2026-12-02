using System;
using System.Numerics;

namespace VolleyLab.BallPhysics;

public readonly record struct ContactSurface(Vector3 Center, Vector3 Normal, Vector3 Forward)
{
    public const float HalfWidth = 0.105f;
    public const float HalfLength = 0.13f;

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
        float radius, out BallContact contact)
    {
        contact = default;
        var right = surface.Right;
        Vector3 Local(Vector3 d) => new(Vector3.Dot(d, right),
            Vector3.Dot(d, surface.Normal), Vector3.Dot(d, surface.Forward));

        // Sweep in the translating platform's frame. Orientation is held for one fixed tick.
        var start = Local(from - surface.Center + movement);
        var end = Local(to - surface.Center);
        if (start.Y < 0 || end.Y >= start.Y || end.Y > radius ||
            Outside(start.X, end.X, ContactSurface.HalfWidth + radius) ||
            Outside(start.Z, end.Z, ContactSurface.HalfLength + radius))
            return false;

        float plane = Math.Min(1, start.Y / (start.Y - end.Y));
        float first = Math.Max(0, (start.Y - radius) / (start.Y - end.Y));
        float radiusSquared = radius * radius;
        float Distance(float t) => DistanceSquared(Vector3.Lerp(start, end, t));

        // Distance to the rectangle is convex along a segment, including at edges and corners.
        float lo = first;
        float hi = plane;
        for (int i = 0; i < 20; i++)
        {
            float a = (2 * lo + hi) / 3;
            float b = (lo + 2 * hi) / 3;
            if (Distance(a) <= Distance(b))
                hi = b;
            else
                lo = a;
        }
        float minimum = (lo + hi) * 0.5f;
        if (Distance(minimum) > radiusSquared && Distance(plane) > radiusSquared)
            return false;

        lo = first;
        hi = Distance(minimum) <= radiusSquared ? minimum : plane;
        for (int i = 0; i < 16; i++)
        {
            float midpoint = (lo + hi) * 0.5f;
            if (Distance(midpoint) <= radiusSquared)
                hi = midpoint;
            else
                lo = midpoint;
        }

        var offset = OffsetToRectangle(Vector3.Lerp(start, end, hi));
        var world = right * offset.X + surface.Normal * offset.Y + surface.Forward * offset.Z;
        var normal = world.LengthSquared() > 0.000001f ? Vector3.Normalize(world) : surface.Normal;
        if (Vector3.Dot(end - start, offset.LengthSquared() > 0.000001f ? offset : Vector3.UnitY) >= 0)
            return false;
        contact = new(hi, normal);
        return true;
    }

    private static bool Outside(float start, float end, float limit) =>
        Math.Min(start, end) > limit || Math.Max(start, end) < -limit;

    private static float DistanceSquared(Vector3 point) => OffsetToRectangle(point).LengthSquared();

    private static Vector3 OffsetToRectangle(Vector3 point) => new(
        point.X - Math.Clamp(point.X, -ContactSurface.HalfWidth, ContactSurface.HalfWidth),
        point.Y,
        point.Z - Math.Clamp(point.Z, -ContactSurface.HalfLength, ContactSurface.HalfLength));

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
