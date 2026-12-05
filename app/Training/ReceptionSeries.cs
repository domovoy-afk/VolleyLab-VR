using VolleyLab.BallPhysics;

namespace VolleyLab.Training;

internal sealed class ReceptionSeries
{
    public const int Length = 5;

    public int Completed { get; private set; }
    public int Received { get; private set; }
    public int OnTarget { get; private set; }
    public bool Finished => Completed == Length;

    public void Record(ServeState result)
    {
        if (Finished || result is not (ServeState.Target or ServeState.Outside or ServeState.Miss))
            return;

        Completed++;
        if (result is ServeState.Target or ServeState.Outside)
            Received++;
        if (result == ServeState.Target)
            OnTarget++;
    }

    public void Reset()
    {
        Completed = 0;
        Received = 0;
        OnTarget = 0;
    }
}
