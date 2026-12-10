using System;
using System.Numerics;

namespace VolleyLab.BallPhysics;

internal enum BlockState { Ready, Waiting, Incoming, Rebounded, Returned, Outside, Miss, TrackingLost }

internal sealed class BlockTrial
{
    public const float NetZ = -1.15f;
    public const float NetHalfWidth = 1.8f;
    public const float ApproachSeconds = 0.92f;
    public const float StrikeBallOffset = ServeTrial.BallRadius + 0.045f;
    public static readonly Vector3 PalmHalfSize = new(0.055f, 0.012f, 0.085f);
    private static readonly Vector3 Gravity = new(0, -9.81f, 0);
    private Vector3 _velocity;
    private float _countdown;
    private float _lostTime;
    private ContactSurface? _previousLeft;
    private ContactSurface? _previousRight;
    private bool _aimRight;
    private float _flightSeconds;
    private bool _approaching;
    private Vector3 _attackAim;
    private Vector3? _reactionBaseline;
    private float _sinceStrike;
    private Vector2 _responseDirection;
    private bool _contactTimingValid;

    public BlockState State { get; private set; }
    public Vector3 Position { get; private set; }
    public Vector3? Contact { get; private set; }
    public bool AimRight => _aimRight;
    public bool? ContactRight { get; private set; }
    public float? ReactionSeconds { get; private set; }
    public float? ContactSeconds { get; private set; }
    public float NetHeight { get; private set; }
    public Vector3 StrikeOrigin { get; private set; }
    public float ApproachProgress => _approaching ? Math.Clamp(1 - _countdown / ApproachSeconds, 0, 1) : 0;
    internal (float? Left, float? Right, float Stop)? LastSweep { get; private set; }
    public bool Active => State is BlockState.Waiting or BlockState.Incoming or BlockState.Rebounded;
    public bool Paused => _lostTime > 0 && State == BlockState.Incoming;
    public int Countdown => (int)MathF.Ceiling(_countdown);
    public bool WaitingForPalms => State == BlockState.Waiting && !_approaching && _countdown <= ApproachSeconds;
    public bool Approaching => State == BlockState.Waiting && _approaching;
    public static float HeightFor(float headHeight) => Math.Clamp(headHeight - 0.47f, 0.76f, 1.61f);

    public void Start(float height, bool aimRight = false, float preparation = ServeTrial.PreparationSeconds, bool fast = false)
    {
        if (Active || !float.IsFinite(height))
            return;

        NetHeight = HeightFor(height);
        StrikeOrigin = new(aimRight ? 0.78f : -0.78f, Math.Clamp(height + 0.60f, 2.02f, 2.48f), -3.4f);
        Position = StrikeOrigin;
        Contact = null;
        ContactRight = null;
        ReactionSeconds = ContactSeconds = null;
        _reactionBaseline = null;
        _sinceStrike = 0;
        _contactTimingValid = true;
        _countdown = preparation;
        _flightSeconds = fast ? 0.68f : 0.78f;
        _lostTime = 0;
        _previousLeft = _previousRight = null;
        _aimRight = aimRight;
        _approaching = false;
        State = BlockState.Waiting;
    }

    public void Reset(bool interrupted = false)
    {
        State = interrupted && Active ? BlockState.TrackingLost : BlockState.Ready;
        Contact = null;
        ContactRight = null;
        ReactionSeconds = ContactSeconds = null;
        _approaching = false;
    }

    public void ForgetMotion()
    {
        _previousLeft = _previousRight = null;
        _reactionBaseline = null;
        if (State == BlockState.Incoming)
            _contactTimingValid = false;
    }

