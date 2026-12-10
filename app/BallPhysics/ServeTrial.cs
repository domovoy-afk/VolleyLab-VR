using System;
using System.Numerics;

namespace VolleyLab.BallPhysics;

public enum ServeState { Ready, Countdown, Incoming, Rebounded, Target, Outside, Miss, TrackingLost }

public sealed class ServeTrial
{
    public const float BallRadius = 0.105f;
    public const float PreparationSeconds = 3.25f;
    public const float TargetRadius = 0.9f;
    public static readonly Vector3 Source = new(0, 2.15f, -4.95f);
    public static readonly Vector3 MachineSource = new(0, 2.15f, -10.8f);
    public static readonly Vector3 TargetCenter = new(0, 0, -3.3f);
    public static readonly Vector3 MachineTarget = new(0, 0, -5.2f);
    private const float HeadGuardRadius = BallRadius + 0.17f;
    private static readonly Vector3 Gravity = new(0, -9.81f, 0);

    private float _countdown;
    private float _flightSeconds;
    private float _headHeight;
    private float _lostTime;
    private Vector3 _velocity;
    private ContactSurface? _previous;
    private bool _machine;
    private Vector2 _aimOffset;

    public ServeState State { get; private set; }
    public Vector3 Position { get; private set; } = Source;
    public Vector3? Landing { get; private set; }
    public Vector3? ContactPoint { get; private set; }
    public bool StoppedNearPlayer { get; private set; }
    internal (float? Hit, float Limit)? LastSweep { get; private set; }
    public bool PausedForTracking => _lostTime > 0 && State == ServeState.Incoming;
    public bool Active => State is ServeState.Countdown or ServeState.Incoming or ServeState.Rebounded;
    public float Countdown => _countdown;
    public bool WaitingForPlatform => State == ServeState.Countdown && _countdown == 0;

    public bool Start(float headHeight, bool sessionFocused, float preparation = PreparationSeconds,
        bool fast = false, bool machine = false, Vector2 aimOffset = default)
    {
        if (Active || !sessionFocused || !float.IsFinite(headHeight))
            return false;

        Position = machine ? MachineSource : Source;
        _machine = machine;
        _aimOffset = aimOffset;
        Landing = null;
        ContactPoint = null;
        StoppedNearPlayer = false;
        _countdown = preparation;
        _flightSeconds = machine ? (fast ? 1.27f : 1.55f) : (fast ? 0.98f : 1.25f);
        _lostTime = 0;
        _previous = null;
        _headHeight = headHeight;
        State = ServeState.Countdown;
        return true;
    }

    public void Reset()
    {
        State = ServeState.Ready;
        Position = Source;
        Landing = null;
        ContactPoint = null;
        StoppedNearPlayer = false;
        _previous = null;
        _lostTime = 0;
        _countdown = 0;
    }

    internal void ForgetMotion() => _previous = null;

    public void Tick(float seconds, bool trackingAvailable, ContactSurface? surface, Vector3 headPosition)
    {
        LastSweep = null;
        if (!Active || !float.IsFinite(seconds) || seconds <= 0 || seconds > 0.05f)
            return;

        if (State == ServeState.Incoming && !trackingAvailable)
        {
            _previous = null;
            _lostTime += seconds;
            if (_lostTime >= 0.35f)
                State = ServeState.TrackingLost;
            return;
        }

        _lostTime = 0;
        if (State == ServeState.Countdown)
        {
            _countdown = Math.Max(0, _countdown - seconds);
            if (_countdown == 0 && trackingAvailable && surface is { } platform && IsInReceptionArea(platform.Center))
            {
                // Aim at the detected platform once. From here the ball follows its own trajectory.
                float flight = _flightSeconds;
                var reception = platform.Center + platform.Normal * (BallRadius * 0.35f);
                if (_aimOffset.X != 0)
                    reception.X = Math.Clamp(reception.X + _aimOffset.X, -0.45f, 0.45f);
                if (_aimOffset.Y != 0)
                    reception.Y = Math.Clamp(reception.Y + _aimOffset.Y, 0.50f, _headHeight - 0.17f);
                _velocity = (reception - Position - Gravity * (0.5f * flight * flight)) / flight;
                _previous = platform;
                State = ServeState.Incoming;
            }
            return;
        }

        var from = Position;
        var to = Advance(from, _velocity, seconds);
        if (State == ServeState.Incoming && surface is { } current)
        {
            var movement = Vector3.Zero;
            if (_previous is { } previous)
            {
                var delta = current.Center - previous.Center;
                float maxMotion = 2.4f * seconds;
                if (delta.LengthSquared() <= maxMotion * maxMotion &&
                    Vector3.Dot(previous.Normal, current.Normal) >= 0.93f)
                    movement = delta;
            }
            float limit = Math.Min(1, Math.Min(FloorFraction(from, to), PlayerStopFraction(from, to, headPosition)));
            bool collided = PlatformContact.TrySweep(from, to, current, movement, BallRadius, out var hit);
            LastSweep = (collided ? hit.Fraction : null, limit);
            if (collided && hit.Fraction <= limit)
            {
                float elapsed = seconds * hit.Fraction;
                float remaining = seconds - elapsed;
                var centerAtImpact = Vector3.Lerp(from, to, hit.Fraction);
                ContactPoint = centerAtImpact - hit.Normal * BallRadius;
                var atContact = centerAtImpact + hit.Normal * 0.001f;
                _velocity = PlatformContact.Bounce(_velocity + Gravity * elapsed,
                    hit.Normal, movement / seconds);
                State = ServeState.Rebounded;
                _previous = null;
                FinishStep(atContact, Advance(atContact, _velocity, remaining), remaining, headPosition);
                return;
            }
        }
        _previous = surface;
        FinishStep(from, to, seconds, headPosition);
    }

