// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What is known of a glyph with a size and a place within a pixel.</summary>
internal enum CellGlyphKind : byte
{
    /// <summary>There is nothing to see.</summary>
    Empty,

    /// <summary>It has an image.</summary>
    Image,

    /// <summary>It is too large for an image, or has too many lines, so it is drawn as a path.</summary>
    Large,

    /// <summary>It has colors of its own.</summary>
    Painting,
}

/// <summary>The image of a small glyph.</summary>
internal struct CellGlyph
{
    /// <summary>The index of its first byte, or -1 as long as nobody has seen it.</summary>
    public int FirstByte;

    /// <summary>The upper left corner, from the whole pixel in which the glyph has its position.</summary>
    public short Left;

    /// <inheritdoc cref="Left"/>
    public short Top;

    public byte Width;

    public byte Height;

    public CellGlyphKind Kind;

    /// <summary>1, or 3 if each color has a coverage of its own.</summary>
    public byte PartCount;

    /// <summary>Gets how many bytes are from a pixel to its right neighbor.</summary>
    public readonly int Stride => Height + CellGlyphs.Room;

    /// <summary>Gets how many bytes each of its parts has.</summary>
    public readonly int SizeOfPart => CellGlyphs.Room + Width * Stride + CellGlyphs.RoomAtEnd;
}

/// <summary>Keeps the coverage of small glyphs for the renderer without a GPU: a text draws the same letters again and again.</summary>
/// <remarks>
/// <para>
/// An image has one byte for each pixel, column by column, as the cells have their pixels. Above and below each column are three rows without coverage,
/// because a vector has four. Whoever looks at 16 rows at once finds more bytes after the last column too. If each color has a coverage of its own, there
/// are three such images, for red, green and blue.
/// </para>
/// <para>
/// The bytes only depend on the glyph, never on what else is drawn. Whoever draws a frame looks up all glyphs first, and then calls <see cref="Complete"/>.
/// After that, several threads can read.
/// </para>
/// </remarks>
/// <param name="maxSize">About how many bytes it can take.</param>
/// <param name="paintings">The glyphs that have colors of their own.</param>
/// <param name="costPerHelper">How much work there must be for each thread that helps to make them.</param>
internal sealed class CellGlyphs(int maxSize, GlyphPaintings paintings, int costPerHelper)
{
    /// <summary>How many rows without coverage are between two columns.</summary>
    public const int Room = 3;

    /// <summary>How many bytes there are after the room below the last column.</summary>
    public const int RoomAtEnd = TileSize - 1 - Room;

    // The coverage of a byte is a product with this.
    private const float CoverageOfOne = 1f / byte.MaxValue;

    private const int TileSize = TileBuilder.TileSize;

    // What an image takes beside its bytes, in the list and in the dictionary.
    private const int SizeOfEntry = 64;

    // After so many images, their tiles are turned into bytes, and their memory is used again.
    private const int ImagesPerBatch = 256;

    // The outline of an ordinary glyph has less than 1000 edges.
    private const int EdgesPerBatch = 1 << 22;

    // A source can keep the file of a font open, so nothing here holds it. What is in the keys is an object that stands for it.
    private readonly ConditionalWeakTable<GlyphSource, object> _sources = [];
    private readonly TileBatch _batch = new(TileBuilder.MaxEdgesPerTile, helperCount: 0, costPerHelper);
    private readonly float[] _coverage = new float[TileSize * TileSize];
    private UnsafeDictionary<GlyphStrike, uint> _strikes = new();
    private readonly ulong _factorOfKeys = GlyphImageKey.CreateFactor();
    private UnsafeDictionary<GlyphImageKey, int> _indices = new();
    private UnsafeList<CellGlyph> _glyphs = new();
    private UnsafeList<byte> _bytes = new();
    private UnsafeList<WaitingImage> _waiting = new();
    private readonly int _maxSizeOfFrame = maxSize;
    private int _maxSize = maxSize;

    /// <summary>Gets whether something has found no place. Only <see cref="Clear"/> and <see cref="EndPicture"/> change this.</summary>
    public bool IsFull { get; private set; }