    public void Tick(float seconds, Vector3 head, bool tracked, ContactSurface? left, ContactSurface? right,
        bool readyToLaunch)
    {
        LastSweep = null;
        if (!Active || seconds is <= 0 or > 0.05f || !float.IsFinite(seconds))
            return;

        if (State == BlockState.Waiting)
        {
            if (!_approaching)
            {
                _countdown = Math.Max(ApproachSeconds, _countdown - seconds);
                if (_countdown > ApproachSeconds || !tracked || !readyToLaunch ||
                    left is not { } l || right is not { } r)
                    return;

                var palm = _aimRight ? r : l;
                _attackAim = palm.Center + palm.Normal * 0.03f;
                _approaching = true;
            }

            _countdown = Math.Max(0, _countdown - seconds);
            if (_countdown > 0)
                return;
            float flight = _flightSeconds;
            _velocity = (_attackAim - Position - Gravity * (0.5f * flight * flight)) / flight;
            _previousLeft = left;
            _previousRight = right;
            var reactingPalm = _aimRight ? right : left;
            if (tracked && reactingPalm is { } hand)
            {
                _reactionBaseline = hand.Center;
                var lateral = Math.Clamp(_attackAim.X - hand.Center.X, -0.12f, 0.12f);
                _responseDirection = Vector2.Normalize(new(lateral, 0.08f));
            }
            State = BlockState.Incoming;
            return;
        }

        if (State == BlockState.Incoming && !tracked)
        {
            ForgetMotion();
            _lostTime += seconds;
            if (_lostTime >= 0.35f)
                State = BlockState.TrackingLost;
            return;
        }

        _lostTime = 0;
        var from = Position;
        var to = from + _velocity * seconds + Gravity * (0.5f * seconds * seconds);
        if (State == BlockState.Incoming)
        {
            var reactingPalm = _aimRight ? right : left;
            if (ReactionSeconds is null && _reactionBaseline is { } baseline && reactingPalm is { } hand)
            {
                var motion = hand.Center - baseline;
                if (Vector2.Dot(new(motion.X, motion.Y), _responseDirection) >= 0.045f)
                    ReactionSeconds = _sinceStrike + seconds;
            }
            float stop = ServeTrial.PlayerStopFraction(from, to, head);
            var leftMotion = Movement(_previousLeft, left, seconds);
            var rightMotion = Movement(_previousRight, right, seconds);
            var first = left is { } l ? Hit(from, to, l, leftMotion) : null;
            var second = right is { } r ? Hit(from, to, r, rightMotion) : null;
            _previousLeft = left;
            _previousRight = right;
            LastSweep = (first?.Fraction, second?.Fraction, Math.Min(stop, 1));
            bool hitLeftFirst = first is { } a && (second is null || a.Fraction <= second.Value.Fraction);
            var earliest = hitLeftFirst ? first : second;
            if (earliest is { } hit && hit.Fraction <= stop)
            {
                Position = Vector3.Lerp(from, to, hit.Fraction);
                Contact = Position - hit.Normal * ServeTrial.BallRadius;
                ContactRight = !hitLeftFirst;
                ContactSeconds = _contactTimingValid ? _sinceStrike + seconds * hit.Fraction : null;
                var motion = hitLeftFirst ? leftMotion : rightMotion;
                _velocity = PlatformContact.Bounce(_velocity + Gravity * (seconds * hit.Fraction),
                    hit.Normal, motion / seconds);
                State = BlockState.Rebounded;
                return;
            }
            if (stop <= 1 || to.Y <= ServeTrial.BallRadius)
            {
                State = BlockState.Miss;
                return;
            }
            _sinceStrike += seconds;
        }
        else
        {
            if (from.Z > NetZ && to.Z <= NetZ)
            {
                var crossing = Vector3.Lerp(from, to, (NetZ - from.Z) / (to.Z - from.Z));
                State = crossing.Y >= NetHeight + ServeTrial.BallRadius && MathF.Abs(crossing.X) <= NetHalfWidth
                    ? BlockState.Returned : BlockState.Outside;
                return;
            }
            if (to.Y <= ServeTrial.BallRadius || ServeTrial.PlayerStopFraction(from, to, head) <= 1)
            {
                State = BlockState.Outside;
                return;
            }
        }

        Position = to;
        _velocity += Gravity * seconds;
    }

    private static Vector3 Movement(ContactSurface? previous, ContactSurface? current, float seconds)
    {
        if (previous is not { } before || current is not { } now)
            return Vector3.Zero;

        var movement = now.Center - before.Center;
        float maxDistance = 3.0f * seconds;
        return movement.LengthSquared() <= maxDistance * maxDistance &&
            Vector3.Dot(before.Normal, now.Normal) >= 0.9f ? movement : Vector3.Zero;
    }

    private static BallContact? Hit(Vector3 from, Vector3 to, ContactSurface palm, Vector3 movement) =>
        PlatformContact.TrySweep(from, to, palm, movement, ServeTrial.BallRadius, PalmHalfSize, out var hit)
            ? hit : null;
}
