// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The pixels of a small glyph in the atlas.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GlyphImage
{
    /// <summary>The <see cref="Place"/> of a glyph that has none: it is too large, or there was no room.</summary>
    public const uint NoPlace = uint.MaxValue;

    /// <summary>The <see cref="Size"/> of a glyph that is too large.</summary>
    public const uint LargeSize = uint.MaxValue;

    /// <summary>The <see cref="Size"/> of a glyph that has colors of its own, in <see cref="TileCache.Paintings"/>.</summary>
    public const uint PaintingSize = uint.MaxValue - 1;

    /// <summary>The place in the atlas: x, and y in the upper 16 bits.</summary>
    public uint Place;

    /// <summary>
    /// The width, and the height in the upper 16 bits. It is 0 if there is nothing to see. With a coverage for each color, there are three images
    /// of this size side by side, for red, green and blue.
    /// </summary>
    public uint Size;

    /// <summary>The upper left corner, from the whole pixel in which the glyph has its position.</summary>
    public short Left;

    /// <inheritdoc cref="Left"/>
    public short Top;

    /// <summary>The last frame that drew it.</summary>
    public int LastFrame;

    /// <summary>Gets whether the glyph is too large for an image. Then, nothing else is known.</summary>
    public readonly bool IsLarge => Size == LargeSize;

    /// <summary>Gets whether the glyph is a painting. Then, nothing else is known.</summary>
    public readonly bool IsPainting => Size == PaintingSize;
}

// The glyphs. Small ones have an image in the atlas from the first frame on, because a text draws the same letters again and again. The others
// have tiles as paths do, only their key is another one.
internal sealed partial class TileCache
{
    // A source can keep the file of a font open, so the cache does not hold it. What is in the keys is an object that stands for it.
    private readonly ConditionalWeakTable<GlyphSource, object> _sources = [];
    private UnsafeDictionary<GlyphKey, int> _glyphs = new();
    private UnsafeDictionary<GlyphKey, int> _otherGlyphs = new();

    // Each source with a size on the screen has a number, and the images of a run only differ in what comes after it.
    private UnsafeDictionary<StrikeKey, uint> _strikes = new();
    private UnsafeDictionary<ImageKey, int> _imageIndices = new();
    private UnsafeList<GlyphImage> _images = new();
    private UnsafeList<(int Image, int Job, uint Place)> _waitingImages = new();
    private GlyphShelves _shelves;
    private long _imageDemand;
    private long _imagesInUse;

    // An animation of the size gives a new number in each frame.
    private const int MaxStrikes = 1 << 14;

    // Missing and oversized glyphs take no pixels, but their keys still take memory. Limit the table even within one frame.
    private const int MaxImages = 1 << 18;
    private static readonly GlyphImage s_useTiles = new() { Place = GlyphImage.NoPlace, Size = GlyphImage.LargeSize };
    private static readonly GlyphImage s_usePainting = new() { Place = GlyphImage.NoPlace, Size = GlyphImage.PaintingSize };

    /// <summary>Gets the glyphs that have colors of their own.</summary>
    public GlyphPaintings Paintings { get; } = new();

    /// <summary>Gets whether some images need <see cref="MakeTiles"/>.</summary>
    public bool HasWaitingImages => _waitingImages.Count > 0;

    /// <summary>Gets whether the frame has a glyph that needs a coverage for each color, but has no image, because the atlas is full.</summary>
    public bool LacksSubpixels { get; private set; }

    /// <summary>Gets a number that changes when a kept run can have an image that lost its place.</summary>
    public int Generation { get; private set; }

    /// <summary>Gets whether so much of the atlas belongs to what the last frame did not draw that it is worth to start again.</summary>
    /// <param name="share">How much: a number from 0 to 1.</param>
    public bool IsAtlasOld(double share) => AtlasTaken - AtlasInUse > AtlasCapacity * share || _strikes.Count > MaxStrikes || _images.Count >= MaxImages;

    // The slots that images take from tiles, which are whole rows.
    private int SlotsOfImages => (_shelves.Height + TileBuilder.TileSize - 1) / TileBuilder.TileSize * AtlasStore.Columns;

