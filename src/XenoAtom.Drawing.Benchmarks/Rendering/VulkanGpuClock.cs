
namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>
/// Timestamps in two command buffers of our own, one before and one after the frame. A timeline has two values for each frame: the processor signals
/// the first one when all is submitted, and the load the second one when it is done.
/// </summary>
/// <param name="device">The device of our renderer.</param>
/// <param name="loadLayers">What <see cref="GpuLoad"/> draws.</param>
internal sealed class VulkanGpuClock(GraphicsDevice device, int loadLayers) : GpuClock
{
    private readonly GraphicsSemaphore _timeline = device.CreateSemaphore(new SemaphoreDescription(SemaphoreKind.Timeline));
    private readonly GpuLoad _load = new(device, loadLayers);
    private readonly TimestampQueryPool _queries = device.CreateTimestampQueryPool(2);
    private readonly CommandBuffer _before = device.CreateCommandBuffer();
    private readonly CommandBuffer _after = device.CreateCommandBuffer();
    private ulong _value;

    protected override void Begin()
    {
        _value += 2;
        _load.Submit([new(_timeline, _value - 1)], [new(_timeline, _value)]);
        Record(_before, 0);
        device.Submit(new SubmitDescription { CommandBuffers = [_before], WaitSemaphores = [new(_timeline, _value)] }); // Also holds the frame after it
    }

    protected override double End()
    {
        Record(_after, 1);
        var token = device.Submit(_after);
        _timeline.Signal(_value - 1);
        token.Wait();
        return GetTime(_queries);
    }

    /// <summary>Gets the time between the two timestamps of a pool, in milliseconds. MoltenVK only has them a moment after the commands are complete.</summary>
    public static double GetTime(TimestampQueryPool queries)
    {
        var (start, end) = (TimeSpan.Zero, TimeSpan.Zero);
        return SpinWait.SpinUntil(() => queries.TryGetTimestamp(0, out start) && queries.TryGetTimestamp(1, out end), 100) ? (end - start).TotalMilliseconds : double.NaN;
    }

    public override void Dispose()
    {
        _before.Dispose();
        _after.Dispose();
        _queries.Dispose();
        _load.Dispose();
        _timeline.Dispose();
    }

    // The bottom of the pipe comes after all work that was submitted before.
    private void Record(CommandBuffer commands, uint query)
    {
        commands.Begin(CommandBufferBeginFlags.OneTime);
        commands.WriteTimestamp(_queries, query, GraphicsPipelineStage.BottomOfPipe);
        commands.End();
    }
}
