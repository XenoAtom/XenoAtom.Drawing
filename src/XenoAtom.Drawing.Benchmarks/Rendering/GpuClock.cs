namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Tells how long the GPU works on a frame, for every library that submits to the same queue. The GPU waits until the whole frame is submitted,
/// so the time in which the processor records it does not count. Right before the frame, it does the work of a <see cref="GpuLoad"/>, which does not
/// count either.
/// </summary>
internal abstract class GpuClock : IDisposable
{
    /// <summary>Gets how long the GPU works on what a function submits, in milliseconds. It is done when this returns.</summary>
    /// <param name="submit">Submits without waiting for the GPU, which would never end.</param>
    public double Measure(Action submit)
    {
        Begin();
        var time = double.NaN;
        try
        {
            submit();
        }
        finally
        {
            time = End(); // Also after an exception, because everything that comes later would wait too
        }
        return time;
    }

    public abstract void Dispose();

    /// <summary>Lets the GPU wait before the next submissions.</summary>
    protected abstract void Begin();

    /// <summary>Lets the GPU go on, waits until it is done, and gets how long it worked since <see cref="Begin"/>.</summary>
    protected abstract double End();
}
