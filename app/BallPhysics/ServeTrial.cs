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
    public static readonly Vector3 TargetCenter = new(0, 0, -3.3f);
    private static readonly Vector3 Gravity = new(0, -9.81f, 0);

    private float _countdown;
    private float _lostTime;
    private Vector3 _velocity;
    private ContactSurface? _previous;

    public ServeState State { get; private set; }
    public Vector3 Position { get; private set; } = Source;
    public Vector3? Landing { get; private set; }
    public bool PausedForTracking => _lostTime > 0 && State is ServeState.Countdown or ServeState.Incoming;
    public bool Active => State is ServeState.Countdown or ServeState.Incoming or ServeState.Rebounded;
    public float Countdown => _countdown;

    public bool Start(float headHeight, bool trackingAvailable)
    {
        if (Active || !trackingAvailable || !float.IsFinite(headHeight))
            return false;

        Position = Source;
        Landing = null;
        _countdown = PreparationSeconds;
        _lostTime = 0;
        _previous = null;
        var reception = new Vector3(0, Math.Clamp(headHeight - 0.46f, 0.63f, 1.40f), -0.48f);
        const float flight = 1.25f;
        _velocity = (reception - Source - Gravity * (0.5f * flight * flight)) / flight;
        State = ServeState.Countdown;
        return true;
    }

    public void Reset()
    {
        State = ServeState.Ready;
        Position = Source;
        Landing = null;
        _previous = null;
        _lostTime = 0;
        _countdown = 0;
    }

    public void Tick(float seconds, bool trackingAvailable, ContactSurface? surface)
    {
        if (!Active || !float.IsFinite(seconds) || seconds <= 0 || seconds > 0.05f)
            return;

        if (State != ServeState.Rebounded && !trackingAvailable)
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
            _previous = surface;
            _countdown -= seconds;
            if (_countdown <= 0)
                State = ServeState.Incoming;
            return;
        }

        var from = Position;
        var to = Advance(from, _velocity, seconds);
        float floor = FloorFraction(from, to);
        float behind = BehindFraction(from, to);
        float limit = Math.Min(floor, behind);
        if (State == ServeState.Incoming && surface is { } current && _previous is { } previous)
        {
            var movement = current.Center - previous.Center;
            float maxMotion = 2.4f * seconds;
            if (movement.LengthSquared() <= maxMotion * maxMotion &&
                Vector3.Dot(previous.Normal, current.Normal) >= 0.93f &&
                PlatformContact.TrySweep(from, to, current, movement, BallRadius, out var hit) &&
                hit.Fraction <= limit)
            {
                float elapsed = seconds * hit.Fraction;
                float remaining = seconds - elapsed;
                var atContact = Advance(from, _velocity, elapsed) + hit.Normal * 0.001f;
                _velocity = PlatformContact.Bounce(_velocity + Gravity * elapsed,
                    hit.Normal, movement / seconds);
                State = ServeState.Rebounded;
                _previous = null;
                FinishStep(atContact, Advance(atContact, _velocity, remaining), remaining);
                return;
            }
        }
        _previous = surface;
        FinishStep(from, to, seconds);
    }

    private void FinishStep(Vector3 from, Vector3 to, float seconds)
    {
        float floor = FloorFraction(from, to);
        float behind = BehindFraction(from, to);
        if (floor <= 1 && floor <= behind)
        {
            Position = Vector3.Lerp(from, to, floor);
            Landing = new(Position.X, 0, Position.Z);
            State = State == ServeState.Incoming ? ServeState.Miss :
                IsInTarget(Landing.Value) ? ServeState.Target : ServeState.Outside;
        }
        else if (behind <= 1)
        {
            Position = Vector3.Lerp(from, to, behind);
            State = State == ServeState.Incoming ? ServeState.Miss : ServeState.Outside;
        }
        else
        {
            Position = to;
            _velocity += Gravity * seconds;
        }
    }

    public static bool IsInTarget(Vector3 point) =>
        Vector2.DistanceSquared(new(point.X, point.Z), new(TargetCenter.X, TargetCenter.Z))
        <= TargetRadius * TargetRadius;

    private static Vector3 Advance(Vector3 from, Vector3 velocity, float seconds) =>
        from + velocity * seconds + Gravity * (0.5f * seconds * seconds);

    private static float FloorFraction(Vector3 from, Vector3 to) =>
        Crossing(from.Y, to.Y, BallRadius, descending: true);

    // Stop near the front of the player's position instead of sending the ball through them.
    private static float BehindFraction(Vector3 from, Vector3 to) =>
        Crossing(from.Z, to.Z, -0.12f, descending: false);

    private static float Crossing(float from, float to, float threshold, bool descending)
    {
        if (descending ? from <= threshold : from >= threshold)
            return 0;
        if (descending ? to > threshold : to < threshold)
            return float.PositiveInfinity;
        return (threshold - from) / (to - from);
    }
}
