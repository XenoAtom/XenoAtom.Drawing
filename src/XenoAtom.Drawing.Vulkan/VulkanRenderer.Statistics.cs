// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

public sealed partial class VulkanRenderer
{
    private FrameCounters? _counters;
    private GpuTimer? _gpuTimer;
    private bool _hasNoTimestamps;

    // What was thrown out together with a tile cache that is gone.
    private long _removedShapes;

    /// <summary>Gets the number of the last frame: 1 for the first call that draws a picture with this renderer, and 0 before it.</summary>
    /// <remarks>
    /// Read it after a call to know which <see cref="GpuFrameTime"/> belongs to it. What draws into a new bitmap or a <see cref="DrawingSurface"/> is a frame
    /// too. A surface can need several for a recording with many blend modes. A call that throws before it begins to draw, such as for a wrong argument, is none.
    /// </remarks>
    public long FrameNumber { get; private set; }

    /// <summary>Gets or sets whether each frame fills <see cref="LastStatistics"/>. At first, it does not, and then a frame takes as long as if this did not exist.</summary>
    /// <remarks>Set it between two frames. The numbers change no pixel, and to collect them allocates nothing.</remarks>
    public bool CollectsStatistics
    {
        get => _counters is not null;
        set
        {
            if (value != CollectsStatistics)
            {
                _counters = value ? new(Removals) : null;
            }
        }
    }

    /// <summary>
    /// Gets what the last frame did, or <see langword="null"/> without <see cref="CollectsStatistics"/>, before the first frame, or if an exception has ended the last one.
    /// </summary>
    /// <remarks>The renderer replaces them with the next frame. They are complete when the commands are recorded, before the GPU draws them.</remarks>
    public RenderStatistics? LastStatistics => _counters?.Last;

    /// <summary>Gets whether the GPU and its driver can measure times, so that <see cref="MeasuresGpuTime"/> can be set.</summary>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="GraphicsDeviceLostException">The device is lost.</exception>
    public bool CanMeasureGpuTime
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_gpuTimer is null && !_hasNoTimestamps)
            {
                try
                {
                    _gpuTimer = _objects.Add(new GpuTimer(_device));
                }
                catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
                {
                    _hasNoTimestamps = true;
                }
            }
            return _gpuTimer is not null;
        }
    }

    /// <summary>Gets or sets whether the GPU measures how long it takes for each frame, for <see cref="ReadGpuTimes"/>. At first, it does not.</summary>
    /// <remarks>
    /// A measured frame begins and ends with a time that the GPU writes. This ends the rendering pass of the caller, so what is drawn before and after the
    /// picture is not in one pass with it. That can take a GPU that draws in tiles a little longer. The pixels are the same. Do not submit a measured frame again
    /// while the GPU still draws it, because both would write the same times.
    /// </remarks>
    /// <exception cref="NotSupportedException">It is set to <see langword="true"/>, but <see cref="CanMeasureGpuTime"/> is <see langword="false"/>.</exception>
    /// <exception cref="ObjectDisposedException">It is set, and the renderer is disposed.</exception>
    /// <exception cref="GraphicsDeviceLostException">It is set to <see langword="true"/>, and the device is lost.</exception>
    public bool MeasuresGpuTime
    {
        get;
        set
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (value && !CanMeasureGpuTime)
            {
                throw new NotSupportedException("The GPU or its driver cannot measure times.");
            }
            field = value;
        }
    }

    /// <summary>Reads how long the GPU took for the frames that it has finished since the last call. This never waits.</summary>
    /// <remarks>
    /// <para>
    /// The GPU draws a frame after it is submitted, so the times come some frames later. Some drivers, such as MoltenVK, show a time only a moment after the commands have
    /// ended, also if you have waited for them. <see cref="GpuFrameTime.FrameNumber"/> says to which frame a time belongs.
    /// Each time is given once. Call this in each frame, or when you need the times: the renderer keeps the last 64.
    /// </para>
    /// <para>
    /// A frame can have no time. This is so if its commands are never submitted, if nothing is drawn because its area is empty, or if 16 earlier frames have command buffers that
    /// were not begun again or reset. After that, a frame without a time still counts among these 16 for 8 more measured frames, because its time can come late. If the same commands are submitted several times, the time is the one of a single submission.
    /// </para>
    /// <para>
    /// A time contains the commands that the renderer records into the command buffer of the caller, which can also convert a video or draw a picture image. It does
    /// not contain what the renderer submits itself, such as new images and glyphs. Other programs that use the GPU at the same time can make it longer.
    /// </para>
    /// </remarks>
    /// <param name="times">Gets the times in the order of the frames. If there are more, the next call gives the others. A later call can also give the late time of an earlier frame.</param>
    /// <returns>How many times were written, or 0 if there is none yet.</returns>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    /// <exception cref="GraphicsDeviceLostException">The device is lost.</exception>
    public int ReadGpuTimes(Span<GpuFrameTime> times)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return _gpuTimer?.Read(times) ?? 0;
    }

    /// <summary>Gets what measures the frames, or <see langword="null"/> if nobody has asked for it yet.</summary>
    internal GpuTimer? GpuTimer => _gpuTimer;

    /// <summary>Gets how many draw calls the last frame has recorded, also for its pictures and planes.</summary>
    internal int DrawCalls { get; private set; }

    private CacheRemovals Removals => new(_images.RemovedCount, _removedShapes + _cache.RemovedCount + _cache.Paintings.RemovedCount,
        _layerTargets.RemovedCount + _planeTargets.RemovedCount + _pictureTargets.RemovedCount + _targets.RemovedCount);

    private void BeginCounting(in PictureContent content, in RenderOptions options, in PixelArea area, Rect32 target)
    {
        FrameNumber++;
        DrawCalls = 0;
        _counters?.Begin(FrameNumber, options.ContinuesTarget ? content.GetWrites(options.Transform, target) : area, target.Size, _cache);
    }

    private void EndCounting()
        => _counters?.End(Removals, new() { Bytes = _images.Bytes, Entries = _images.Count },
            new() { Bytes = CachedShapeBytes, Entries = _cache.Count + _cache.ImageCount + _cache.Paintings.Count },
            new()
            {
                Bytes = _layerTargets.Bytes + _planeTargets.Bytes + _pictureTargets.Bytes + _targets.Bytes,
                Entries = _layerTargets.Count + _planeTargets.Count + _pictureTargets.Count + _targets.Count,
            });
}

