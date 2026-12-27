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
    internal const int MaxSide = ushort.MaxValue;

    private readonly Lock _lock = new();
    private readonly ImagePixels[] _levels;
    private readonly ImagePixels[]? _floatBaseLevels;
    private readonly GainMapImage? _gainMap;
    private readonly Bitmap? _rollOffBitmap;
    private readonly int _smallLevel;

    // A zoom can ask for the levels in any order. Publish a bit only after all the pixels are there.
    private volatile uint _ready = 1;
    private uint _floatBaseReady;

    // For a gain map image, the signed weight; for an HDR bitmap roll-off pyramid, the effective headroom.
    private double _gainMapWeight;

    /// <summary>Creates a pyramid that only has the image itself.</summary>
    /// <param name="pixels">The image.</param>
    /// <param name="isLive">Whether its pixels can change.</param>
    /// <param name="isBitmap">Whether this is a bitmap. A picture has the usual levels of a texture.</param>
    public ImagePyramid(ImagePixels pixels, bool isLive, bool isBitmap = true)
    {
        var size = pixels.Size;
        ImageSize = size;
        _smallLevel = isBitmap ? ImageLevels.GetSmallLevel(size, pixels.Format.NeedsFloat, isLive) : 0;
        var area = new Rect32(Point32.Zero, size);
        Size = size;
        while (Math.Max(Size.Width, Size.Height) > MaxSide)
        {
            Reduction++;
            Size = ImageReducer.GetPixels(area, Reduction).Size;
        }
        LevelCount = PartialLevels + ImageLevels.GetCount(ImageReducer.GetPixels(area, _smallLevel).Size, ImageLevels.IsShared(size, isLive));
        _levels = new ImagePixels[Reduction + LevelCount];
        _levels[0] = pixels;
    }

    /// <summary>Creates a lazy per-level applied pyramid for a <see cref="GainMapImage"/>. Only requested levels are allocated and computed.</summary>
    public ImagePyramid(GainMapImage gainMap, double weight)
    {
        var baseLevels = gainMap.Base.Levels;
        _gainMap = gainMap;
        _gainMapWeight = weight;
        _ready = 0;

        var baseSmall = baseLevels._smallLevel;
        var reduction = baseLevels.Reduction;
        var size = baseLevels.Size;
        var area = new Rect32(Point32.Zero, baseLevels.ImageSize);
        // Applied RgbaF16Linear needs 8 bytes/pixel and must fit in a single byte[]; CellFrame reports ImageSize if a draw enlarges it.
        while (reduction < baseLevels.Reduction + baseLevels.LevelCount - 1 && (long)size.Width * size.Height * 8 > Array.MaxLength)
        {
            reduction++;
            size = reduction <= baseSmall ? ImageReducer.GetPixels(area, reduction).Size : ImageLevels.GetNextSize(size);
        }
        Reduction = reduction;
        _smallLevel = Math.Max(baseSmall, reduction);
        Size = size;
        ImageSize = baseLevels.ImageSize;
        LevelCount = baseLevels.Reduction + baseLevels.LevelCount - reduction;
        _levels = new ImagePixels[Reduction + LevelCount];

        // Translucent 8-bit bases halve in 16-bit float before gain so they never round to 8 bits, matching the GPU.
        if (!gainMap.Base.IsOpaque && !gainMap.Base.Format.NeedsFloat)
        {
            _floatBaseLevels = new ImagePixels[Reduction + LevelCount];
            _floatBaseLevels[0] = baseLevels._levels[0];
            _floatBaseReady = 1u;
        }
    }

    /// <summary>Creates a lazy per-level highlight roll-off pyramid for an HDR <see cref="Bitmap"/> with <see cref="Bitmap.PeakLuminance"/>.</summary>
    public ImagePyramid(Bitmap hdrBitmap, double headroom)
    {
        var baseLevels = hdrBitmap.Levels;
        _rollOffBitmap = hdrBitmap;
        _gainMapWeight = headroom;
        _ready = 0;

        Reduction = baseLevels.Reduction;
        _smallLevel = baseLevels._smallLevel;
        Size = baseLevels.Size;
        ImageSize = baseLevels.ImageSize;
        LevelCount = baseLevels.LevelCount;
        _levels = new ImagePixels[Reduction + LevelCount];
    }

    /// <summary>Gets how many levels are too large for a paint.</summary>
    public int Reduction { get; }

    /// <summary>Gets how many levels after the first have squares of the original bitmap.</summary>
    public int PartialLevels => _smallLevel - Reduction;

    /// <summary>Gets the size of the largest level that can be drawn.</summary>
    public Size32 Size { get; }

    /// <summary>Gets the size of the image. It is larger than <see cref="Size"/> if a paint has no numbers for so many pixels.</summary>
    public Size32 ImageSize { get; }

    /// <summary>Gets the number of levels that can be drawn.</summary>
    public int LevelCount { get; }

    /// <summary>Gets a level that is there.</summary>
    /// <param name="level">The level, from 0 for the one with <see cref="Size"/>.</param>
    public ref readonly ImagePixels GetLevel(int level) => ref _levels[Reduction + level];

    /// <summary>Updates the weight of a gain-map pyramid, keeping existing level buffers for reuse without allocation.</summary>
    public void SetGainMapWeight(double weight)
    {
        if (_gainMapWeight != weight)
        {
            _gainMapWeight = weight;
            _ready = 0;
        }
    }

    /// <summary>Makes the levels that a paint reads. A preview skips the large levels before them.</summary>
    public void Prepare(int level, bool withNext, ImageReducer reducer, GainMapRows? gainMaps = null)
    {
        level += Reduction;
        var needed = (withNext ? 3u : 1u) << level;
        if ((_ready & needed) == needed)
        {
            return;
        }
        lock (_lock)
        {
            var last = level + (withNext ? 1 : 0);
            if (_gainMap is not null)
            {
                if (withNext && !Ready(level) && !Ready(last))
                {
                    PrepareGainMapPair(level, reducer, gainMaps);
                    return;
                }
                for (var i = level; i <= last; i++)
                {
                    if (!Ready(i))
                    {
                        PrepareGainMapLevel(i, reducer, gainMaps);
                    }
                }
                return;
            }
            if (_rollOffBitmap is not null)
            {
                if (withNext && !Ready(level) && !Ready(last))
                {
                    PrepareRollOffPair(level, reducer, gainMaps);
                    return;
                }
                for (var i = level; i <= last; i++)
                {
                    if (!Ready(i))
                    {
                        PrepareRollOffLevel(i, reducer, gainMaps);
                    }
                }
                return;
            }

            // Levels past the small copy are ordinary halves of it.
            var end = Math.Min(last, _smallLevel);
            for (var i = Math.Min(level, end); i <= end; i++)
            {
                if (!Ready(i))
                {
                    Reduce(reducer, i, i < end && !Ready(end));
                    break;
                }
            }
            for (var i = _smallLevel + 1; i <= last; i++)
            {
                if (!Ready(i))
                {
                    ref readonly var source = ref _levels[i - 1];
                    _levels[i] = ImageShrinker.Halve(source.Bytes, source.Size, source.Format, source.Alpha, _levels[i].Bytes);
                    _ready |= 1u << i;
                }
            }
        }

        bool Ready(int i) => (_ready & (1u << i)) != 0;
    }

    private void Reduce(ImageReducer reducer, int level, bool withNext)
    {
        var source = _levels[0];
        var area = new Rect32(Point32.Zero, source.Size);
        // A gray bitmap can fit in one array when its first RGBA copy cannot.
        var keepGray = source.Format == BitmapFormat.Gray8Srgb && ImageReducer.GetLength(source.Format, area, 1, 1) > Array.MaxLength;
        var first = GetPixels(level);
        var next = withNext ? GetPixels(level + 1) : default;
        reducer.Reduce(source.Bytes, source.Size, source.Format, source.Alpha, area, level, withNext ? 2 : 1, _smallLevel + 1, first, next: next, keepGray: keepGray);
        _ready |= (withNext ? 3u : 1u) << level;

        byte[] GetPixels(int i)
        {
            if (_levels[i].Bytes is null)
            {
                var size = ImageReducer.GetPixels(area, i).Size;
                var format = ImageReducer.GetFormat(source.Format, keepGray);
                var bytes = GC.AllocateUninitializedArray<byte>(checked(size.Width * size.Height * format.BytesPerPixel));
                _levels[i] = new(bytes, size, format,
                    source.Alpha == BitmapAlpha.Opaque ? source.Alpha : BitmapAlpha.PremultipliedLinear);
            }
            return _levels[i].Bytes;
        }
    }

    private void PrepareGainMapPair(int first, ImageReducer reducer, GainMapRows? gainMaps)
    {
        var gainMap = _gainMap!;
        var baseLevels = gainMap.Base.Levels;
        var baseSmall = baseLevels._smallLevel;
        // Prepare both base levels together when both are ordinary levels so the base is also read only once.
        if (_floatBaseLevels is null && first > 0)
        {
            baseLevels.Prepare(first - baseLevels.Reduction, withNext: true, reducer);
        }
        // Prepare both raw map levels in one ImageReducer pass when they are adjacent.
        var maxMapLevel = GainMapMapping.GetMaxPartialLevel(gainMap.GainMap.Size);
        var mapLevel0 = Math.Clamp(first + gainMap.MapLevelOffset, 0, maxMapLevel);
        var mapLevel1 = Math.Clamp(first + 1 + gainMap.MapLevelOffset, 0, maxMapLevel);
        if (mapLevel0 > 0 && mapLevel1 == mapLevel0 + 1)
        {
            gainMap.RawGainMapLevels.Prepare(mapLevel0, reducer, withNext: true);
        }
        PrepareGainMapLevel(first, reducer, gainMaps);
        PrepareGainMapLevel(first + 1, reducer, gainMaps);
    }

    private void PrepareGainMapLevel(int actual, ImageReducer reducer, GainMapRows? gainMaps)
    {
        var gainMap = _gainMap!;
        var baseLevels = gainMap.Base.Levels;
        var baseSmall = baseLevels._smallLevel;
        ref readonly var baseLevel = ref GetGainMapBaseLevel(actual, baseLevels, baseSmall, reducer);

        var baseSize = gainMap.Base.Size;
        var mapSize = gainMap.GainMap.Size;
        GainMapMapping mapping;
        if (actual <= baseSmall)
        {
            // Levels 0..baseSmall are exact 2^actual squares from the original image.
            mapping = GainMapMapping.ForWindow(baseSize, mapSize, actual, Point32.Zero, gainMap.MapLevelOffset);
        }
        else
        {
            var smallSize = ImageReducer.GetPixels(new(Point32.Zero, baseSize), baseSmall).Size;
            mapping = GainMapMapping.ForSmallCopy(baseSize, mapSize, baseSmall, actual - baseSmall, smallSize, baseLevel.Size, gainMap.MapLevelOffset);
        }

        var rawMap = gainMap.RawGainMapLevels;
        rawMap.Prepare(mapping.MapLevel, reducer);
        ref readonly var mapLevel = ref rawMap.GetLevel(mapping.MapLevel);

        var length = checked(baseLevel.Size.Width * baseLevel.Size.Height * 8);
        var existing = _levels[actual].Bytes;
        var bytes = existing is not null && existing.Length >= length ? existing : GC.AllocateUninitializedArray<byte>(length);
        if (gainMaps is not null)
        {
            gainMaps.Apply(baseLevel, mapLevel, mapping, gainMap.Metadata, gainMap.Base.Format, _gainMapWeight, bytes);
        }
        else
        {
            GainMapKernels.ApplyLevel(baseLevel, mapLevel, mapping, gainMap.Metadata, gainMap.Base.Format, _gainMapWeight, bytes);
        }
        var alpha = gainMap.Base.IsOpaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear;
        _levels[actual] = new(bytes, baseLevel.Size, BitmapFormat.RgbaF16Linear, alpha);
        _ready |= 1u << actual;
    }

    private void PrepareRollOffPair(int first, ImageReducer reducer, GainMapRows? gainMaps)
    {
        var baseLevels = _rollOffBitmap!.Levels;
        if (first > 0)
        {
            baseLevels.Prepare(first - baseLevels.Reduction, withNext: true, reducer);
        }
        PrepareRollOffLevel(first, reducer, gainMaps);
        PrepareRollOffLevel(first + 1, reducer, gainMaps);
    }

    // Halves in linear light first (via the bitmap's own Levels), then applies highlight roll-off per level.
    private void PrepareRollOffLevel(int actual, ImageReducer reducer, GainMapRows? gainMaps)
    {
        var bitmap = _rollOffBitmap!;
        var baseLevels = bitmap.Levels;
        if (actual > 0)
        {
            baseLevels.Prepare(actual - baseLevels.Reduction, withNext: false, reducer);
        }
        ref readonly var baseLevel = ref baseLevels._levels[actual];
        var length = checked(baseLevel.Size.Width * baseLevel.Size.Height * 8);
        var existing = _levels[actual].Bytes;
        var bytes = existing is not null && existing.Length >= length ? existing : GC.AllocateUninitializedArray<byte>(length);
        var peakLuminance = bitmap.PeakLuminance!.Value;
        if (gainMaps is not null)
        {
            gainMaps.ApplyRollOff(baseLevel, _gainMapWeight, peakLuminance, bytes);
        }
        else
        {
            GainMapKernels.ApplyRollOffLevel(baseLevel, _gainMapWeight, peakLuminance, bytes);
        }
        var alpha = bitmap.IsOpaque ? BitmapAlpha.Opaque : BitmapAlpha.PremultipliedLinear;
        _levels[actual] = new(bytes, baseLevel.Size, BitmapFormat.RgbaF16Linear, alpha);
        _ready |= 1u << actual;
    }

    private ref readonly ImagePixels GetGainMapBaseLevel(int actual, ImagePyramid baseLevels, int baseSmall, ImageReducer reducer)
    {
        if (_floatBaseLevels is null || actual == 0)
        {
            if (actual > 0)
            {
                baseLevels.Prepare(actual - baseLevels.Reduction, withNext: false, reducer);
            }
            return ref baseLevels._levels[actual];
        }

        if ((_floatBaseReady & (1u << actual)) == 0)
        {
            ref readonly var level0 = ref _floatBaseLevels[0];
            if (actual <= baseSmall)
            {
                var area = new Rect32(Point32.Zero, level0.Size);
                var size = ImageReducer.GetPixels(area, actual).Size;
                var bytes = GC.AllocateUninitializedArray<byte>(checked(size.Width * size.Height * 8));
                reducer.Reduce(level0.Bytes, level0.Size, level0.Format, level0.Alpha, area, actual, 1, baseSmall + 1, bytes, isFloat: true);
                _floatBaseLevels[actual] = new(bytes, size, BitmapFormat.RgbaF16Linear, BitmapAlpha.PremultipliedLinear);
                _floatBaseReady |= 1u << actual;
            }
            else
            {
                if ((_floatBaseReady & (1u << baseSmall)) == 0)
                {
                    _ = GetGainMapBaseLevel(baseSmall, baseLevels, baseSmall, reducer);
                }
                for (var i = baseSmall + 1; i <= actual; i++)
                {
                    if ((_floatBaseReady & (1u << i)) == 0)
                    {
                        ref readonly var prev = ref _floatBaseLevels[i - 1];
                        _floatBaseLevels[i] = ImageShrinker.Halve(prev.Bytes, prev.Size, prev.Format, prev.Alpha, isFloat: true);
                        _floatBaseReady |= 1u << i;
                    }
                }
            }
        }
        return ref _floatBaseLevels[actual];
    }

    /// <summary>Forgets the smaller levels, because the image has changed. They keep their memory. No other thread may use them.</summary>
    public void Restart() => _ready = 1;
}
