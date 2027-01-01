// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Gpu;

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
    private TileTable<GlyphKey> _glyphs = new();
    private TileTable<GlyphKey> _otherGlyphs = new();

    // Each source with a matrix has a number, so the keys of its glyphs are short. The numbers of images are other ones: they go with the atlas, and tiles
    // stay when it starts again.
    private UnsafeDictionary<GlyphStrike, TileStrike> _tileStrikes = new();
    private UnsafeDictionary<GlyphStrike, TileStrike> _otherTileStrikes = new();
    private ulong _lastTileStrike;

    // Each source with a size on the screen has a number, and the images of a run only differ in what comes after it.
    private UnsafeDictionary<GlyphStrike, uint> _strikes = new();
    private readonly ulong _factorOfImageKeys = GlyphImageKey.CreateFactor();
    private UnsafeDictionary<GlyphImageKey, int> _imageIndices = new();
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

    /// <summary>Gets for how many small glyphs it knows what they are.</summary>
    public int ImageCount => _images.Count;

    /// <summary>Gets how many images of glyphs were made since the cache was created.</summary>
    public long MadeImageCount { get; private set; }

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
    /// <param name="fraction">Its place within a pixel, from <see cref="SmallGlyphs.GetFraction"/>.</param>
    /// <param name="matrix">The matrix of the strike.</param>
    /// <param name="look">The look of the strike.</param>
    /// <returns>The image, until the next call.</returns>
    public ref readonly GlyphImage GetImage(uint strike, GlyphSource source, uint glyph, uint fraction, in Matrix3x2F64 matrix, GlyphLook look = default)
    {
        var key = new GlyphImageKey(strike, glyph, fraction, _factorOfImageKeys);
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
            AddImage(source, glyph, SmallGlyphs.GetMatrix(matrix, fraction), look);
        }
        else if (_waitingImages.Count > 0 && index >= _waitingImages[0].Image)
        {
            Share(index);
        }
        ref var image = ref _images.UnsafeGetRefAt(index);
        if (image.LastFrame != (int)_clock.Frame)
        {
            image.LastFrame = (int)_clock.Frame;
            var area = GlyphShelves.GetArea((int)(image.Size & 0xFFFF) * SmallGlyphs.GetPartCount(look.Order), (int)(image.Size >> 16));
            _imageDemand += area;
            _imagesInUse += image.Place == GlyphImage.NoPlace ? 0 : area;
            LacksSubpixels |= look.Order != SubpixelOrder.None && image.Place == GlyphImage.NoPlace && image.Size is not (0 or GlyphImage.LargeSize or GlyphImage.PaintingSize);
        }
        return ref image;
    }

    // The images wait in the order of their numbers. One with several colors is there for each of them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Share(int image)
    {
        var (first, end) = (0, _waitingImages.Count);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            (first, end) = _waitingImages[middle].Image < image ? (middle + 1, end) : (first, middle);
        }
        for (; first < _waitingImages.Count && _waitingImages[first].Image == image; first++)
        {
            _batch.Share(_waitingImages[first].Job);
        }
    }

    // Gets the object that stands for a source in the keys.
    private object GetIdentity(GlyphSource source) => _sources.GetValue(source, static _ => new());

    /// <summary>Gets how many numbers <see cref="GetTileStrike"/> still knows.</summary>
    public int TileStrikeCount => _tileStrikes.Count;

    /// <summary>Gets the number for the tiles of the glyphs of a source with a matrix.</summary>
    /// <param name="source">What gives their outlines.</param>
    /// <param name="matrix">Moves these outlines to pixels. Its translation does not matter.</param>
    /// <param name="isFitted">Whether <see cref="GlyphFit"/> changes them.</param>
    /// <returns>The number, which is never 0. It is valid in the current frame, until <see cref="Clear"/>.</returns>
    /// <remarks>
    /// <para>
    /// Ask again for each run in each frame. A run has no number of its own: another run with the same font and size gets the same one, also when the
    /// first is gone. Another font, size or direction gets another one.
    /// </para>
    /// <para>
    /// <see cref="Compact"/> forgets a number together with its last tiles, and no number comes twice. So a text that comes back finds its tiles as long as
    /// they are there, and never those of something else. After <see cref="GpuRenderer.Trim"/> and with another device, there is another cache.
    /// </para>
    /// </remarks>
    public ulong GetTileStrike(GlyphSource source, in Matrix3x2F64 matrix, bool isFitted = false)
    {
        ref var strike = ref _tileStrikes.GetValueRefOrAddDefault(new(GetIdentity(source), matrix, new(SubpixelOrder.None, isFitted)), out var exists);
        if (!exists)
        {
            strike.Number = ++_lastTileStrike;
        }
        if (strike.LastUse.Frame != _clock.Frame)
        {
            strike.IsReused = exists;
            strike.LastUse = _clock.Use(strike.LastUse);
        }
        return strike.Number;
    }

    /// <summary>Gets the tiles of the outline of a glyph.</summary>
    /// <param name="strike">What <see cref="GetTileStrike"/> gave for the source and the matrix.</param>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="placement">Where it is.</param>
    /// <param name="isFitted">Whether <see cref="GlyphFit"/> changes the outline.</param>
    /// <returns>The index of the tiles, until <see cref="Compact"/> or <see cref="Clear"/>.</returns>
    [SkipLocalsInit]
    public int GetTiles(ulong strike, GlyphSource source, uint glyph, in TilePlacement placement, bool isFitted = false)
    {
        var index = Find(ref _glyphs, new(strike, glyph, placement.Fraction), placement, out var isNew);
        if (isNew)
        {
            ref var tiles = ref this[index];
            tiles.Job = _batch.Add(source, glyph, placement.Matrix, tiles.Region, isFitted);
        }
        return index;
    }

    // The rule is the one of the tiles, and a strike is used whenever one of its tiles is. So it stays at least as long as they do.
    private void KeepTileStrikes(int maxAge)
    {
        foreach (var (key, strike) in _tileStrikes)
        {
            if (IsKept(strike.LastUse, strike.IsReused, maxAge))
            {
                _otherTileStrikes.Add(key, strike);
            }
        }
        _tileStrikes.Clear();
        (_tileStrikes, _otherTileStrikes) = (_otherTileStrikes, _tileStrikes);
    }

    /// <summary>Gets whether a glyph is in <see cref="Paintings"/>. A painting that cannot be recorded is drawn as an outline.</summary>
    /// <param name="source">What paints it.</param>
    /// <param name="glyph">The number of the glyph.</param>
    public bool IsPainting(GlyphSource source, uint glyph) => source.GetKind(glyph) == GlyphKind.Painting && Paintings.Get(source, glyph, Colors.Black) is not null;

    private void AddImage(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, GlyphLook look)
    {
        _images.Add(new() { Place = GlyphImage.NoPlace });
        ref var image = ref _images.UnsafeGetRefAt(_images.Count - 1);
        if (IsPainting(source, glyph))
        {
            image.Size = GlyphImage.PaintingSize;
            return;
        }
        var bounds = matrix.TransformBounds(SmallGlyphs.GetBounds(source, glyph, matrix, look.IsFitted));
        if (bounds.IsEmpty || !bounds.IsFinite)
        {
            return;
        }
        if (!SmallGlyphs.TryGetPixels(bounds, look.Order, out var pixels))
        {
            image.Size = GlyphImage.LargeSize;
            return;
        }

        (image.Left, image.Top) = ((short)pixels.Left, (short)pixels.Top);
        image.Size = (uint)pixels.Width | ((uint)pixels.Height << 16);
        var partCount = SmallGlyphs.GetPartCount(look.Order);
        var height = AtlasCapacity / AtlasStore.Columns * TileBuilder.TileSize;
        if (!_shelves.TryAdd(pixels.Width * partCount, pixels.Height, height - (AtlasCount + AtlasStore.Columns - 1) / AtlasStore.Columns * TileBuilder.TileSize, out var x, out var bottom))
        {
            IsAtlasFull = true;
            return;
        }
        MadeImageCount++;
        image.Place = (uint)x | ((uint)(height - bottom) << 16);
        for (var i = 0; i < partCount; i++)
        {
            var toImage = matrix * Matrix3x2F64.CreateTranslation(SmallGlyphs.GetShift(look.Order, i) - pixels.Left, -pixels.Top);
            _waitingImages.Add((_images.Count - 1, _batch.Add(source, glyph, toImage, new(0, 0, pixels.Width, pixels.Height), look.IsFitted), image.Place + (uint)(i * pixels.Width)));
        }
    }

    // Lets the GPU write all pixels of the images whose tiles were just made. The atlas can have other ones from before. Returns why some stay empty.
    private RenderLimitKinds CompleteImages(int maxNewEdges)
    {
        const int size = TileBuilder.TileSize;
        const int columns = (SmallGlyphs.MaxWidth + size) / size, rows = SmallGlyphs.MaxHeight / size;
        Span<GpuInstance> tiles = stackalloc GpuInstance[columns * rows];
        var limits = RenderLimitKinds.None;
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
                var remaining = (int)PictureReserve.GetMaxOf(maxNewEdges, result.Picture) - _newEdges.Count;
                for (var j = i; j < waiting.Length && waiting[j].Image == index; j++)
                {
                    var part = j == i ? result : _batch.GetResult(waiting[j].Job);
                    if (part.HasTooManyLines || part.IsLeftOut || part.Edges.Length > remaining)
                    {
                        // The edges of an image are only needed once, so the next frame has more room for those that are missing now.
                        limits |= part.HasTooManyLines ? RenderLimitKinds.Paths : RenderLimitKinds.Memory;
                        image.Place = GlyphImage.NoPlace;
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
        if (limits != RenderLimitKinds.None)
        {
            // A run kept before the tiles were made must look up its images again and retry the missing ones with tiles.
            Generation++;
        }
        if ((limits & RenderLimitKinds.Paths) != 0)
        {
            foreach (var (index, job, _) in waiting)
            {
                if (_batch.GetResult(job).HasTooManyLines)
                {
                    _images.UnsafeGetRefAt(index).Size = GlyphImage.LargeSize; // Its tiles say in each later frame that it is not drawn
                }
            }
        }
        _waitingImages.Clear();
        return limits;
    }

    private void ClearImages()
    {
        RemovedCount += _images.Count;
        _strikes.Clear();
        _imageIndices.Clear();
        _images.Clear();
        _waitingImages.Clear();
        FieldHelper.Clear(ref _shelves);
        (_imageDemand, _imagesInUse, LacksSubpixels) = (0, 0, false);
        Generation++;
    }

    private struct TileStrike
    {
        public ulong Number;
        public FrameUse LastUse;
        public bool IsReused;
    }

    /// <summary>What makes the tiles of a glyph.</summary>
    internal readonly struct GlyphKey(ulong strike, uint glyph, uint fraction) : ITileKey<GlyphKey>
    {
        private readonly ulong _strike = strike;
        private readonly ulong _glyph = glyph | ((ulong)fraction << 32);

        public bool HasSameTiles(in GlyphKey other) => _strike == other._strike && _glyph == other._glyph;

        public ulong GetHash(in TileHash hash) => TileHash.Finish(hash.Get(0, _strike) + hash.Get(1, _glyph));
    }
}