    /// <summary>
    /// Gets whether an image stayed empty since the last call of <see cref="Clear"/> or <see cref="BeginFrame"/>, because its outline has too many lines.
    /// From now on, it is <see cref="CellGlyphKind.Large"/>.
    /// </summary>
    public bool HasTooManyLines { get; private set; }

    /// <summary>Sets how many threads can help the one that calls <see cref="Complete"/>.</summary>
    public int MaxHelpers
    {
        set => _batch.MaxHelpers = value;
    }

    /// <summary>Gets for how many glyphs it knows what they are.</summary>
    public int Count => _glyphs.Count;

    /// <summary>Gets how many images it has made since it was created.</summary>
    public long MadeCount { get; private set; }

    /// <summary>Gets how many glyphs it has forgotten since it was created.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>Gets the number of images whose bytes are not there yet.</summary>
    public int WaitingCount => _waiting.Count;

    public FrameCancellation? Cancellation { set => _batch.Cancellation = value; }

    public void DiscardWaiting()
    {
        _bytes.UnsafeSetCount(_waiting[0].FirstByte - Room);
        foreach (ref readonly var part in _waiting.AsSpan())
        {
            ref var image = ref _glyphs[part.Index];
            MadeCount -= image.FirstByte >= 0 ? 1 : 0; // Once for all of its parts
            image.FirstByte = -1;
        }
        _waiting.Clear();
        _batch.Clear();
    }

    /// <summary>Gets about how many bytes the images take.</summary>
    public long Size => _bytes.Count + (long)(_glyphs.Count + _strikes.Count) * SizeOfEntry;

    /// <summary>Gets the size including unused space in the array of glyph pixels.</summary>
    internal long RetainedBytes => Size - _bytes.Count + _bytes.Capacity;

    /// <summary>Frees the glyph cache as a whole if it no longer fits. The frame limit stays the same.</summary>
    public void TrimTo(long bytes)
    {
        if (RetainedBytes > bytes)
        {
            RemovedCount += _glyphs.Count;
            (_strikes, _indices, _glyphs, _bytes) = (new(), new(), new(), new());
        }
    }

    /// <summary>Gets an image.</summary>
    /// <param name="index">What <see cref="GetIndex"/> gave.</param>
    public ref readonly CellGlyph this[int index] => ref _glyphs.UnsafeGetRefAt(index);

    /// <summary>Forgets everything.</summary>
    public void Clear()
    {
        RemovedCount += _glyphs.Count;
        _strikes.Clear();
        _indices.Clear();
        _glyphs.Clear();
        _bytes.Clear();
        _waiting.Clear();
        _batch.Clear();
        (IsFull, HasTooManyLines) = (false, false);
    }

    /// <summary>Says that the images are used for another frame, or for another part of one.</summary>
    public void BeginFrame() => HasTooManyLines = false;

    /// <summary>Gives all bytes to a frame, also if an exception has ended the last one in a picture with a limit.</summary>
    public void ResetMaxSize() => _maxSize = _maxSizeOfFrame;

    /// <summary>Leaves a part of the bytes for what comes after a picture with a limit: see <see cref="PictureReserve"/>.</summary>
    /// <returns>What <see cref="EndPicture"/> needs.</returns>
    public (int MaxSize, bool IsFull) BeginPicture()
    {
        var before = (_maxSize, IsFull);
        _maxSize = PictureReserve.GetMax(_maxSize, (int)Size);
        return before;
    }

    /// <summary>Gives the rest of the bytes to what comes now.</summary>
    /// <param name="before">What <see cref="BeginPicture"/> returned.</param>
    /// <param name="keepsFull">Whether <see cref="IsFull"/> stays, because the caller looks at it later.</param>
    public void EndPicture((int MaxSize, bool IsFull) before, bool keepsFull) => (_maxSize, IsFull) = (before.MaxSize, IsFull && (keepsFull || before.IsFull));