    /// <summary>Gets the number for the glyphs of a source with a size, until <see cref="ResetAtlas"/> or <see cref="Clear"/>.</summary>
    /// <param name="source">What gives their outlines.</param>
    /// <param name="matrix">Moves these outlines to pixels, without a translation.</param>
    /// <param name="look">What else makes their images.</param>
    public uint GetStrike(GlyphSource source, in Matrix3x2F64 matrix, GlyphLook look = default)
    {
        ref var strike = ref _strikes.GetValueRefOrAddDefault(new(GetIdentity(source), matrix, look), out var exists);
        if (!exists)
        {
            strike = (uint)_strikes.Count - 1;
        }
        return strike;
    }

    /// <summary>Gets the image of a glyph.</summary>
    /// <param name="strike">What <see cref="GetStrike"/> gave.</param>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="fraction">Its place within a pixel, in units of 1/16 pixel: x, and y in the next four bits.</param>
    /// <param name="matrix">The matrix of the strike.</param>
    /// <param name="look">The look of the strike.</param>
    /// <returns>The image, until the next call.</returns>
    public ref readonly GlyphImage GetImage(uint strike, GlyphSource source, uint glyph, uint fraction, in Matrix3x2F64 matrix, GlyphLook look = default)
    {
        var key = new ImageKey(strike, glyph, fraction);
        if (_images.Count >= MaxImages && !_imageIndices.ContainsKey(key))
        {
            IsAtlasFull = true;
            LacksSubpixels |= look.Order != SubpixelOrder.None;
            return ref (IsPainting(source, glyph) ? ref s_usePainting : ref s_useTiles);
        }
        ref var index = ref _imageIndices.GetValueRefOrAddDefault(key, out var exists);
        if (!exists)
        {
            index = _images.Count;
            AddImage(source, glyph, matrix * Matrix3x2F64.CreateTranslation((fraction & 15) / 16.0, (fraction >> 4) / 16.0), look);
        }
        ref var image = ref _images.UnsafeGetRefAt(index);
        if (image.LastFrame != (int)_frame)
        {
            image.LastFrame = (int)_frame;
            var area = GlyphShelves.GetArea((int)(image.Size & 0xFFFF) * GetPartCount(look.Order), (int)(image.Size >> 16));
            _imageDemand += area;
            _imagesInUse += image.Place == GlyphImage.NoPlace ? 0 : area;
            LacksSubpixels |= look.Order != SubpixelOrder.None && image.Place == GlyphImage.NoPlace && image.Size is not (0 or GlyphImage.LargeSize or GlyphImage.PaintingSize);
        }
        return ref image;
    }

    /// <summary>Gets the object that stands for a source in <see cref="GetTiles(GlyphSource, object, uint, in TilePlacement, bool)"/>.</summary>
    public object GetIdentity(GlyphSource source) => _sources.GetValue(source, static _ => new());