/// <summary>Counts what the frames of a <see cref="VulkanRenderer"/> do.</summary>
/// <param name="removals">What the caches have thrown out until now.</param>
internal sealed class FrameCounters(CacheRemovals removals)
{
    private FrameCounts _counts = new(removals);
    private (long Glyphs, long New, long Found) _tiles; // Until the frame began, and then in it

    /// <summary>Gets the statistics of the last frame, or null.</summary>
    public RenderStatistics? Last { get; private set; }

    /// <summary>Says that a frame begins, with its pictures and planes.</summary>
    public void Begin(long frameNumber, in PixelArea area, Size32 targetSize, TileCache cache)
    {
        Last = null;
        _tiles = (cache.MadeImageCount, cache.MadeCount, cache.FoundCount);
        _counts.Begin(frameNumber, area, targetSize);
    }

    /// <summary>Adds the frame, or a picture or a plane that is drawn for it.</summary>
    public void Add(FrameBuilder frame)
    {
        _counts.Layers += frame.DrawnLayerCount;
        _counts.Clips += frame.UsedClipCount;
        foreach (ref readonly var instance in frame.Instances.AsSpan())
        {
            _counts.Glyphs += instance.Draw >> 24 == (uint)GpuInstanceKind.Glyph ? 1 : 0;
        }
    }

    /// <summary>Says that all is drawn, before the caches get smaller.</summary>
    public void Complete(int drawCalls, TileCache cache)
    {
        _counts.DrawCalls = drawCalls;
        _tiles = (cache.MadeImageCount - _tiles.Glyphs, cache.MadeCount - _tiles.New, cache.FoundCount - _tiles.Found);
        (_counts.NewShapes, _counts.ReusedShapes) = ((int)_tiles.New, (int)_tiles.Found);
    }

    /// <summary>Says that the frame is over. It is not called after an exception.</summary>
    public void End(CacheRemovals removals, CacheStatistics images, CacheStatistics shapes, CacheStatistics layers)
        => Last = _counts.End(_tiles.Glyphs, removals, images, shapes, layers);
}
