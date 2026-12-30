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
/// their recording is released and its times are there, or do not come for some frames.
/// </remarks>
internal sealed class GpuTimer : IDisposable
{
    /// <summary>How many frames can wait for their times, or keep their recording.</summary>
    internal const int MaxFrames = 16;

    /// <summary>For how many frames after the release of its recording a slot still waits for times that are late.</summary>
    internal const int MaxLateFrames = 8;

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

    /// <summary>Gets or sets which slots look as if the driver did not show their times yet, for tests.</summary>
    internal Predicate<int>? IsLate { get; set; }

    /// <summary>Records the time at which a frame begins, unless too many others wait.</summary>
    public void Begin(CommandBuffer commands, long frameNumber)
    {
        Collect(frameNumber - 1);
        _current = -1;
        for (var i = 0; i < MaxFrames; i++)
        {
            var index = (_oldest + i) % MaxFrames;
            if (_slots[index].State == SlotState.Free)
            {
                // After all earlier commands, so what they still have to do does not count. If the frame ends with an exception, the slot stays as it is now.
                commands.WriteTimestamp(_queries, (uint)(2 * index), GraphicsPipelineStage.BottomOfPipe);
                ref var slot = ref _slots[index];
                (slot.State, slot.FrameNumber, slot.Recording, slot.ReleasedAt) = (SlotState.Begun, frameNumber, commands.CurrentRecording, null);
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
    /// <param name="times">Gets the times.</param>
    /// <param name="lastFrame">The number of the last frame, also if it was not measured.</param>
    /// <returns>How many.</returns>
    public int Read(Span<GpuFrameTime> times, long lastFrame)
    {
        Collect(lastFrame);
        var count = Math.Min(times.Length, _timeCount);
        for (var i = 0; i < count; i++)
        {
            times[i] = _times[(_firstTime + i) % MaxTimes];
        }
        (_firstTime, _timeCount) = ((_firstTime + count) % MaxTimes, _timeCount - count);
        return count;
    }

    /// <summary>Gets how many slots no other frame can use now, for tests.</summary>
    internal int GetUsedSlots(long lastFrame)
    {
        Collect(lastFrame);
        return _slots.Count(static slot => slot.State != SlotState.Free);
    }

    // Finds the times that are there, after this frame.
    private void Collect(long lastFrame)
    {
        for (var i = 0; i < MaxFrames; i++)
        {
            ref var slot = ref _slots[i];
            if (slot.State == SlotState.Free)
            {
                continue;
            }

            // Asked first: otherwise, the GPU could finish between the two questions, and a released slot would wait although its times are there.
            var isReleased = slot.Recording.IsReleased;
            if (slot.State != SlotState.Waiting && !isReleased)
            {
                continue;
            }

            // The end is read first: once it is there, the start before it is too. The other way round, the GPU could draw the whole frame between the two
            // questions, and the start would be the one of an earlier frame. Vulkan does not promise in which order two queries become visible, so an old start
            // is also refused.
            var hasEnd = TryGetTimestamp(i, 1, out var end);
            var hasStart = TryGetTimestamp(i, 0, out var start);
            var isNew = hasEnd && hasStart && end != slot.LastEnd && start != slot.LastStart;
            if (slot.State == SlotState.Waiting && isNew && end >= start)
            {
                Add(new(slot.FrameNumber, end - start));
                slot.State = SlotState.Used;
            }
            if (isReleased)
            {
                // Without new times, the commands were never submitted, or the driver shows the times late, as MoltenVK does. Nobody can tell which, so the
                // slot waits for some frames. If it was used at once, a late time would be lost, or count for the next frame. Only a frame that has ended with an
                // exception never gets an end, and its start alone gives no time.
                slot.ReleasedAt ??= lastFrame;
                if (isNew || slot.State == SlotState.Begun || lastFrame - slot.ReleasedAt >= MaxLateFrames)
                {
                    (slot.State, slot.Recording) = (SlotState.Free, default);
                    slot.LastStart = hasStart ? start : slot.LastStart;
                    slot.LastEnd = hasEnd ? end : slot.LastEnd;
                }
            }
        }
    }

    private bool TryGetTimestamp(int index, int query, out TimeSpan time)
    {
        time = default;
        return IsLate?.Invoke(index) != true && _queries.TryGetTimestamp((uint)(2 * index + query), out time);
    }

    // Keeps the times in the order of their frames, also when one comes late.
    private void Add(GpuFrameTime time)
    {
        if (_timeCount == MaxTimes)
        {
            if (time.FrameNumber < _times[_firstTime].FrameNumber)
            {
                return;
            }
            (_firstTime, _timeCount) = ((_firstTime + 1) % MaxTimes, MaxTimes - 1);
        }
        var place = _timeCount++;
        for (; place > 0 && _times[(_firstTime + place - 1) % MaxTimes] is var earlier && earlier.FrameNumber > time.FrameNumber; place--)
        {
            _times[(_firstTime + place) % MaxTimes] = earlier;
        }
        _times[(_firstTime + place) % MaxTimes] = time;
    }

    /// <inheritdoc />
    public void Dispose() => _queries.Dispose();

    private enum SlotState : byte
    {
        Free,

        /// <summary>Only the start is recorded.</summary>
        Begun,

        /// <summary>The end is recorded, and nobody has seen its time yet.</summary>
        Waiting,

        /// <summary>The time was read, but the commands could be submitted again.</summary>
        Used,
    }

    private struct Slot
    {
        public SlotState State;
        public long FrameNumber;
        public RecordingToken Recording;

        /// <summary>The number of the last frame before the recording was first seen as released.</summary>
        public long? ReleasedAt;

        /// <summary>The start that the query had before this frame.</summary>
        public TimeSpan? LastStart;

        /// <summary>The end that the query had before this frame.</summary>
        public TimeSpan? LastEnd;
    }
}
