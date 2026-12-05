using Godot;
using N = System.Numerics;

namespace VolleyLab.Tracking;

public sealed class OpenXrHands
{
    public const int JointCount = 26;
    private static readonly StringName Left = "/user/hand_tracker/left";
    private static readonly StringName Right = "/user/hand_tracker/right";
    private static readonly StringName Body = "/user/body_tracker";
    private const XRHandTracker.HandJointFlags WristFlags =
        XRHandTracker.HandJointFlags.PositionValid | XRHandTracker.HandJointFlags.PositionTracked |
        XRHandTracker.HandJointFlags.OrientationValid | XRHandTracker.HandJointFlags.OrientationTracked;

    public static HandPose Read(bool left, Vector3?[] joints, bool requireTrackedJoints = false)
    {
        if (XRServer.GetTracker(left ? Left : Right) is not XRHandTracker { HasTrackingData: true } tracker)
        {
            System.Array.Clear(joints);
            return default;
        }
        for (int i = 0; i < JointCount; i++)
        {
            var joint = (XRHandTracker.HandJoint)i;
            var required = XRHandTracker.HandJointFlags.PositionValid;
            if (requireTrackedJoints)
                required |= XRHandTracker.HandJointFlags.PositionTracked;
            bool valid = (tracker.GetHandJointFlags(joint) & required) == required;
            var position = valid ? tracker.GetHandJointTransform(joint).Origin : new Vector3(float.NaN, 0, 0);
            joints[i] = position.IsFinite() ? position : null;
        }
        var wristJoint = XRHandTracker.HandJoint.Wrist;
        if ((tracker.GetHandJointFlags(wristJoint) & WristFlags) != WristFlags ||
            joints[(int)wristJoint] is not { } wrist)
            return default;

        var source = tracker.HandTrackingSource switch
        {
            XRHandTracker.HandTrackingSourceEnum.Unobstructed => PoseSource.Optical,
            XRHandTracker.HandTrackingSourceEnum.Controller => PoseSource.Controller,
            XRHandTracker.HandTrackingSourceEnum.Unknown => PoseSource.RuntimeHand,
            _ => PoseSource.Unavailable
        };
        var basis = tracker.GetHandJointTransform(wristJoint).Basis;
        if (!basis.IsFinite() || Mathf.Abs(basis.Determinant()) < 0.01f)
            return default;
        var rotation = basis.Orthonormalized().GetRotationQuaternion();
        return new(ToNumerics(wrist), new N.Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W), source);
    }

    public static ArmPose ReadArm(bool left, HandPose hand, Vector3 head, Vector3 right)
    {
        if (hand.Source == PoseSource.Unavailable)
            return default;
        if (XRServer.GetTracker(Body) is XRBodyTracker { HasTrackingData: true } tracker)
        {
            var joint = left ? XRBodyTracker.Joint.LeftLowerArm : XRBodyTracker.Joint.RightLowerArm;
            const XRBodyTracker.JointFlags flags =
                XRBodyTracker.JointFlags.PositionValid | XRBodyTracker.JointFlags.PositionTracked;
            if ((tracker.GetJointFlags(joint) & flags) == flags)
            {
                var elbow = tracker.GetJointTransform(joint).Origin;
                if (elbow.IsFinite())
                    return new(ToNumerics(elbow), PoseSource.RuntimeBody);
            }
        }
        return TrackingMath.EstimateElbow(hand.Wrist, ToNumerics(head), ToNumerics(right), left);
    }

    public static N.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
    public static Vector3 ToGodot(N.Vector3 v) => new(v.X, v.Y, v.Z);
}
