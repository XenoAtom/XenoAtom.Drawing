using System.Diagnostics;
using System.Globalization;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Raises the clock of the GPU before the turn of a renderer. While the renderer before it keeps the processor busy, the GPU has little to do and
/// lowers its clock, and the next renderer would pay for this. So the GPU repeats a fixed piece of work until it is as fast as it was at its best.
/// </summary>
/// <param name="device">The device of our renderer.</param>
/// <param name="maxSeconds">When to stop waiting.</param>
internal sealed class SteadyClock(GraphicsDevice device, double maxSeconds) : IDisposable
{
    private const double FirstSeconds = 0.5; // The best time is not known yet
    private const double Tolerance = 1.05;
    private const int SteadyCount = 3;

    private readonly VulkanGpuClock _clock = new(device, GpuLoad.Layers);
    private readonly GpuLoad _work = new(device, Math.Max(GpuLoad.Layers / 4, 1));
    private double _best = double.PositiveInfinity;
    private bool _isBestFixed;
    private int _waits;
    private int _failedWaits;

    /// <summary>Waits until the time of the work is steady. The GPU must have nothing else to do.</summary>
    public void Wait()
    {
        var minSeconds = _waits++ == 0 ? Math.Min(FirstSeconds, maxSeconds) : 0;
        List<double> times = [];
        var steady = 0;
        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            var time = _clock.Measure(() => _work.Submit());
            times.Add(time);
            _best = _isBestFixed ? _best : Math.Min(_best, time);
            steady = time <= _best * Tolerance ? steady + 1 : 0;
            var seconds = Stopwatch.GetElapsedTime(start).TotalSeconds;
            if (steady >= SteadyCount && seconds >= minSeconds)
            {
                return;
            }
            if (seconds >= maxSeconds)
            {
                break;
            }
        }

        // A GPU that became warm may never be as fast again. What it does now is the new measure, so that this time is not lost before each turn.
        _failedWaits++;
        (_best, _isBestFixed) = (Spread.Of(times[^Math.Min(times.Count, SteadyCount)..]).Median, true);
    }

    /// <summary>Gets a sentence for the file, or null if the clock was steady each time.</summary>
    public string? GetProblem() => _failedWaits == 0 ? null : string.Create(CultureInfo.InvariantCulture,
        $"The clock of the GPU was not steady again {maxSeconds:F0} s after another renderer, {_failedWaits} of {_waits} times. The numbers after that belong to a lower clock.");

    public void Dispose()
    {
        _clock.Dispose();
        _work.Dispose();
    }
}
