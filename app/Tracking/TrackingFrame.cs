using System;
using System.Numerics;

namespace VolleyLab.Tracking;

public enum PoseSource { Unavailable, Optical, Controller, RuntimeBody, Estimated, Simulated, RuntimeHand }

public readonly record struct ArmPose(Vector3 Elbow, PoseSource Source);
public readonly record struct HandPose(Vector3 Wrist, Quaternion Rotation, PoseSource Source);

public static class TrackingMath
{
    public static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    public static bool IsRotation(Quaternion q) =>
        float.IsFinite(q.LengthSquared()) && MathF.Abs(q.LengthSquared() - 1) < 0.02f;

    public static ArmPose EstimateElbow(Vector3 wrist, Vector3 head, Vector3 right, bool left)
    {
        var shoulder = head + right * (left ? -0.18f : 0.18f) - Vector3.UnitY * 0.24f;
        var reach = wrist - shoulder;
        if (reach.LengthSquared() < 0.0001f)
            return new(shoulder - Vector3.UnitY * 0.26f, PoseSource.Estimated);
        var direction = Vector3.Normalize(reach);
        var bend = -Vector3.UnitY - direction * Vector3.Dot(-Vector3.UnitY, direction);
        if (bend.LengthSquared() < 0.0001f)
            bend = right * (left ? -1 : 1);
        var midpoint = shoulder + direction * MathF.Min(reach.Length() * 0.52f, 0.28f);
        var bendDepth = MathF.Sqrt(MathF.Max(0, 0.28f * 0.28f - Vector3.DistanceSquared(shoulder, midpoint)));
        return new(midpoint + Vector3.Normalize(bend) * bendDepth, PoseSource.Estimated);
    }
}

public sealed class HandFilter
{
    private HandPose _last;
    private Vector3 _lastAcceptedWrist;
    private Vector3? _pendingJump;
    public bool RejectedJump { get; private set; }
    public bool MovingTooFast { get; private set; }

    public HandPose Update(HandPose sample, float seconds)
    {
        MovingTooFast = false;
        RejectedJump = false;
        if (sample.Source == PoseSource.Unavailable || !TrackingMath.IsFinite(sample.Wrist) ||
            !TrackingMath.IsRotation(sample.Rotation))
        {
            Reset();
            return _last;
        }

        if (sample.Source != _last.Source || seconds <= 0 || seconds > 0.15f || !float.IsFinite(seconds))
        {
            _pendingJump = null;
            _last = sample;
            _lastAcceptedWrist = sample.Wrist;
            return sample;
        }
        float distance = Vector3.Distance(_lastAcceptedWrist, sample.Wrist);
        MovingTooFast = distance > 0.24f || distance / seconds > 3.5f;
        if (distance > 0.24f)
        {
            if (_pendingJump is { } previous && Vector3.Distance(previous, sample.Wrist) < 0.025f)
            {
                _last = sample;
                _lastAcceptedWrist = sample.Wrist;
                _pendingJump = null;
                return _last;
            }
            _pendingJump = sample.Wrist;
            RejectedJump = true;
            return _last;
        }
        _pendingJump = null;
        _lastAcceptedWrist = sample.Wrist;
        float weight = 1 - MathF.Exp(-seconds / 0.045f);
        _last = new(Vector3.Lerp(_last.Wrist, sample.Wrist, weight),
            Quaternion.Slerp(_last.Rotation, sample.Rotation, weight), sample.Source);
        return _last;
    }

    public void Reset()
    {
        _last = default;
        _pendingJump = null;
    }
}
