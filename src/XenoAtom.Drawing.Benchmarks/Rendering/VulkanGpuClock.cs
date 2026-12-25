using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Timestamps in two command buffers of our own, one before and one after the frame.</summary>
internal sealed class VulkanGpuClock(GraphicsDevice device) : GpuClock
{
    private readonly GraphicsSemaphore _gate = device.CreateSemaphore(new SemaphoreDescription(SemaphoreKind.Timeline));
    private readonly TimestampQueryPool _queries = device.CreateTimestampQueryPool(2);
    private readonly CommandBuffer _before = device.CreateCommandBuffer();
    private readonly CommandBuffer _after = device.CreateCommandBuffer();
    private ulong _frame;

    protected override void Begin()
    {
        Record(_before, 0);
        _frame++;
        device.Submit(new SubmitDescription { CommandBuffers = [_before], WaitSemaphores = [new(_gate, _frame)] });
    }

    protected override double End()
    {
        Record(_after, 1);
        var token = device.Submit(_after);
        _gate.Signal(_frame);
        token.Wait();
        return _queries.TryGetTimestamp(0, out var start) && _queries.TryGetTimestamp(1, out var end) ? (end - start).TotalMilliseconds : double.NaN;
    }

    public override void Dispose()
    {
        _before.Dispose();
        _after.Dispose();
        _queries.Dispose();
        _gate.Dispose();
    }

    // The bottom of the pipe comes after all work that was submitted before.
    private void Record(CommandBuffer commands, uint query)
    {
        commands.Begin(CommandBufferBeginFlags.OneTime);
        commands.WriteTimestamp(_queries, query, GraphicsPipelineStage.BottomOfPipe);
        commands.End();
    }
}
