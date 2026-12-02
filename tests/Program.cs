using System;
using System.Numerics;
using VolleyLab.Calibration;
using VolleyLab.Tracking;

var l = new HandPose(new(-0.03f, 1.4f, -0.5f), Quaternion.Identity, PoseSource.Optical);
var r = l with { Wrist = new(0.03f, 1.4f, -0.5f) };
var le = new ArmPose(new(-0.14f, 1.35f, -0.24f), PoseSource.Estimated);
var re = new ArmPose(new(0.14f, 1.35f, -0.24f), PoseSource.RuntimeBody);
PlatformPose? Measure(HandPose left, HandPose right) => PlatformDetector.Measure(left, right, le, re, Vector3.UnitX);
int passes = 0;
void Require(bool pass, string name)
{
    if (!pass)
        throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {name}");
    passes++;
}

var joined = Measure(l, r) ?? throw new InvalidOperationException("Valid platform missing");
var profiles = new[] { Profile.From(joined) };
Require(PlatformDetector.Evaluate(joined, profiles, true) == PlatformState.Recognized, "joined");
Require(PlatformDetector.Evaluate(Measure(l, r with { Wrist = new(0.3f, 1.4f, -0.5f) }), profiles, true)
    == PlatformState.Separated, "separated");
Require(PlatformDetector.Evaluate(Measure(default, r), profiles, true) == PlatformState.Unavailable, "tracking loss");
Require(Measure(l with { Wrist = new(float.NaN, 0, 0) }, r) is null, "NaN rejected");
Require(Measure(l with { Source = PoseSource.Controller }, r) is null, "controller rejected");
Require(Measure(l with { Source = PoseSource.Simulated }, r) is null, "mixed sources rejected");
Require(Measure(l with { Source = PoseSource.RuntimeHand }, r) is { },
    "live XR hand without reported source is usable");
Require(Measure(l with { Source = PoseSource.RuntimeHand }, default) is null,
    "unknown source does not mask tracking loss");
Require(MathF.Abs(joined.Normal.Length() - 1) < 0.001f && joined.Normal.Y > 0 && joined.Pitch > 0 &&
    joined.LeftArm == PoseSource.Estimated && joined.RightArm == PoseSource.RuntimeBody, "surface and provenance");
Require(PlatformDetector.Evaluate(joined, profiles, false) == PlatformState.Adjust, "unreliable sample cannot be recognized");
var rotated = Measure(l, r with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.4f) })!.Value;
Require(PlatformDetector.Evaluate(rotated, profiles, true) == PlatformState.Adjust, "wrist rotation matters");
Require(PlatformDetector.Evaluate(rotated, new[] { profiles[0], Profile.From(rotated) }, true)
    == PlatformState.Recognized, "second grip");
var filter = new HandFilter();
filter.Update(l, 0.016f);
Require(filter.Update(default, 0.016f).Source == PoseSource.Unavailable &&
    filter.Update(r, 0.016f) == r, "filter resets on loss");
filter.Update(l, 0.016f);
var jump = l with { Wrist = l.Wrist + Vector3.UnitX };
Require(filter.Update(jump, 0.016f) != jump && filter.MovingTooFast, "single jump filtered");
Require(filter.Update(jump, 0.016f) == jump, "stable pose after jump recovers");
var movingLeft = l with { Wrist = l.Wrist + new Vector3(0, 0, -0.12f) };
var movingRight = r with { Wrist = r.Wrist + new Vector3(0, 0, -0.12f) };
var otherFilter = new HandFilter();
filter.Reset();
filter.Update(l, 0.016f);
otherFilter.Update(r, 0.016f);
var duringMotion = PlatformDetector.Measure(filter.Update(movingLeft, 0.016f),
    otherFilter.Update(movingRight, 0.016f), le, re, Vector3.UnitX);
Require(filter.MovingTooFast && !filter.RejectedJump &&
    PlatformDetector.Evaluate(duringMotion, profiles, true) == PlatformState.Recognized,
    "fast shared motion can still match the calibrated platform");
filter.Update(movingLeft, 0.016f);
Require(!filter.MovingTooFast, "speed is measured between accepted raw samples");

var feedback = new PlatformFeedback();
var apart = joined with { WristDistance = 0.24f };
feedback.Update(joined, PlatformState.Recognized, 0.016f);
var spike = feedback.Update(apart, PlatformState.Separated, 0.016f);
Require(spike.State == PlatformState.Adjust && spike.VisualPose == joined, "brief separation avoids red flicker");
Require(feedback.Update(joined, PlatformState.Recognized, 0.016f).State == PlatformState.Recognized,
    "valid matching pose returns immediately");
feedback.Update(apart, PlatformState.Separated, 0.05f);
var sustained = feedback.Update(apart, PlatformState.Separated, 0.05f);
Require(sustained is { State: PlatformState.Separated, VisualPose: null }, "sustained separation shows red");
feedback.Update(joined, PlatformState.Recognized, 0.016f);
var lost = feedback.Update(null, PlatformState.Unavailable, 0.016f);
Require(lost.State == PlatformState.Unavailable && lost.VisualPose == joined,
    "dropout disables recognition immediately and retains only visual context");
Require(feedback.Update(null, PlatformState.Unavailable, 0.12f).VisualPose is null,
    "visual pose disappears after a prolonged dropout");
feedback.Update(joined, PlatformState.Recognized, 0.016f);
Require(feedback.Update(null, PlatformState.Unavailable, float.NaN).VisualPose is null,
    "invalid timing clears the visual pose");

var capture = new CalibrationCapture();
for (int i = 0; i < 10; i++)
    capture.Add(joined, true, 0.1f);
Require(capture.Add(null, true, 0.1f) is null && capture.Progress == 0, "capture interrupted on loss");
Profile? result = null;
for (int i = 0; i < 16; i++)
    result = capture.Add(joined, true, 0.1f);
Require(result is { IsValid: true }, "capture completes from continuous valid data");
Require(!new Profile(0.5f, 1, 0, Quaternion.Identity).IsValid, "bad persisted profile rejected");
Console.WriteLine($"{passes} checks passed.");