    /// <summary>Gets the number for the glyphs of a source with a size, until <see cref="Clear"/>.</summary>
    /// <param name="source">What gives their outlines.</param>
    /// <param name="matrix">Moves these outlines to pixels, without a translation.</param>
    /// <param name="look">What else makes their images.</param>
    public uint GetStrike(GlyphSource source, in Matrix3x2F64 matrix, GlyphLook look)
    {
        var key = new GlyphStrike(_sources.GetValue(source, static _ => new()), matrix, look);
        ref var strike = ref _strikes.GetValueRefOrNullRef(key, out var exists);
        if (exists)
        {
            return strike;
        }
        if (!HasPlace(SizeOfEntry))
        {
            return 0;
        }
        _strikes.Add(key, (uint)_strikes.Count);
        return (uint)_strikes.Count - 1;
    }

    /// <summary>Finds a glyph. This does not make its bytes yet: often, it cannot be seen.</summary>
    /// <param name="strike">What <see cref="GetStrike"/> gave.</param>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="fraction">Its place within a pixel, from <see cref="SmallGlyphs.GetFraction"/>.</param>
    /// <param name="matrix">The matrix of the strike.</param>
    /// <param name="look">The look of the strike.</param>
    /// <returns>Its index, or -1 if there is no place for it, or was none for another one before.</returns>
    public int GetIndex(uint strike, GlyphSource source, uint glyph, uint fraction, in Matrix3x2F64 matrix, GlyphLook look)
    {
        if (IsFull)
        {
            return -1; // The strike can be wrong
        }
        var key = new GlyphImageKey(strike, glyph, fraction, _factorOfKeys);
        ref var index = ref _indices.GetValueRefOrNullRef(key, out var exists);
        if (exists)
        {
            return index;
        }
        if (!HasPlace(SizeOfEntry))
        {
            return -1;
        }

        // The source can throw, so nothing is added before.
        _glyphs.Add(Create(source, glyph, SmallGlyphs.GetMatrix(matrix, fraction), look));
        _indices.Add(key, _glyphs.Count - 1);
        return _glyphs.Count - 1;
    }

    private bool HasPlace(int size)
    {
        IsFull |= Size + size > _maxSize;
        return !IsFull;
    }

    private CellGlyph Create(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, GlyphLook look)
    {
        if (paintings.IsPainting(source, glyph))
        {
            return new() { Kind = CellGlyphKind.Painting };
        }
        var bounds = matrix.TransformBounds(SmallGlyphs.GetBounds(source, glyph, matrix, look.IsFitted));
        if (bounds.IsEmpty || !bounds.IsFinite)
        {
            return default;
        }
        if (!SmallGlyphs.TryGetPixels(bounds, look.Order, out var pixels))
        {
            return new() { Kind = CellGlyphKind.Large };
        }
        return new()
        {
            FirstByte = -1,
            Left = (short)pixels.Left,
            Top = (short)pixels.Top,
            Width = (byte)pixels.Width,
            Height = (byte)pixels.Height,
            Kind = CellGlyphKind.Image,
            PartCount = (byte)SmallGlyphs.GetPartCount(look.Order),
        };
    }

    /// <summary>Says that an image is seen, so that it gets its bytes.</summary>
    /// <param name="index">What <see cref="GetIndex"/> gave.</param>
    /// <param name="source">What gives the outline.</param>
    /// <param name="glyph">The number of the glyph.</param>
    /// <param name="fraction">Its place within a pixel.</param>
    /// <param name="matrix">The matrix of the strike.</param>
    /// <param name="look">The look of the strike.</param>
    /// <returns>Whether there is a place for them.</returns>
    public bool TryUse(int index, GlyphSource source, uint glyph, uint fraction, in Matrix3x2F64 matrix, GlyphLook look)
    {
        ref var image = ref _glyphs.UnsafeGetRefAt(index);
        if (image.FirstByte >= 0)
        {
            return true;
        }
        var sizeOfPart = image.SizeOfPart;
        if (!HasPlace(sizeOfPart * image.PartCount))
        {
            return false;
        }
        if (_waiting.Count >= ImagesPerBatch)
        {
            Complete();
        }

        MadeCount++;
        image.FirstByte = _bytes.Count;
        var count = _bytes.Count + sizeOfPart * image.PartCount;
        if (count > _bytes.Capacity)
        {
            Grow(count);
        }
        _bytes.UnsafeSetCount(count);
        _bytes.AsSpan()[image.FirstByte..].Clear();
        for (var part = 0; part < image.PartCount; part++)
        {
            var toImage = SmallGlyphs.GetMatrix(matrix, fraction) * Matrix3x2F64.CreateTranslation(SmallGlyphs.GetShift(look.Order, part) - image.Left, -image.Top);
            _waiting.Add(new(index, source, glyph, toImage, look.IsFitted, new(image.Width, image.Height), image.FirstByte + part * sizeOfPart + Room));
        }
        return true;
    }

