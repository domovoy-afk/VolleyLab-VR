using System;
using System.Numerics;
using VolleyLab.Calibration;
using VolleyLab.BallPhysics;
using VolleyLab.Tracking;
using VolleyLab.Training;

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
var surface = ContactSurface.Create(new Vector3(0, 1, 0), Vector3.UnitY, -Vector3.UnitZ);
Require(PlatformContact.TrySweep(new(0, 2, 0), new(0, 0, 0), surface, Vector3.Zero, 0.1f, out var face) &&
    MathF.Abs(face.Fraction - 0.448f) < 0.001f && face.Normal.Y > 0.99f, "fast swept contact with platform");
var upright = ContactSurface.Create(new(0, 1, -0.55f), Vector3.UnitZ, Vector3.UnitY);
Require(PlatformContact.TrySweep(new(0, 1.20f, -0.86f), new(0, 1, -0.40f), upright, Vector3.Zero, 0.1f, out var front) &&
    front.Normal.Z < -0.9f, "incoming ball hits the visible front of a steep platform");
Require(PlatformContact.TrySweep(new(-0.35f, 1.04f, 0), new(0, 1.04f, 0), surface, Vector3.Zero, 0.1f, out var side) &&
    side.Normal.X < -0.9f, "parallel approach hits the visible edge");
Require(!PlatformContact.TrySweep(new(0.19f, 2, 0.21f), new(0.19f, 0, 0.21f), surface, Vector3.Zero, 0.1f, out _),
    "outside corner misses even inside expanded rectangle bounds");
Require(PlatformContact.TrySweep(new(0.16f, 2, 0), new(0.16f, 0, 0), surface, Vector3.Zero, 0.1f, out var edge) &&
    edge.Normal.X > 0.4f && edge.Normal.Y > 0.4f, "grazing sphere deflects on the platform edge");
Require(PlatformContact.TrySweep(new(0, 1.4f, 0), new(0, 1.3f, 0), surface with { Center = new(0, 1.25f, 0) },
    new(0, 0.25f, 0), 0.1f, out _), "sweep includes platform translation");
var questFace = new ContactSurface(new(-0.07025091f, 1.4912257f, -0.30815712f),
    new(-0.06598366f, 0.9962321f, 0.056283027f), new(0.06904157f, 0.060829066f, -0.9957576f));
Require(PlatformContact.TrySweep(new(-0.05178483f, 1.7007213f, -0.45132643f), new(-0.05249421f, 1.5937419f, -0.38970077f),
    questFace, questFace.Center - new Vector3(-0.07131302f, 1.491948f, -0.311271f),
    ServeTrial.BallRadius, out var questFaceHit) && questFaceHit.Fraction is > 0.86f and < 0.90f &&
    Vector3.Dot(questFaceHit.Normal, questFace.Normal) > 0.999f, "first Quest trace reaches the upper face");
var questEdge = new ContactSurface(new(0.0074662548f, 1.5100724f, -0.18570358f),
    new(-0.023721574f, 0.9957055f, 0.08948679f), new(0.14214373f, 0.091961846f, -0.9855649f));
Require(PlatformContact.TrySweep(new(0.016062086f, 1.6807644f, -0.383341f), new(0.016279142f, 1.5722361f, -0.32162943f),
    questEdge, questEdge.Center - new Vector3(0.009036768f, 1.5125359f, -0.19268353f),
    ServeTrial.BallRadius, out var questEdgeHit) && questEdgeHit.Fraction is > 0.49f and < 0.51f &&
    questEdgeHit.Normal.Z < -0.3f, "second Quest trace reaches the rounded contact at the front edge");
var bounce = PlatformContact.Bounce(new(1, -4, 0), Vector3.UnitY, Vector3.Zero);
Require(bounce.Y > 0 && bounce.Length() < new Vector3(1, -4, 0).Length(), "stationary platform dissipates energy");
var tiltedNormal = Vector3.Normalize(new Vector3(0, 1, -0.62f));
Require(PlatformContact.Bounce(new(0, -4, 3), tiltedNormal, Vector3.Zero).Z < 0 &&
    PlatformContact.Bounce(new(0, -4, 0), Vector3.UnitY, Vector3.UnitY).Y > bounce.Y,
    "tilt redirects ball and rising platform contributes velocity");
