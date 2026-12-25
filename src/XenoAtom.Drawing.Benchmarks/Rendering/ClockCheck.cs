using System.Diagnostics;
using System.Globalization;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Chooses the <see cref="GpuLoad"/>, and tells whether it is enough: the least that is possible must take the same time with four times as much.
/// </summary>
/// <param name="Layers">The value for <see cref="GpuLoad.Layers"/>.</param>
/// <param name="Milliseconds">About how long the load takes.</param>
/// <param name="Normal">The time of a pixel with this load.</param>
/// <param name="Long">The time of a pixel with a load that is <see cref="Factor"/> times as long.</param>
internal sealed record ClockCheck(int Layers, int Milliseconds, LayerTime Normal, LayerTime Long)
{
    private const int Factor = 4;
    private const double MaxDifference = 0.03;
    private static readonly int[] s_milliseconds = [5, 20];

    /// <summary>Gets how much the time of a further layer changes with the longer load. The first layer is not steady enough to tell.</summary>
    public double Difference => Math.Abs(Normal.Further.Median / Long.Further.Median - 1);

    /// <summary>Gets whether the numbers of light frames can be trusted.</summary>
    public bool IsSteady => Difference <= MaxDifference;

    /// <summary>Gets one sentence about the result.</summary>
    public string Summary => string.Create(CultureInfo.InvariantCulture,
        $"The clock of the GPU was {(IsSteady ? "steady" : "NOT steady, also")} with {Milliseconds} ms of work before each frame: {Factor} times as much changes a further layer by {Difference * 100:F1} %.{(IsSteady ? "" : " The numbers of light frames cannot be trusted.")}");

    /// <summary>Measures, and sets <see cref="GpuLoad.Layers"/>. No renderer may exist yet.</summary>
    public static ClockCheck Run(GraphicsDevice device, bool isQuick)
    {
        var layersPerMillisecond = GetLayersPerMillisecond(device);
        ClockCheck? result = null;
        foreach (var milliseconds in s_milliseconds)
        {
            var layers = Math.Max((int)(milliseconds * layersPerMillisecond), 1);
            using var least = PaintStudy.CreateLeast(device);
            using var normalClock = new VulkanGpuClock(device, layers);
            using var longClock = new VulkanGpuClock(device, layers * Factor);
            var times = PaintStudy.MeasureInTurns("The least", [Get(normalClock, milliseconds), Get(longClock, milliseconds * Factor)], isQuick);
            result = new(layers, milliseconds, times[0], times[1]);
            if (result.IsSteady)
            {
                break;
            }

            (string, Func<int, double>) Get(GpuClock clock, int time) => ($"{time.ToString(CultureInfo.InvariantCulture)} ms", count => clock.Measure(() => least.Submit(count)));
        }
        GpuLoad.Layers = result!.Layers;
        return result;
    }

    // At the highest clock, which comes after some time.
    private static double GetLayersPerMillisecond(GraphicsDevice device)
    {
        const int layers = 100;
        const double minTime = 500;
        using var load = new GpuLoad(device, layers);
        var shortest = double.MaxValue;
        var start = Stopwatch.GetTimestamp();
        do
        {
            var loadStart = Stopwatch.GetTimestamp();
            load.Submit().Wait();
            shortest = Math.Min(shortest, Stopwatch.GetElapsedTime(loadStart).TotalMilliseconds);
        }
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < minTime);
        return layers / shortest;
    }
}