    // The list would double by itself, also beyond the limit, and take up to twice as much.
    private void Grow(int count)
    {
        var bytes = new UnsafeList<byte>((int)Math.Max(count, Math.Min(2L * _bytes.Capacity, _maxSizeOfFrame)));
        bytes.UnsafeSetCount(_bytes.Count);
        _bytes.CopyTo(bytes.AsSpan());
        _bytes = bytes;
    }

    /// <summary>Makes the bytes of all images that are seen.</summary>
    public void Complete()
    {
        if (_waiting.Count == 0)
        {
            return;
        }
        try
        {
            Make(_waiting.AsSpan(), out var isLeftOut);
            if (isLeftOut)
            {
                // Some outlines have very many edges. If one is too large for a batch of its own, its image stays empty. This must not depend on the others.
                _bytes.AsSpan()[(_waiting[0].FirstByte - Room)..].Clear();
                foreach (ref readonly var image in _waiting.AsSpan())
                {
                    Make(new(in image), out _);
                }
            }
        }
        catch
        {
            DiscardWaiting();
            throw;
        }
        _waiting.Clear();
    }

    private void Make(ReadOnlySpan<WaitingImage> images, out bool isLeftOut)
    {
        foreach (ref readonly var image in images)
        {
            _batch.Add(image.Source, image.Glyph, image.Matrix, new(default, image.Size), image.IsFitted);
        }
        _batch.Run(EdgesPerBatch);
        isLeftOut = false;
        for (var i = 0; i < images.Length; i++)
        {
            var tiles = _batch.GetResult(i);
            isLeftOut |= tiles.IsLeftOut;
            if (tiles.HasTooManyLines)
            {
                // The outline says in each later frame that it is not drawn.
                _glyphs.UnsafeGetRefAt(images[i].Index).Kind = CellGlyphKind.Large;
                HasTooManyLines = true;
            }
            Write(tiles, images[i].Size, _bytes.AsSpan()[images[i].FirstByte..]);
        }
        _batch.Clear();
    }

    // The pixels of an image begin with the first one of its tiles.
    private void Write(in TileBatchResult tiles, Size32 size, Span<byte> bytes)
    {
        var stride = size.Height + Room;
        foreach (ref readonly var span in tiles.Spans)
        {
            int left = tiles.Origin.X + span.Column * TileSize, top = tiles.Origin.Y + span.Row * TileSize;
            var height = Math.Min(TileSize, size.Height - top);
            for (var x = left; x < Math.Min(left + span.Width * TileSize, size.Width); x++)
            {
                bytes.Slice(x * stride + top, height).Fill(byte.MaxValue);
            }
        }
        foreach (ref readonly var tile in tiles.Tiles)
        {
            CellCoverage.Compute(tile, tiles.Edges, tiles.FirstEdge, FillRule.NonZero, _coverage);
            int left = tiles.Origin.X + tile.Column * TileSize, top = tiles.Origin.Y + tile.Row * TileSize;
            var box = tile.Box;
            var lastRow = Math.Min(box.LastRow, size.Height - top - 1);
            for (var column = box.Left; column <= Math.Min(box.LastColumn, size.Width - left - 1); column++)
            {
                // The shader that writes the images rounds in the same way.
                var pixels = bytes.Slice((left + column) * stride + top, lastRow + 1);
                for (var row = box.Top; row < pixels.Length; row++)
                {
                    pixels[row] = (byte)(Math.Clamp(_coverage[column * TileSize + row], 0, 1) * byte.MaxValue + 0.5f);
                }
            }
        }
    }