Require(ServeTrial.IsInTarget(ServeTrial.TargetCenter) &&
    !ServeTrial.IsInTarget(ServeTrial.TargetCenter + Vector3.UnitX), "target checks floor distance");

var testHead = new Vector3(0, 1.59f, 0);
var flightTrial = new ServeTrial();
Require(!flightTrial.Start(1.59f, false) && flightTrial.Start(1.59f, true) &&
    !flightTrial.Start(1.59f, true), "serve needs session focus and prevents duplicate starts");
Require(flightTrial.Countdown == 3.25f && MathF.Abs(flightTrial.Position.Z + 4.95f) < 0.001f,
    "serve starts farther away with 3.25 seconds to prepare");
for (int i = 0; i < 120; i++)
    flightTrial.Tick(1f / 60, true, null, testHead);
Require(flightTrial.State == ServeState.Countdown && flightTrial.Position == ServeTrial.Source,
    "ball stays at the source during the first two seconds");
for (int i = 0; i < 100; i++)
    flightTrial.Tick(1f / 60, true, null, testHead);
Require(flightTrial.WaitingForPlatform && flightTrial.Position == ServeTrial.Source,
    "launch waits for a recognized platform after countdown");
var receptionPose = ContactSurface.Create(new(0.24f, 1.28f, -0.6f), tiltedNormal, -Vector3.UnitZ);
for (int i = 0; i < 30; i++)
    flightTrial.Tick(1f / 60, false, receptionPose, testHead);
Require(flightTrial.WaitingForPlatform && flightTrial.Position == ServeTrial.Source,
    "an unavailable pose cannot launch or consume a serve before flight");
flightTrial.Tick(1f / 60, true, receptionPose with { Center = new(0, 1.5f, -0.1f) }, testHead);
Require(flightTrial.WaitingForPlatform, "serve does not aim too close to the player");
flightTrial.Tick(1f / 60, true, receptionPose, testHead);
Require(flightTrial.State == ServeState.Incoming, "ball starts when the player presents a platform");
var frozen = flightTrial.Position;
flightTrial.Tick(1f / 60, false, surface, testHead);
Require(flightTrial.PausedForTracking && flightTrial.Position == frozen, "tracking interruption freezes incoming ball");
for (int i = 0; i < 25; i++)
    flightTrial.Tick(1f / 60, false, surface, testHead);
Require(flightTrial.State == ServeState.TrackingLost && flightTrial.Landing is null, "tracking loss produces no result");
Require(flightTrial.Start(1.59f, true), "new attempt after tracking loss");
for (int i = 0; i < 210 && flightTrial.State == ServeState.Countdown; i++)
    flightTrial.Tick(1f / 60, true, receptionPose, testHead);
Require(flightTrial.State == ServeState.Incoming, "launch at the original platform");
var removed = receptionPose with { Center = receptionPose.Center + Vector3.UnitX * 0.6f };
for (int i = 0; i < 120 && flightTrial.Active; i++)
    flightTrial.Tick(1f / 60, true, removed, testHead);
Require(flightTrial.State == ServeState.Miss, "ball does not follow a platform moved after launch");

Require(flightTrial.Start(1.59f, true), "start contact trial");
bool bounced = false;
for (int i = 0; i < 420 && flightTrial.Active; i++)
{
    flightTrial.Tick(1f / 60, true, receptionPose, testHead);
    bounced |= flightTrial.State == ServeState.Rebounded;
}
Require(bounced && flightTrial.Landing.HasValue &&
    flightTrial.State is ServeState.Target or ServeState.Outside, "off-center platform at a different height bounces and lands on the floor");
flightTrial.Reset();
Require(flightTrial.State == ServeState.Ready && flightTrial.Landing is null, "reset clears the attempt");
var recoveredTrial = new ServeTrial();
Require(recoveredTrial.Start(1.59f, true), "start trial for a newly recognized platform");
for (int i = 0; i < 210 && recoveredTrial.State == ServeState.Countdown; i++)
    recoveredTrial.Tick(1f / 60, true, receptionPose, testHead);