    private void FinishStep(Vector3 from, Vector3 to, float seconds, Vector3 headPosition)
    {
        float floor = FloorFraction(from, to);
        float behind = PlayerStopFraction(from, to, headPosition);
        if (floor <= 1 && floor <= behind)
        {
            Position = Vector3.Lerp(from, to, floor);
            Landing = new(Position.X, 0, Position.Z);
            State = State == ServeState.Incoming ? ServeState.Miss :
                IsInTarget(Landing.Value, _machine) ? ServeState.Target : ServeState.Outside;
        }
        else if (behind <= 1)
        {
            Position = Vector3.Lerp(from, to, behind);
            StoppedNearPlayer = true;
            State = State == ServeState.Incoming ? ServeState.Miss : ServeState.Outside;
        }
        else
        {
            Position = to;
            _velocity += Gravity * seconds;
        }
    }

    private bool IsInReceptionArea(Vector3 center) =>
        MathF.Abs(center.X) <= 0.45f &&
        center.Y >= 0.55f && center.Y <= Math.Min(_headHeight - 0.17f, 1.60f) &&
        center.Z is >= -0.95f and <= -0.33f;

    public static bool IsInTarget(Vector3 point, bool machine = false)
    {
        var center = machine ? MachineTarget : TargetCenter;
        return Vector2.DistanceSquared(new(point.X, point.Z), new(center.X, center.Z))
            <= TargetRadius * TargetRadius;
    }

    private static Vector3 Advance(Vector3 from, Vector3 velocity, float seconds) =>
        from + velocity * seconds + Gravity * (0.5f * seconds * seconds);

    private static float FloorFraction(Vector3 from, Vector3 to) =>
        Crossing(from.Y, to.Y, BallRadius, descending: true);

    internal static float PlayerStopFraction(Vector3 from, Vector3 to, Vector3 head)
    {
        // Below the face, keep the reception space clear up to the front of the player.
        float playerPlane = Crossing(from.Z, to.Z, head.Z - BallRadius, descending: false);
        var start = from - head;
        float distanceSquared = start.LengthSquared() - HeadGuardRadius * HeadGuardRadius;
        if (distanceSquared <= 0)
            return 0;

        var delta = to - from;
        float lengthSquared = delta.LengthSquared();
        float heading = Vector3.Dot(start, delta);
        float discriminant = heading * heading - lengthSquared * distanceSquared;
        if (heading >= 0 || discriminant < 0)
            return playerPlane;

        float face = distanceSquared / (-heading + MathF.Sqrt(discriminant));
        return Math.Min(face, playerPlane);
    }

    private static float Crossing(float from, float to, float threshold, bool descending)
    {
        if (descending ? from <= threshold : from >= threshold)
            return 0;
        if (descending ? to > threshold : to < threshold)
            return float.PositiveInfinity;
        return (threshold - from) / (to - from);
    }
}
