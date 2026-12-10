using VolleyLab.BallPhysics;

namespace VolleyLab.Training;

internal sealed class TrainingSeries
{
    public const int Length = 5;
    public const int Minimum = 3;
    public const int Maximum = 10;

    public int Limit { get; private set; } = Length;
    public int Completed { get; private set; }
    public int Contacts { get; private set; }
    public int Successes { get; private set; }
    private int _reactionCount;
    private float _reactionSum;
    public float? MeanReaction => _reactionCount == 0 ? null : _reactionSum / _reactionCount;
    public bool Finished => Completed == Limit;

    public void Record(ServeState result)
    {
        if (result is ServeState.Target or ServeState.Outside or ServeState.Miss)
            RecordResult(result != ServeState.Miss, result == ServeState.Target);
    }

    public void Record(BlockState result, float? reaction = null)
    {
        if (Finished || result is not (BlockState.Returned or BlockState.Outside or BlockState.Miss))
            return;
        RecordResult(result != BlockState.Miss, result == BlockState.Returned);
        if (reaction is > 0 and <= 2f)
        {
            _reactionCount++;
            _reactionSum += reaction.Value;
        }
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
        _reactionCount = 0;
        _reactionSum = 0;
    }

    public void Configure(int attempts)
    {
        Limit = System.Math.Clamp(attempts, Minimum, Maximum);
        Reset();
    }
}