for (int i = 0; i < 90 && recoveredTrial.Position.Z < -1.2f; i++)
    recoveredTrial.Tick(1f / 60, true, null, testHead);
var recoveredPlate = ContactSurface.Create(
    recoveredTrial.Position + new Vector3(0, -ServeTrial.BallRadius - 0.035f, 0.04f),
    Vector3.UnitY, -Vector3.UnitZ);
recoveredTrial.Tick(1f / 60, true, recoveredPlate, testHead);
Require(recoveredTrial.State == ServeState.Rebounded, "first newly valid platform sample can bounce the ball");
var closeTrial = new ServeTrial();
var startPlate = ContactSurface.Create(new(0, 1.23f, -0.36f), Vector3.UnitY, -Vector3.UnitZ);
var closePlate = startPlate with { Center = new Vector3(0, 0.90f, -0.175f) };
Require(closeTrial.Start(1.59f, true), "start near-player reception regression");
for (int i = 0; i < 210 && closeTrial.State == ServeState.Countdown; i++)
    closeTrial.Tick(1f / 60, true, startPlate, testHead);
bool closeBounce = false;
for (int i = 0; i < 120 && closeTrial.Active; i++)
{
    closeTrial.Tick(1f / 60, true, closePlate, testHead);
    closeBounce |= closeTrial.State == ServeState.Rebounded;
}
Require(closeBounce && closeTrial.ContactPoint is { Z: > -0.24f },
    "a low/close green platform can hit within the old cutoff");
var headTrial = new ServeTrial();
Require(headTrial.Start(1.59f, true), "start head clearance regression");
for (int i = 0; i < 210 && headTrial.State == ServeState.Countdown; i++)
    headTrial.Tick(1f / 60, true, startPlate, testHead);
var movedHead = new Vector3(0, 1.6f, -0.55f);
for (int i = 0; i < 120 && headTrial.Active; i++)
    headTrial.Tick(1f / 60, true, null, movedHead);
Require(headTrial.StoppedNearPlayer && headTrial.ContactPoint is null &&
    MathF.Abs(Vector3.Distance(headTrial.Position, movedHead) - 0.275f) < 0.002f,
    "ball stops outside the tracked head before reaching the body plane");
closeTrial.Reset();
Require(closeTrial.ContactPoint is null && !closeTrial.StoppedNearPlayer, "reset clears contact evidence");

var series = new TrainingSeries();
series.Record(ServeState.Rebounded);
series.Record(ServeState.TrackingLost);
Require(series.Completed == 0 && series.Contacts == 0, "an unfinished or interrupted serve adds no score");
series.Record(ServeState.Target);
series.Record(ServeState.Outside);
series.Record(ServeState.Miss);
Require(series.Completed == 3 && series.Contacts == 2 && series.Successes == 1,
    "receptions include both landing outcomes; misses only advance the series");
series.Record(ServeState.Miss);
series.Record(ServeState.Target);
series.Record(ServeState.Target);
Require(series.Finished && series.Completed == 5 && series.Contacts == 3 && series.Successes == 2,
    "series stops counting after its fifth result");
series.Reset();
Require(!series.Finished && series.Completed == 0 && series.Contacts == 0 && series.Successes == 0,
    "reset clears the whole series");
series.Record(BlockState.Rebounded);
series.Record(BlockState.TrackingLost);
Require(series.Completed == 0 && series.Contacts == 0, "an unfinished or interrupted attack does not count");
series.Record(BlockState.Outside);
series.Record(BlockState.Returned);
series.Record(BlockState.Miss);
Require(series.Completed == 3 && series.Contacts == 2 && series.Successes == 1,
    "block scoring distinguishes a contact from a return over the net");
var block = new BlockTrial();
var leftPalm = ContactSurface.Create(new(-0.19f, 1.51f, -0.63f), new(0, 0.18f, -1), Vector3.UnitY);
var rightPalm = leftPalm with { Center = leftPalm.Center with { X = 0.19f } };
block.Start(testHead.Y);
for (int i = 0; i < 220; i++)
    block.Tick(1f / 60, testHead, false, leftPalm, rightPalm, true);
