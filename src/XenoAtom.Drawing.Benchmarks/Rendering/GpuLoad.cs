using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Work for the GPU right before a measured frame. A GPU lowers its clock when it has little to do, or waits for the processor. Without this work,
/// a light frame takes longer than the same pixels in a heavy frame.
/// </summary>
/// <param name="device">The device of our renderer.</param>
/// <param name="layers">How many layers over the whole target it draws.</param>
internal sealed class GpuLoad(GraphicsDevice device, int layers) : IDisposable
{
    private readonly LayerFloor _floor = new(device, Colors.Red.WithAlpha(0.5f), maxLayers: 20);

    /// <summary>Gets or sets the layers for all renderers of this process, so that they have the same load. <see cref="ClockCheck"/> chooses them.</summary>
    public static int Layers { get; set; } = 1;

    /// <summary>Submits the work. The one before must be done.</summary>
    /// <param name="wait">What the GPU waits for before the work.</param>
    /// <param name="signal">What it signals after the work.</param>
    public SubmissionToken Submit(ReadOnlySpan<SemaphoreOperation> wait = default, ReadOnlySpan<SemaphoreOperation> signal = default) => _floor.Submit(layers, wait, signal);

    public void Dispose() => _floor.Dispose();
}