    /// <summary>Gets the tiles of the outline of a glyph.</summary>
    /// <param name="source">What gives the outline.</param>
    /// <param name="identity">What <see cref="GetIdentity"/> gave for it.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="placement">Where it is.</param>
    /// <param name="isFitted">Whether <see cref="GlyphFit"/> changes the outline.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    public int GetTiles(GlyphSource source, object identity, uint glyph, in TilePlacement placement, bool isFitted = false)
    {
        var index = Find(ref _glyphs, new(identity, glyph, placement, isFitted), placement, out var isNew);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(source, glyph, placement.Matrix, tiles.Region, isFitted);
        }
        return index;
    }

    /// <summary>Gets a rectangle around a glyph, in its own space.</summary>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="matrix">Moves the outline to pixels.</param>
    /// <param name="isFitted">Whether <see cref="GlyphFit"/> changes the outline.</param>
    public static RectF64 GetBounds(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, bool isFitted)
    {
        var bounds = source.GetBounds(glyph);
        return isFitted ? new GlyphFit(source, matrix.M22).GetBounds(bounds) : bounds;
    }

    /// <summary>Gets whether a glyph is in <see cref="Paintings"/>. A painting that cannot be recorded is drawn as an outline.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">The number of the glyph.</param>
    public bool IsPainting(GlyphSource source, uint glyph) => source.GetKind(glyph) == GlyphKind.Painting && Paintings.Get(source, glyph, Colors.Black) is not null;

    private static int GetPartCount(SubpixelOrder order) => order == SubpixelOrder.None ? 1 : 3;

    private void AddImage(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, GlyphLook look)
    {
        const int maxDistance = 1 << 10;
        _images.Add(new() { Place = GlyphImage.NoPlace });
        ref var image = ref _images.UnsafeGetRefAt(_images.Count - 1);
        if (IsPainting(source, glyph))
        {
            image.Size = GlyphImage.PaintingSize;
            return;
        }
        var bounds = matrix.TransformBounds(GetBounds(source, glyph, matrix, look.IsFitted));
        if (bounds.IsEmpty || !bounds.IsFinite)
        {
            return;
        }
        var partCount = GetPartCount(look.Order);
        var pixels = (partCount == 1 ? bounds : new RectF64(bounds.Left - 1 / 3.0, bounds.Top, bounds.Right + 1 / 3.0, bounds.Bottom)).RoundOut();
        if (pixels.Height > GlyphShelves.MaxHeight || pixels.Width > byte.MaxValue || Math.Abs((long)pixels.Left) > maxDistance || Math.Abs((long)pixels.Top) > maxDistance)
        {
            image.Size = GlyphImage.LargeSize;
            return;
        }

        (image.Left, image.Top) = ((short)pixels.Left, (short)pixels.Top);
        image.Size = (uint)pixels.Width | ((uint)pixels.Height << 16);
        var height = AtlasCapacity / AtlasStore.Columns * TileBuilder.TileSize;
        if (!_shelves.TryAdd(pixels.Width * partCount, pixels.Height, height - (AtlasCount + AtlasStore.Columns - 1) / AtlasStore.Columns * TileBuilder.TileSize, out var x, out var bottom))
        {
            IsAtlasFull = true;
            return;
        }
        image.Place = (uint)x | ((uint)(height - bottom) << 16);
        for (var i = 0; i < partCount; i++)
        {
            // The part of the screen that shows one color is a third of a pixel beside the next one, and gets the coverage of a pixel around it.
            var shift = look.Order switch
            {
                SubpixelOrder.None => 0,
                SubpixelOrder.Bgr => (i - 1) / 3.0,
                _ => (1 - i) / 3.0,
            };
            var toImage = matrix * Matrix3x2F64.CreateTranslation(shift - pixels.Left, -pixels.Top);
            _waitingImages.Add((_images.Count - 1, _batch.Add(source, glyph, toImage, new(0, 0, pixels.Width, pixels.Height), look.IsFitted), image.Place + (uint)(i * pixels.Width)));
        }
    }

    // Lets the GPU write all pixels of the images whose tiles were just made. The atlas can have other ones from before.
    private void CompleteImages(int maxNewEdges)
    {
        const int size = TileBuilder.TileSize;
        const int columns = (byte.MaxValue + size) / size, rows = GlyphShelves.MaxHeight / size;
        Span<GpuInstance> tiles = stackalloc GpuInstance[columns * rows];
        var lostImage = false;
        var waiting = _waitingImages.AsSpan();
        for (var i = 0; i < waiting.Length; i++)
        {
            var (index, job, placeOfPart) = waiting[i];
            ref var image = ref _images.UnsafeGetRefAt(index);
            var result = _batch.GetResult(job);
            tiles.Fill(GpuInstance.CreateTile(new(0, 0, 0, TileFlags.None, 0, 0, TileBox.All), FillRule.NonZero, 0, 0));
            var firstEdge = EdgeCount + _newEdges.Count;
            var place = new Point32((int)(placeOfPart & 0xFFFF), (int)(placeOfPart >> 16));
            int width = (int)(image.Size & 0xFFFF), height = (int)(image.Size >> 16);
            if (placeOfPart == image.Place)
            {
                // All colors have to fit. Otherwise write empty tiles for the whole glyph, not a colored part of it.
                var remaining = maxNewEdges - _newEdges.Count;
                for (var j = i; j < waiting.Length && waiting[j].Image == index; j++)
                {
                    var part = j == i ? result : _batch.GetResult(waiting[j].Job);
                    if (part.IsLeftOut || part.Edges.Length > remaining)
                    {
                        image.Place = GlyphImage.NoPlace;
                        lostImage = true;
                        break;
                    }
                    remaining -= part.Edges.Length;
                }
            }
            if (image.Place != GlyphImage.NoPlace)
            {
                var count = _newEdges.Count;
                _newEdges.UnsafeSetCount(count + result.Edges.Length);
                result.Edges.CopyTo(_newEdges.AsSpan()[count..]);
                foreach (ref readonly var tile in result.Tiles)
                {
                    tiles[tile.Row * columns + tile.Column] = GpuInstance.CreateTile(tile, FillRule.NonZero, firstEdge - result.FirstEdge, 0);
                }
                foreach (ref readonly var span in result.Spans)
                {
                    tiles.Slice(span.Row * columns + span.Column, span.Width).Fill(GpuInstance.CreateTile(new(0, 0, 1, TileFlags.None, 0, 0, TileBox.All), FillRule.NonZero, 0, 0));
                }
            }
            for (var y = 0; y < height; y += size)
            {
                for (var x = 0; x < width; x += size)
                {
                    _newAtlasTiles.Add(new(tiles[y / size * columns + x / size], 0, new(place.X + x, place.Y + y), Math.Min(size, width - x), Math.Min(size, height - y)));
                }
            }
        }
        if (lostImage)
        {
            // A run kept before the tiles were made must look up its images again and retry the missing ones with tiles.
            Generation++;
        }
        _waitingImages.Clear();
    }

    private void ClearImages()
    {
        _strikes.Clear();
        _imageIndices.Clear();
        _images.Clear();
        _waitingImages.Clear();
        _shelves = default;
        (_imageDemand, _imagesInUse, LacksSubpixels) = (0, 0, false);
        Generation++;
    }

    /// <summary>What makes the tiles of a glyph.</summary>
    private readonly struct GlyphKey(object identity, uint glyph, in TilePlacement placement, bool isFitted) : IEquatable<GlyphKey>
    {
        private readonly StrikeKey _strike = new(identity, placement.Matrix, new(SubpixelOrder.None, isFitted));
        private readonly uint _glyph = glyph;
        private readonly uint _fraction = placement.Fraction;

        public bool Equals(GlyphKey other) => _glyph == other._glyph && _fraction == other._fraction && _strike.Equals(other._strike);

        public override bool Equals(object? obj) => obj is GlyphKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_strike, _glyph, _fraction);
    }

    /// <summary>What all glyphs of a source have in common, if their size on the screen is the same.</summary>
    private readonly struct StrikeKey(object identity, in Matrix3x2F64 matrix, GlyphLook look) : IEquatable<StrikeKey>
    {
        private readonly object _identity = identity;
        private readonly double _m11 = matrix.M11;
        private readonly double _m12 = matrix.M12;
        private readonly double _m21 = matrix.M21;
        private readonly double _m22 = matrix.M22;
        private readonly GlyphLook _look = look;

        public bool Equals(StrikeKey other)
            => ReferenceEquals(_identity, other._identity) && _m11 == other._m11 && _m12 == other._m12 && _m21 == other._m21 && _m22 == other._m22 && _look == other._look;

        public override bool Equals(object? obj) => obj is StrikeKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(_identity), _m11, _m12, _m21, _m22, _look);
    }

    /// <summary>What makes an image.</summary>
    private readonly struct ImageKey(uint strike, uint glyph, uint fraction) : IEquatable<ImageKey>
    {
        private readonly ulong _value = ((ulong)((strike << 8) | fraction) << 32) | glyph;

        public bool Equals(ImageKey other) => _value == other._value;

        public override bool Equals(object? obj) => obj is ImageKey other && Equals(other);

        public override int GetHashCode() => (int)((_value * 0x9E3779B97F4A7C15) >> 32);
    }
}
