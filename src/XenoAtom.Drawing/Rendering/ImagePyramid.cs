// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>An image with its smaller levels, for renderers without a GPU. A level is made when a frame needs it for the first time.</summary>
/// <remarks>
/// It has the same levels as the texture of the renderer for the GPU. Many threads can use it at once, except <see cref="Restart"/>.
/// </remarks>
internal sealed class ImagePyramid
{
    // The pairs of GpuImage have 16 bits for each number.
    private const int MaxSide = ushort.MaxValue;

    private readonly Lock _lock = new();
    private readonly ImagePixels[] _levels;
    private readonly GainMapImage? _gainMap;

    // Of a larger image, the first levels are not used.
    private readonly int _first;

    // How many of the levels have their pixels (for normal bitmaps).
    private volatile int _count = 1;

    // For a gain map image, which levels have been computed for _gainMapWeight.
    private double _gainMapWeight;
    private uint _gainMapReadyMask;

    /// <summary>Creates a pyramid that only has the image itself.</summary>
    /// <param name="pixels">The image.</param>
    /// <param name="isLive">Whether its pixels can change.</param>
    public ImagePyramid(ImagePixels pixels, bool isLive)
    {
        ImageSize = pixels.Size;
        var (width, height) = (pixels.Size.Width, pixels.Size.Height);
        while (Math.Max(width, height) >> _first > MaxSide)
        {
            _first++;
        }
        Size = new(Math.Max(1, width >> _first), Math.Max(1, height >> _first));
        LevelCount = ImageLevels.GetCount(Size, ImageLevels.IsShared(pixels.Size, isLive));
        _levels = new ImagePixels[_first + LevelCount];
        _levels[0] = pixels;
        if (_first > 0)
        {
            Prepare(0);
        }
    }

    /// <summary>Creates a lazy per-level applied pyramid for a <see cref="GainMapImage"/>. Only requested levels are allocated and computed.</summary>
    public ImagePyramid(GainMapImage gainMap, double weight)
    {
        var baseLevels = gainMap.Base.Levels;
        _gainMap = gainMap;
        _gainMapWeight = weight;
        var first = baseLevels._first;
        var size = baseLevels.Size;
        var count = baseLevels.LevelCount;
        // Applied RgbaF16Linear needs 8 bytes/pixel and must fit in a single byte[]; CellFrame reports ImageSize if a draw enlarges it.
        while (count > 1 && (long)size.Width * size.Height * 8 > Array.MaxLength)
        {
            first++;
            size = ImageLevels.GetNextSize(size);
            count--;
        }
        _first = first;
        Size = size;
        ImageSize = baseLevels.ImageSize;
        LevelCount = count;
        _levels = new ImagePixels[_first + LevelCount];
    }

    /// <summary>Gets the size of the largest level that can be drawn.</summary>
    public Size32 Size { get; }

    /// <summary>Gets the size of the image. It is larger than <see cref="Size"/> if a paint has no numbers for so many pixels.</summary>
    public Size32 ImageSize { get; }

    /// <summary>Gets the number of levels that can be drawn.</summary>
    public int LevelCount { get; }

    /// <summary>Gets a level that is there.</summary>
    /// <param name="level">The level, from 0 for the one with <see cref="Size"/>.</param>
    public ref readonly ImagePixels GetLevel(int level) => ref _levels[_first + level];

    /// <summary>Updates the weight of a gain-map pyramid, keeping existing level buffers for reuse without allocation.</summary>
    public void SetGainMapWeight(double weight)
    {
        if (_gainMapWeight != weight)
        {
            _gainMapWeight = weight;
            Volatile.Write(ref _gainMapReadyMask, 0u);
        }
    }

    /// <summary>Makes a range of levels if they are not there yet. For a gain map, only the levels in the range are computed.</summary>
    public void Prepare(int firstLevel, int lastLevel)
    {
        if (_gainMap is null)
        {
            Prepare(lastLevel);
            return;
        }
        for (var level = firstLevel; level <= lastLevel; level++)
        {
            PrepareGainMapLevel(level);
        }
    }

    /// <summary>Makes a level, and the ones before it, if they are not there yet.</summary>
    /// <param name="level">The level, from 0 for the one with <see cref="Size"/>.</param>
    public void Prepare(int level)
    {
        if (_gainMap is not null)
        {
            PrepareGainMapLevel(level);
            return;
        }
        level += _first;
        if (level < _count)
        {
            return;
        }
        lock (_lock)
        {
            for (var i = _count; i <= level; i++)
            {
                ref readonly var last = ref _levels[i - 1];
                _levels[i] = ImageShrinker.Halve(last.Bytes, last.Size, last.Format, last.Alpha, _levels[i].Bytes);
                _count = i + 1; // From here on, other threads read it
            }
        }
    }

    private void PrepareGainMapLevel(int level)
    {
        var actual = level + _first;
        var bit = 1u << actual;
        if ((Volatile.Read(ref _gainMapReadyMask) & bit) != 0)
        {
            return;
        }
        lock (_lock)
        {
            if ((_gainMapReadyMask & bit) != 0)
            {
                return;
            }
            var gainMap = _gainMap!;
            var baseLevels = gainMap.Base.Levels;
            var baseLevelIndex = actual - baseLevels._first;
            baseLevels.Prepare(baseLevelIndex);
            ref readonly var baseLevel = ref baseLevels.GetLevel(baseLevelIndex);
            var mapping = GainMapMapping.ForWholeLevel(gainMap.Base.Size, gainMap.GainMap.Size, baseLevel.Size);
            var rawMap = gainMap.RawGainMapLevels;
            rawMap.Prepare(mapping.MapLevel);
            ref readonly var mapLevel = ref rawMap.GetLevel(mapping.MapLevel);

            var length = checked(baseLevel.Size.Width * baseLevel.Size.Height * 8);
            var existing = _levels[actual].Bytes;
            var bytes = existing is not null && existing.Length >= length ? existing : GC.AllocateUninitializedArray<byte>(length);
            GainMapKernels.ApplyLevel(baseLevel, mapLevel, mapping, gainMap.Metadata, gainMap.Base.Format, _gainMapWeight, bytes);
            var alpha = gainMap.Base.IsOpaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear;
            _levels[actual] = new(bytes, baseLevel.Size, BitmapFormat.RgbaF16Linear, alpha);
            Volatile.Write(ref _gainMapReadyMask, _gainMapReadyMask | bit);
        }
    }

    /// <summary>Forgets the smaller levels, because the image has changed. They keep their memory. No other thread may use them.</summary>
    public void Restart()
    {
        _count = 1;
        if (_first > 0)
        {
            Prepare(0);
        }
    }
}
