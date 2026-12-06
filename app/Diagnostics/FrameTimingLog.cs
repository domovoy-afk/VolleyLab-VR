using System;
using Godot;

namespace VolleyLab.Diagnostics;

internal sealed class FrameTimingLog
{
    private const ulong SampleUs = 1_000_000;
    private const int SlowFrameUs = 20_834;
    private const int MaxSamples = 3600;
    private FileAccess? _file;
    private ulong _lastFrame;
    private ulong _elapsed;
    private ulong _flightElapsed;
    private ulong _longest;
    private int _frames;
    private int _flight;
    private int _slow;
    private int _flightSlow;
    private int _samples;
    private string _source = "";

    public bool Enabled => _file is not null;
    public string Status { get; private set; } = "Замер выключен";

    public void Toggle(string path, bool simulated)
    {
        if (Enabled)
        {
            Stop();
            return;
        }

        _file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        _samples = 0;
        Status = Enabled ? "Замер включён" : "Журнал недоступен";
        if (_file is null)
            return;

        _file.StoreLine("utc,source,mode,frames,elapsed_us,max_frame_us,slow_frames,flight_frames,flight_us,flight_slow_frames");
        _file.Flush();
        _source = simulated ? "simulated" : "quest";
    }

    public void Sample(string mode, bool inFlight)
    {
        if (_file is not { } file)
            return;

        ulong now = Time.GetTicksUsec();
        ulong previous = _lastFrame;
        _lastFrame = now;
        if (previous == 0)
            return;

        ulong duration = now - previous;
        _elapsed += duration;
        _longest = Math.Max(_longest, duration);
        _frames++;
        if (inFlight)
        {
            _flight++;
            _flightElapsed += duration;
            if (duration >= SlowFrameUs)
                _flightSlow++;
        }
        if (duration >= SlowFrameUs)
            _slow++;
        if (_elapsed < SampleUs)
            return;

        file.StoreLine(FormattableString.Invariant(
            $"{DateTimeOffset.UtcNow:O},{_source},{mode},{_frames},{_elapsed},{_longest},{_slow},{_flight},{_flightElapsed},{_flightSlow}"));
        file.Flush();
        if (file.GetError() != Error.Ok)
        {
            Stop("Ошибка записи");
            return;
        }

        ResetWindow();
        _lastFrame = now;
        if (++_samples >= MaxSamples)
            Stop("Журнал заполнен");
    }

    public void ResetWindow()
    {
        _lastFrame = _elapsed = _longest = _flightElapsed = 0;
        _frames = _flight = _slow = _flightSlow = 0;
    }

    public void Stop(string status = "Замер выключен")
    {
        _file?.Dispose();
        _file = null;
        ResetWindow();
        Status = status;
    }
}
