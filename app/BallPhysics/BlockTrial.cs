using System;
using System.Numerics;

namespace VolleyLab.BallPhysics;

internal enum BlockState { Ready, Waiting, Incoming, Rebounded, Returned, Outside, Miss, TrackingLost }

internal sealed class BlockTrial
{
    public const float NetZ = -1.15f;
    public const float NetHalfWidth = 1.1f;
    public static readonly Vector3 PalmHalfSize = new(0.055f, 0.012f, 0.085f);
    private static readonly Vector3 Gravity = new(0, -9.81f, 0);
    private Vector3 _velocity;
    private float _countdown;
    private float _lostTime;

    public BlockState State { get; private set; }
    public Vector3 Position { get; private set; }
    public Vector3? Contact { get; private set; }
    public float NetHeight { get; private set; }
    public bool Active => State is BlockState.Waiting or BlockState.Incoming or BlockState.Rebounded;
    public bool Paused => _lostTime > 0 && State == BlockState.Incoming;
    public int Countdown => (int)MathF.Ceiling(_countdown);
    public static float HeightFor(float headHeight) => Math.Clamp(headHeight - 0.58f, 0.65f, 1.5f);

    public void Start(float height)
    {
        if (Active || !float.IsFinite(height))
            return;

        NetHeight = HeightFor(height);
        Position = new(0, height + 0.45f, -3.4f);
        Contact = null;
        _countdown = ServeTrial.PreparationSeconds;
        _lostTime = 0;
        State = BlockState.Waiting;
    }

    public void Reset(bool interrupted = false)
    {
        State = interrupted && Active ? BlockState.TrackingLost : BlockState.Ready;
        Contact = null;
    }

    public void Tick(float seconds, Vector3 head, bool tracked, ContactSurface? left, ContactSurface? right)
    {
        if (!Active || seconds is <= 0 or > 0.05f || !float.IsFinite(seconds))
            return;

        if (State == BlockState.Waiting)
        {
            _countdown = Math.Max(0, _countdown - seconds);
            if (_countdown > 0 || !tracked || left is not { } l || right is not { })
                return;

            const float flight = 0.78f;
            Vector3 aim = l.Center + l.Normal * 0.03f;
            _velocity = (aim - Position - Gravity * (0.5f * flight * flight)) / flight;
            State = BlockState.Incoming;
            return;
        }

        if (State == BlockState.Incoming && !tracked)
        {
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
            float stop = ServeTrial.PlayerStopFraction(from, to, head);
            var first = left is { } l ? Hit(from, to, l) : null;
            var second = right is { } r ? Hit(from, to, r) : null;
            var earliest = first is { } a && (second is null || a.Fraction <= second.Value.Fraction) ? first : second;
            if (earliest is { } hit && hit.Fraction <= stop)
            {
                Position = Vector3.Lerp(from, to, hit.Fraction);
                Contact = Position - hit.Normal * ServeTrial.BallRadius;
                _velocity = PlatformContact.Bounce(_velocity + Gravity * (seconds * hit.Fraction),
                    hit.Normal, Vector3.Zero);
                State = BlockState.Rebounded;
                return;
            }
            if (stop <= 1 || to.Y <= ServeTrial.BallRadius)
            {
                State = BlockState.Miss;
                return;
            }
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

    private static BallContact? Hit(Vector3 from, Vector3 to, ContactSurface palm) =>
        PlatformContact.TrySweep(from, to, palm, Vector3.Zero, ServeTrial.BallRadius, PalmHalfSize, out var hit)
            ? hit : null;
}
