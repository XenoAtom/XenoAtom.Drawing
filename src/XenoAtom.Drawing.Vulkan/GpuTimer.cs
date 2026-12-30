// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>How long the GPU took for a frame of a <see cref="VulkanRenderer"/>.</summary>
/// <param name="FrameNumber">The <see cref="VulkanRenderer.FrameNumber"/> of the frame.</param>
/// <param name="Time">The time from the first command of the renderer to the end of its last one.</param>
public readonly record struct GpuFrameTime(long FrameNumber, TimeSpan Time);

/// <summary>Measures frames with two timestamps for each, and reads them when the GPU has written them.</summary>
/// <remarks>
/// A query still has the time of an earlier frame until the GPU executes the commands that write it again, and nobody says whether these are ever submitted. So a
/// time only counts if both queries have another one than the last of the same slot. As the commands can be submitted again, the queries are only used for another frame when
/// their recording is released.
/// </remarks>
internal sealed class GpuTimer : IDisposable
{
    /// <summary>How many frames can wait for their times, or keep their recording.</summary>
    internal const int MaxFrames = 16;

    /// <summary>How many times are kept for the caller.</summary>
    internal const int MaxTimes = 64;

    private readonly TimestampQueryPool _queries;
    private readonly Slot[] _slots = new Slot[MaxFrames];
    private readonly GpuFrameTime[] _times = new GpuFrameTime[MaxTimes];
    private int _firstTime;
    private int _timeCount;
    private int _oldest; // The slot that was used least recently
    private int _current = -1;

    /// <summary>Creates the queries.</summary>
    /// <exception cref="GraphicsException">The driver has no timestamps, or no memory.</exception>
    public GpuTimer(GraphicsDevice device) => _queries = device.CreateTimestampQueryPool(2 * MaxFrames);

    /// <summary>Records the time at which a frame begins, unless too many others wait.</summary>
    public void Begin(CommandBuffer commands, long frameNumber)
    {
        Collect();
        _current = -1;
        for (var i = 0; i < MaxFrames; i++)
        {
            var index = (_oldest + i) % MaxFrames;
            if (_slots[index].State == SlotState.Free)
            {
                // After all earlier commands, so what they still have to do does not count. If the frame ends with an exception, the slot stays without a time.
                commands.WriteTimestamp(_queries, (uint)(2 * index), GraphicsPipelineStage.BottomOfPipe);
                ref var slot = ref _slots[index];
                (slot.State, slot.FrameNumber, slot.Recording) = (SlotState.Used, frameNumber, commands.CurrentRecording);
                (_current, _oldest) = (index, (index + 1) % MaxFrames);
                return;
            }
        }
    }

    /// <summary>Records the time at which the frame is complete.</summary>
    public void End(CommandBuffer commands)
    {
        if (_current >= 0)
        {
            commands.WriteTimestamp(_queries, (uint)(2 * _current + 1), GraphicsPipelineStage.BottomOfPipe);
            _slots[_current].State = SlotState.Waiting;
            _current = -1;
        }
    }

    /// <summary>Moves the oldest times to a caller.</summary>
    /// <returns>How many.</returns>
    public int Read(Span<GpuFrameTime> times)
    {
        Collect();
        var count = Math.Min(times.Length, _timeCount);
        for (var i = 0; i < count; i++)
        {
            times[i] = _times[(_firstTime + i) % MaxTimes];
        }
        (_firstTime, _timeCount) = ((_firstTime + count) % MaxTimes, _timeCount - count);
        return count;
    }

    // Finds the times that are there, from the oldest frame on.
    private void Collect()
    {
        for (var i = 0; i < MaxFrames; i++)
        {
            var index = (_oldest + i) % MaxFrames;
            ref var slot = ref _slots[index];
            if (slot.State == SlotState.Free)
            {
                continue;
            }

            // Asked first: if it is released, all of its times are there. Otherwise, the GPU could finish between the two questions, and the time would be lost.
            var isReleased = slot.Recording.IsReleased;
            if (slot.State == SlotState.Waiting && TryGetTime(index, in slot, out var time))
            {
                Add(new(slot.FrameNumber, time));
                slot.State = SlotState.Used;
            }
            if (isReleased)
            {
                // Also without a time: the commands were never submitted.
                (slot.State, slot.Recording) = (SlotState.Free, default);
                slot.LastStart = _queries.TryGetTimestamp((uint)(2 * index), out var start) ? start : slot.LastStart;
                slot.LastEnd = _queries.TryGetTimestamp((uint)(2 * index + 1), out var end) ? end : slot.LastEnd;
            }
        }
    }

    // The end is read first: once it is there, the start before it is too. The other way round, the GPU could draw the whole frame between the two questions, and
    // the start would be the one of an earlier frame. Vulkan does not promise in which order two queries become visible, so an old start is also refused.
    private bool TryGetTime(int index, ref readonly Slot slot, out TimeSpan time)
    {
        time = default;
        if (!_queries.TryGetTimestamp((uint)(2 * index + 1), out var end) || end == slot.LastEnd || !_queries.TryGetTimestamp((uint)(2 * index), out var start) || start == slot.LastStart || end < start)
        {
            return false;
        }
        time = end - start;
        return true;
    }

    private void Add(GpuFrameTime time)
    {
        if (_timeCount == MaxTimes)
        {
            (_firstTime, _timeCount) = ((_firstTime + 1) % MaxTimes, MaxTimes - 1);
        }
        _times[(_firstTime + _timeCount++) % MaxTimes] = time;
    }

    /// <inheritdoc />
    public void Dispose() => _queries.Dispose();

    private enum SlotState : byte
    {
        Free,

        /// <summary>The end is recorded, and nobody has seen its time yet.</summary>
        Waiting,

        /// <summary>There is nothing more to read, but the commands could be submitted again.</summary>
        Used,
    }

    private struct Slot
    {
        public SlotState State;
        public long FrameNumber;
        public RecordingToken Recording;

        /// <summary>The start that the query had before this frame.</summary>
        public TimeSpan? LastStart;

        /// <summary>The end that the query had before this frame.</summary>
        public TimeSpan? LastEnd;
    }
}
