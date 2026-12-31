// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Gpu;

internal sealed partial class GpuRenderer
{
    private FrameCounters? _counters;
    private GpuTimer? _gpuTimer;
    private bool _hasNoTimestamps;

    // What was thrown out together with a tile cache that is gone.
    private long _removedShapes;

    /// <summary>See the member with this name of the public renderer.</summary>
    public long FrameNumber { get; private set; }

    /// <summary>See the member with this name of the public renderer.</summary>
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

    /// <summary>See the member with this name of the public renderer.</summary>
    public RenderStatistics? LastStatistics => _counters?.Last;

    /// <summary>See the member with this name of the public renderer.</summary>
    public bool CanMeasureGpuTime
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, typeof(PublicRenderer));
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

    /// <summary>See the member with this name of the public renderer.</summary>
    public bool MeasuresGpuTime
    {
        get;
        set
        {
            ObjectDisposedException.ThrowIf(_isDisposed, typeof(PublicRenderer));
            if (value && !CanMeasureGpuTime)
            {
                throw new NotSupportedException("The GPU or its driver cannot measure times.");
            }
            field = value;
        }
    }

    /// <summary>See the member with this name of the public renderer.</summary>
    public int ReadGpuTimes(Span<GpuFrameTime> times)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, typeof(PublicRenderer));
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

/// <summary>Counts what the frames of a <see cref="GpuRenderer"/> do.</summary>
/// <param name="removals">What the caches have thrown out until now.</param>
internal sealed class FrameCounters(CacheRemovals removals)
{
    private FrameCounts _counts = new(removals);
    private (long Glyphs, long New) _tiles; // Until the frame began, and then in it

    /// <summary>Gets the statistics of the last frame, or null.</summary>
    public RenderStatistics? Last { get; private set; }

    /// <summary>Says that a frame begins, with its pictures and planes.</summary>
    public void Begin(long frameNumber, in PixelArea area, Size32 targetSize, TileCache cache)
    {
        Last = null;
        _tiles = (cache.MadeImageCount, cache.MadeCount);
        _counts.Begin(frameNumber, area, targetSize);
    }

    /// <summary>Adds the frame, or a picture or a plane that is drawn for it.</summary>
    public void Add(FrameBuilder frame)
    {
        _counts.Layers += frame.DrawnLayerCount;
        _counts.Clips += frame.UsedClipCount;
    }

    /// <summary>Says that all is drawn, before the caches get smaller.</summary>
    public void Complete(int drawCalls, TileCache cache)
    {
        _counts.DrawCalls = drawCalls;
        _tiles = (cache.MadeImageCount - _tiles.Glyphs, cache.MadeCount - _tiles.New);
        _counts.NewShapes = (int)_tiles.New;
    }

    /// <summary>Says that the frame is over. It is not called after an exception.</summary>
    public void End(CacheRemovals removals, CacheStatistics images, CacheStatistics shapes, CacheStatistics layers)
        => Last = _counts.End(_tiles.Glyphs, removals, images, shapes, layers);
}
