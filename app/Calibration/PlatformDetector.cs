using System;
using System.Numerics;
using VolleyLab.Tracking;

namespace VolleyLab.Calibration;

public enum PlatformState { Unavailable, Separated, Adjust, Recognized }

public readonly record struct PlatformPose(float WristDistance, float Symmetry, float Pitch,
    Quaternion RelativeRotation, Vector3 Center, Vector3 Normal, Vector3 Forward, PoseSource LeftArm, PoseSource RightArm);

public readonly record struct Profile(float WristDistance, float Symmetry, float Pitch, Quaternion RelativeRotation)
{
    public bool IsValid => float.IsFinite(WristDistance) && WristDistance is >= 0 and <= 0.19f &&
        float.IsFinite(Symmetry) && Symmetry is >= 0 and <= 1 &&
        float.IsFinite(Pitch) && MathF.Abs(Pitch) <= 1.58f && TrackingMath.IsRotation(RelativeRotation);

    public static Profile From(PlatformPose p) => new(p.WristDistance, p.Symmetry, p.Pitch, p.RelativeRotation);
}

public static class PlatformDetector
{
    public static PlatformPose? Measure(HandPose left, HandPose right, ArmPose leftArm, ArmPose rightArm, Vector3 headRight)
    {
        if (!CompatibleHands(left.Source, right.Source) ||
            leftArm.Source == PoseSource.Unavailable || rightArm.Source == PoseSource.Unavailable ||
            !TrackingMath.IsFinite(left.Wrist) || !TrackingMath.IsFinite(right.Wrist) ||
            !TrackingMath.IsFinite(leftArm.Elbow) || !TrackingMath.IsFinite(rightArm.Elbow) ||
            !TrackingMath.IsFinite(headRight) || !TrackingMath.IsRotation(left.Rotation) ||
            !TrackingMath.IsRotation(right.Rotation))
            return null;

        var leftDirection = left.Wrist - leftArm.Elbow;
        var rightDirection = right.Wrist - rightArm.Elbow;
        if (leftDirection.LengthSquared() < 0.0025f || rightDirection.LengthSquared() < 0.0025f)
            return null;
        leftDirection = Vector3.Normalize(leftDirection);
        rightDirection = Vector3.Normalize(rightDirection);
        var forward = leftDirection + rightDirection;
        var width = rightArm.Elbow - leftArm.Elbow;
        var normal = Vector3.Cross(width, forward);
        if (normal.LengthSquared() < 0.0001f)
            normal = Vector3.Cross(headRight, forward);
        if (normal.LengthSquared() < 0.0001f)
            return null;
        normal = Vector3.Normalize(normal);
        if (normal.Y < 0)
            normal = -normal;
        return new(Vector3.Distance(left.Wrist, right.Wrist),
            Math.Clamp((1 + Vector3.Dot(leftDirection, rightDirection)) * 0.5f, 0, 1),
            MathF.Asin(Math.Clamp(Vector3.Normalize(forward).Y, -1, 1)),
            Quaternion.Normalize(Quaternion.Inverse(left.Rotation) * right.Rotation),
            (left.Wrist + right.Wrist + leftArm.Elbow + rightArm.Elbow) * 0.25f,
            normal, Vector3.Normalize(forward), leftArm.Source, rightArm.Source);
    }

    private static bool CompatibleHands(PoseSource left, PoseSource right)
    {
        if (left == PoseSource.Simulated)
            return right == PoseSource.Simulated;
        return left is PoseSource.Optical or PoseSource.RuntimeHand &&
            right is PoseSource.Optical or PoseSource.RuntimeHand;
    }

    public static PlatformState Evaluate(PlatformPose? pose, ReadOnlySpan<Profile> profiles, bool reliable)
    {
        if (pose is not { } p)
            return PlatformState.Unavailable;
        if (!reliable)
            return PlatformState.Adjust;
        if (p.WristDistance > 0.19f)
            return PlatformState.Separated;
        foreach (var profile in profiles)
        {
            if (profile.IsValid && MathF.Abs(p.WristDistance - profile.WristDistance) <= 0.06f &&
                MathF.Abs(p.Symmetry - profile.Symmetry) <= 0.16f &&
                MathF.Abs(p.Pitch - profile.Pitch) <= 0.42f &&
                MathF.Abs(Quaternion.Dot(p.RelativeRotation, profile.RelativeRotation)) >= 0.91f)
                return PlatformState.Recognized;
        }
        return PlatformState.Adjust;
    }
}

public sealed class PlatformFeedback
{
    private PlatformPose? _lastVisiblePose;
    private float _lossSeconds;
    private float _separatedSeconds;

    public (PlatformState State, PlatformPose? VisualPose) Update(
        PlatformPose? pose, PlatformState measuredState, float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0 || seconds > 0.15f)
        {
            Reset();
            return (PlatformState.Unavailable, null);
        }

        if (measuredState == PlatformState.Unavailable || pose is null)
        {
            _separatedSeconds = 0;
            _lossSeconds += seconds;
            if (_lossSeconds >= 0.12f)
                _lastVisiblePose = null;
            // The retained pose is only a gray visual reference during a brief dropout.
            return (PlatformState.Unavailable, _lastVisiblePose);
        }

        _lossSeconds = 0;
        if (measuredState == PlatformState.Separated)
        {
            _separatedSeconds += seconds;
            if (_separatedSeconds >= 0.09f)
            {
                _lastVisiblePose = null;
                return (PlatformState.Separated, null);
            }
            return (PlatformState.Adjust, _lastVisiblePose);
        }

        _separatedSeconds = 0;
        _lastVisiblePose = pose;
        return (measuredState, pose);
    }

    public void Reset()
    {
        _lastVisiblePose = null;
        _lossSeconds = 0;
        _separatedSeconds = 0;
    }
}

public sealed class CalibrationCapture
{
    private Profile _mean;
    private float _duration;

    public float Progress => Math.Min(1, _duration / 1.5f);

    public Profile? Add(PlatformPose? pose, bool stable, float seconds)
    {
        if (pose is not { } p || !stable || seconds <= 0 || seconds > 0.15f ||
            !float.IsFinite(seconds) || !Profile.From(p).IsValid || p.Symmetry < 0.75f)
        {
            Reset();
            return null;
        }

        if (_duration > 0 && PlatformDetector.Evaluate(p, new[] { _mean }, true) != PlatformState.Recognized)
            Reset();
        var sample = Profile.From(p);
        float weight = seconds / (_duration + seconds);
        var rotation = _duration == 0 ? sample.RelativeRotation :
            Quaternion.Slerp(_mean.RelativeRotation, sample.RelativeRotation, weight);
        _mean = new(_mean.WristDistance + (sample.WristDistance - _mean.WristDistance) * weight,
            _mean.Symmetry + (sample.Symmetry - _mean.Symmetry) * weight,
            _mean.Pitch + (sample.Pitch - _mean.Pitch) * weight, rotation);
        _duration += seconds;
        return Progress >= 1 ? _mean : null;
    }

    public void Reset() => _duration = 0;
}