Require(block.WaitingForPalms && block.ApproachProgress == 0, "block waits before the approach for fresh hands");
block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, false);
Require(block.State == BlockState.Waiting, "block waits for the starting pose even with both hands tracked");
block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, true);
Require(block.Approaching && block.Position == block.StrikeOrigin, "the approach precedes the strike");
for (int i = 0; i < 65 && block.State == BlockState.Waiting; i++)
    block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, true);
Require(block.State == BlockState.Incoming && block.Position == block.StrikeOrigin,
    "the attack starts at the strike position when the approach ends");
for (int i = 0; i < 180 && block.Active; i++)
    block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, false);
Require(block.Contact.HasValue && block.State == BlockState.Returned, "a tilted palm returns the ball over the practice net");
block.Start(testHead.Y);
for (int i = 0; i < 220 && block.State == BlockState.Waiting; i++)
    block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, true);
for (int i = 0; i < 30 && block.Active; i++)
    block.Tick(1f / 60, testHead, false, null, null, false);
Require(block.State == BlockState.TrackingLost && block.Contact is null, "lost hand tracking cancels the block without a miss");
block.Start(testHead.Y);
for (int i = 0; i < 220 && block.State == BlockState.Waiting; i++)
    block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, true);
for (int i = 0; i < 180 && block.Active; i++)
    block.Tick(1f / 60, testHead, true,
        leftPalm with { Center = leftPalm.Center + Vector3.UnitX }, rightPalm, false);
Require(block.State == BlockState.Miss && block.Contact is null, "moving valid palms away produces a miss");
var machine = new ServeTrial();
Require(machine.Start(testHead.Y, true, machine: true) && machine.Position.Z < -10,
    "machine serves from behind the far baseline at the normal standing position");
for (int i = 0; i < 510 && machine.Active; i++)
    machine.Tick(1f / 60, true, receptionPose, testHead);
Require(machine.ContactPoint.HasValue, "the longer serve still rebounds from a held reception platform");

var leftServe = new ServeTrial();
var rightServe = new ServeTrial();
leftServe.Start(testHead.Y, true, preparation: 0, machine: true, aimOffset: new(-0.18f, 0));
rightServe.Start(testHead.Y, true, preparation: 0, machine: true, aimOffset: new(0.18f, 0));
for (int i = 0; i < 45; i++)
{
    leftServe.Tick(1f / 60, true, receptionPose, testHead);
    rightServe.Tick(1f / 60, true, receptionPose, testHead);
}
Require(rightServe.Position.X - leftServe.Position.X > 0.1f, "one machine throws distinct left and right trajectories");

series.Configure(3);
series.Record(BlockState.Returned, 0.2f);
series.Record(BlockState.TrackingLost, 0.08f);
series.Record(BlockState.Outside);
series.Record(BlockState.Miss, 0.4f);
Require(series.Finished && series.Limit == 3 && series.MeanReaction is { } mean && MathF.Abs(mean - 0.3f) < 0.001f,
    "custom length and mean reaction ignore interruptions and unmeasurable attempts");

block.Reset();
block.Start(testHead.Y, aimRight: true, preparation: 0);
for (int i = 0; i < 100 && block.State == BlockState.Waiting; i++)
    block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, true);
block.Tick(1f / 60, testHead, true, leftPalm, rightPalm, true);
Require(block.ReactionSeconds is null && block.StrikeOrigin.X > 0, "stationary starting pose is not a reaction to a right attack");
var raisedPalm = rightPalm with { Center = rightPalm.Center + Vector3.UnitY * 0.05f };
block.Tick(1f / 60, testHead, true, leftPalm, raisedPalm, true);
Require(block.ReactionSeconds is { } reaction && MathF.Abs(reaction - 2f / 60) < 0.001f,
    "first tracked movement toward the attack is timed from the strike");
Console.WriteLine($"{passes} checks passed.");
