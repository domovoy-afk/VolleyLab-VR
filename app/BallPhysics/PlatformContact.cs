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
        float radius, out BallContact contact)
    {
        contact = default;
        var right = surface.Right;
        Vector3 Local(Vector3 d) => new(Vector3.Dot(d, right),
            Vector3.Dot(d, surface.Normal), Vector3.Dot(d, surface.Forward));

        // Sweep in the translating platform's frame. Orientation is held for one fixed tick.
        var start = Local(from - surface.Center + movement);
        var end = Local(to - surface.Center);
        if (Outside(start.X, end.X, ContactSurface.HalfWidth + radius) ||
            Outside(start.Y, end.Y, ContactSurface.HalfThickness + radius) ||
            Outside(start.Z, end.Z, ContactSurface.HalfLength + radius))
            return false;

        float radiusSquared = radius * radius;
        float Distance(float t) => OffsetToBox(Vector3.Lerp(start, end, t)).LengthSquared();

        float firstHit = 0;
        if (Distance(0) > radiusSquared)
        {
            float hi = 1;
            if (Distance(hi) > radiusSquared)
            {
                // Squared distance to the box is convex on the sweep segment.
                float lo = 0;
                for (int i = 0; i < 22; i++)
                {
                    float a = (2 * lo + hi) / 3;
                    float b = (lo + 2 * hi) / 3;
                    if (Distance(a) <= Distance(b))
                        hi = b;
                    else
                        lo = a;
                }
                hi = (lo + hi) * 0.5f;
                if (Distance(hi) > radiusSquared)
                    return false;
            }

            float outside = 0;
            for (int i = 0; i < 16; i++)
            {
                float midpoint = (outside + hi) * 0.5f;
                if (Distance(midpoint) <= radiusSquared)
                    hi = midpoint;
                else
                    outside = midpoint;
            }
            firstHit = hi;
        }

        var center = Vector3.Lerp(start, end, firstHit);
        var offset = OffsetToBox(center);
        var localNormal = offset.LengthSquared() > 0.000001f
            ? Vector3.Normalize(offset) : NearestFaceNormal(center);
        if (Vector3.Dot(end - start, localNormal) >= 0)
            return false;

        contact = new(firstHit,
            right * localNormal.X + surface.Normal * localNormal.Y + surface.Forward * localNormal.Z);
        return true;
    }

    private static Vector3 NearestFaceNormal(Vector3 p)
    {
        float x = ContactSurface.HalfWidth - MathF.Abs(p.X);
        float y = ContactSurface.HalfThickness - MathF.Abs(p.Y);
        float z = ContactSurface.HalfLength - MathF.Abs(p.Z);
        if (y <= x && y <= z)
            return Vector3.UnitY * (p.Y < 0 ? -1 : 1);
        if (x <= z)
            return Vector3.UnitX * (p.X < 0 ? -1 : 1);
        return Vector3.UnitZ * (p.Z < 0 ? -1 : 1);
    }

    private static bool Outside(float start, float end, float limit) =>
        Math.Min(start, end) > limit || Math.Max(start, end) < -limit;

    private static Vector3 OffsetToBox(Vector3 point) => new(
        point.X - Math.Clamp(point.X, -ContactSurface.HalfWidth, ContactSurface.HalfWidth),
        point.Y - Math.Clamp(point.Y, -ContactSurface.HalfThickness, ContactSurface.HalfThickness),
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