    /// <summary>Gets the coverage that an image has in a cell.</summary>
    /// <param name="image">The image. Its bytes are complete.</param>
    /// <param name="part">0, or the color if each one has a coverage of its own.</param>
    /// <param name="left">The first column of pixels of the cell, from the one of the image.</param>
    /// <param name="top">Its first row, from the one of the image.</param>
    /// <param name="box">Pixels that both have.</param>
    /// <param name="coverage">Gets the coverage of these pixels, column by column, and 0 for up to three rows above and below them.</param>
    public void Read(in CellGlyph image, int part, int left, int top, TileBox box, Span<float> coverage)
    {
        var stride = image.Stride;
        int firstRow = box.Top & ~3, lastRow = box.LastRow;

        // From the three rows above the first pixel to the three below the last one of the part.
        var bytes = _bytes.AsSpan().Slice(image.FirstByte + part * image.SizeOfPart, Room + image.Width * stride);
        int first = Room + (left + box.Left) * stride + top + firstRow, last = Room + (left + box.LastColumn) * stride + top + (lastRow & ~3);
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, bytes.Length - 4);
        ref var source = ref Unsafe.Add(ref MemoryMarshal.GetReference(bytes), first);
        ref var result = ref MemoryMarshal.GetReference(coverage[..(TileSize * TileSize)]);
        var scale = Vector128.Create(CoverageOfOne);

        // Beside the image, all bytes are 0. But if a clip leaves only some rows of it, a vector also reads others.
        var (rowsAbove, rowsBelow) = (box.Top - firstRow, 3 - (lastRow & 3));
        var isCut = (rowsAbove > 0 && top + box.Top > 0) || (rowsBelow > 0 && top + lastRow + 1 < image.Height);
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = firstRow; row <= lastRow; row += 4)
            {
                var values = Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref source, row - firstRow))).AsByte();
                var numbers = Vector128.WidenLower(Vector128.WidenLower(values)).AsInt32();
                (Vector128.ConvertToSingle(numbers) * scale).StoreUnsafe(ref result, (nuint)(column * TileSize + row));
            }
            if (isCut)
            {
                coverage.Slice(column * TileSize + firstRow, rowsAbove).Clear();
                coverage.Slice(column * TileSize + lastRow + 1, rowsBelow).Clear();
            }
            source = ref Unsafe.Add(ref source, stride);
        }
    }

    /// <summary>Gets the coverage of each value that a byte of an image can have, with the bits that <see cref="Read"/> gives.</summary>
    /// <param name="coverages">Gets the 256 coverages.</param>
    public static void GetCoverages(Span<float> coverages)
    {
        for (var i = 0; i < coverages.Length; i++)
        {
            coverages[i] = i * CoverageOfOne;
        }
    }

    /// <summary>Gets the bytes of an image, which are complete.</summary>
    /// <param name="image">The image.</param>
    /// <param name="column">The first pixel, from the left side of the image.</param>
    /// <param name="row">Its row, from the upper side.</param>
    /// <returns>The bytes from this pixel of the first part on, to the end of the last part. From each pixel of a part, one can read 16 bytes.</returns>
    public ReadOnlySpan<byte> GetBytes(in CellGlyph image, int column, int row)
        => _bytes.AsSpan().Slice(image.FirstByte, image.PartCount * image.SizeOfPart)[(Room + column * image.Stride + row)..];

    // An image that is seen, and whose bytes are not there yet.
    private readonly struct WaitingImage(int index, GlyphSource source, uint glyph, in Matrix3x2F64 matrix, bool isFitted, Size32 size, int firstByte)
    {
        public readonly int Index = index;
        public readonly GlyphSource Source = source;
        public readonly uint Glyph = glyph;
        public readonly Matrix3x2F64 Matrix = matrix;
        public readonly bool IsFitted = isFitted;
        public readonly Size32 Size = size;

        // The first pixel, after the room above it.
        public readonly int FirstByte = firstByte;
    }
}
