using VolleyLab.BallPhysics;

namespace VolleyLab.Training;

internal sealed class TrainingSeries
{
    public const int Length = 5;

    public int Completed { get; private set; }
    public int Contacts { get; private set; }
    public int Successes { get; private set; }
    public bool Finished => Completed == Length;

    public void Record(ServeState result)
    {
        if (result is ServeState.Target or ServeState.Outside or ServeState.Miss)
            RecordResult(result != ServeState.Miss, result == ServeState.Target);
    }

    public void Record(BlockState result)
    {
        if (result is BlockState.Returned or BlockState.Outside or BlockState.Miss)
            RecordResult(result != BlockState.Miss, result == BlockState.Returned);
    }

    private void RecordResult(bool contact, bool success)
    {
        if (Finished)
            return;
        Completed++;
        if (contact)
            Contacts++;
        if (success)
            Successes++;
    }

    public void Reset()
    {
        Completed = 0;
        Contacts = 0;
        Successes = 0;
    }
}
