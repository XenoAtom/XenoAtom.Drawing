// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>How the shader reads an image. The shaders have the same numbers.</summary>
internal enum GpuImageFilter : uint
{
    /// <summary>The mean of four pixels, from one level or from two.</summary>
    Linear = 0,

    /// <summary>The nearest pixel.</summary>
    Nearest = 1,

    /// <summary>The curve of Catmull and Rom through 16 pixels.</summary>
    Cubic = 2,

    /// <summary>
    /// The mean of four pixels after repeating each column <see cref="GpuImage.NextFirst"/> times and each row <see cref="GpuImage.NextEnd"/> times.
    /// </summary>
    Pixelated = 3,
}

/// <summary>Which numbers the pixels of an image can have, before they are multiplied by their alpha.</summary>
internal enum ImageColors : byte
{
    /// <summary>From 0 to 1, with the primaries of sRGB.</summary>
    Srgb = 0,

    /// <summary>Any number, with the primaries of sRGB.</summary>
    Extended = 1,

    /// <summary>From 0 to 1, with the primaries of Display P3. They become the ones of sRGB after the filter, so a texture needs only 8 bits.</summary>
    DisplayP3 = 2,

    /// <summary>
    /// From 0 to 1, with the primaries of sRGB, and multiplied by the alpha after they were encoded: a texture of another program. Each pixel becomes linear
    /// light before the filter. All bitmaps are converted when a renderer takes them.
    /// </summary>
    EncodedAlpha = 4,

    /// <summary>The same in a texture whose format has sRGB. So the texture unit has decoded the numbers already, which does not fit.</summary>
    DecodedAlpha = 12,
}

/// <summary>What a renderer keeps of an image.</summary>
/// <param name="place">Where the largest level begins in its texture.</param>
/// <param name="size">The size of the largest level. It can be smaller than the image.</param>
/// <param name="levels">The number of levels, with the largest one.</param>
/// <param name="colors">Which numbers its pixels can have.</param>
/// <param name="reduction">
/// How often the image was halved, if each pixel has 2^n × 2^n of the image, and only the last ones have fewer. If this is 0 and the image is larger, its
/// smaller copy is stretched.
/// </param>
/// <param name="beforeReduction">The size of the bitmap before halving it, if it was halved.</param>
/// <param name="partialLevels">How many of the following levels can have a partial last row or column.</param>
internal readonly struct ImagePlace(Point32 place, Size32 size, int levels, ImageColors colors, int reduction = 0, Size32 beforeReduction = default, int partialLevels = 0)
{
    public readonly Point32 Place = place;
    public readonly Size32 Size = size;
    public readonly int Levels = levels;
    public readonly ImageColors Colors = colors;
    public readonly byte PartialLevels = (byte)partialLevels;
    public readonly int Reduction = reduction;
    public readonly Size32 BeforeReduction = beforeReduction == default ? size : beforeReduction;

    /// <summary>Gets what shows a part of the image, in pixels of <see cref="Size"/>.</summary>
    /// <param name="part">The part, in pixels of the image. It is not empty.</param>
    /// <param name="image">The size of the image of the command.</param>
    public RectF64 GetPart(RectF64 part, Size32 image)
    {
        // A fallback covers the original image, but its last column or row after halving can have fewer pixels.
        part = MapPart(part, image, BeforeReduction);
        if (BeforeReduction == Size)
        {
            return part;
        }
        // A thin border can have no whole row, but still have whole columns, or the other way around.
        var source = ImageLevels.GetPixels(BeforeReduction, part);
        var pixels = Reduction > 0 ? ImageLevels.GetHalvedPixels(source, BeforeReduction, Reduction)
            : ImageLevels.GetPixelsOfCopy(source, BeforeReduction, BeforeReduction, Size);
        var x = Reduction > 0 ? 1.0 / (1L << Reduction) : (double)Size.Width / BeforeReduction.Width;
        var y = Reduction > 0 ? x : (double)Size.Height / BeforeReduction.Height;
        var (columns, rows) = (pixels.Left < pixels.Right, pixels.Top < pixels.Bottom);
        return new(columns ? pixels.Left : part.Left * x, rows ? pixels.Top : part.Top * y,
            columns ? pixels.Right : part.Right * x, rows ? pixels.Bottom : part.Bottom * y);
    }

    /// <summary>Maps the edges of a part to an image of another size.</summary>
    public static RectF64 MapPart(RectF64 part, Size32 image, Size32 mapped)
    {
        if (mapped == image)
        {
            return part;
        }
        var (left, right) = ScaleEdges(part.Left, part.Right, image.Width, mapped.Width);
        var (top, bottom) = ScaleEdges(part.Top, part.Bottom, image.Height, mapped.Height);
        return new(left, top, right, bottom);
    }

    /// <summary>Maps a nonempty interval to another size. Even far outside, it must still show the border.</summary>
    public static (double First, double Last) ScaleEdges(double start, double end, int from, int to)
    {
        if (from == to)
        {
            return (start, end);
        }
        var first = ScaleEdge(start);
        return (first, Math.Max(ScaleEdge(end), Math.BitIncrement(first)));

        // Divide last for whole pixels. Outside, even the result can overflow. Leave room for the second edge.
        double ScaleEdge(double edge) => edge >= 0 && edge <= from ? edge * to / from
            : Math.Clamp(edge * ((double)to / from), double.MinValue, Math.BitDecrement(double.MaxValue));
    }
}

/// <summary>An image that a draw shows, or a part of it. It has the size of a <see cref="GpuPaint"/>, and a place among them.</summary>
/// <remarks>Pairs are those of <see cref="Pack"/>.</remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuImage
{
    // A matrix that turns or moves an image is not exact. So little does not make it smaller.
    private const double MaxScaleError = 1e-6;

    // The same for an image whose pixels lie whole in those of the target: over 65,536 pixels, the middle of a pixel stays where it is.
    private const double MaxCopyScaleError = 1e-10;
    private const double MaxCopyMoveError = 1e-5;

    private const int ColorsShift = 28;

    /// <summary>
    /// The bit of <see cref="Flags"/> for a part of a large image, see <c>LargeImageDraw</c>. Its matrix leads to the pixels of <see cref="Level"/>, and
    /// <see cref="Place"/> and <see cref="Size"/> are the way from there to the pixels of the texture.
    /// </summary>
    public const uint WindowFlag = 1u << 15;

    // Whether there is a tint. Its place is in the upper bits of the level.
    private const uint FlagTint = 1 << 14;
    private const int BitsOfLevel = 5;

    /// <summary>
    /// From pixels to the ones of the largest level of the image: the two columns. With an <see cref="ImageTile"/>, a place counts from the first pixel that
    /// can be read, and all that can be read is one tile.
    /// </summary>
    public Vector4 Matrix;

    /// <summary>What the matrix adds.</summary>
    public Vector2 Offset;

    // Bit 12 marks Display P3 target primaries (bits 16–19 hold the lower 4 bits of GpuPaintTarget).
    private const uint TargetDisplayP3Flag = 0x00001000u;

    /// <summary>
    /// Bits 0–7 hold the paint kind, 8–11 the tile mode of the columns. Bit 12 marks Display P3 target primaries, 13 is free, 14 marks a tint and 15 marks a window.
    /// Bits 16–19 hold the target, 20–23 the filter, 24–27 the tile mode of the rows and 28–31 the <see cref="ImageColors"/>.
    /// </summary>
    public uint Flags;

    /// <summary>The place of the texture in the array of the draw call.</summary>
    public uint Texture;

    /// <summary>The first pixel to read in the larger of the two levels.</summary>
    public uint First;

    /// <summary>The end of the pixels to read there.</summary>
    public uint End;

    /// <summary>The first pixel to read in the next level, or how often Pixelated repeats a column.</summary>
    public uint NextFirst;

    /// <summary>The end of the pixels to read there, or how often Pixelated repeats a row.</summary>
    public uint NextEnd;

    /// <summary>Where the largest level of the image begins in the texture.</summary>
    public uint Place;

    /// <summary>The size of the largest level. With an <see cref="ImageTile"/>, the one of a tile in it.</summary>
    public uint Size;

    /// <summary>The larger of the two levels: <see cref="FirstLevel"/>. With a tint, the bits above it are <see cref="Tint"/>.</summary>
    public uint Level;

    /// <summary>The share of the next level.</summary>
    public float NextShare;

    // A window, a tint and all colors except sRGB need the full shader.
    internal static bool IsRare(uint flags) => HasTiles(flags) || (flags & (FlagTint | WindowFlag | (0xFu << ColorsShift))) != 0
        || (GpuImageFilter)((flags >> 20) & 0xF) is not (GpuImageFilter.Linear or GpuImageFilter.Nearest);

    /// <summary>Gets whether something else than its last pixels is outside of an image.</summary>
    public static bool HasTiles(uint flags) => (ImageTile)((flags >> 8) & 0xF) != ImageTile.Clamp || (ImageTile)((flags >> 24) & 0xF) != ImageTile.Clamp;

    /// <summary>Gets which numbers the pixels can have.</summary>
    public static ImageColors GetColors(uint flags) => (ImageColors)(flags >> ColorsShift);

    /// <summary>Puts two numbers together: x in the lower 16 bits, and y in the upper ones.</summary>
    public static uint Pack(int x, int y) => (uint)x | (uint)y << 16;

    /// <summary>Gets a rectangle whose corners are pairs.</summary>
    public static Rect32 UnpackRect(uint first, uint end) => new((int)(first & 0xFFFF), (int)(first >> 16), (int)(end & 0xFFFF), (int)(end >> 16));

    /// <summary>Gets what the target needs instead of colors in linear light.</summary>
    public readonly GpuPaintTarget Target => (GpuPaintTarget)(Flags >> 16 & 0xF) | ((Flags & TargetDisplayP3Flag) != 0 ? GpuPaintTarget.DisplayP3 : 0);

    /// <summary>Gets the larger of the two levels.</summary>
    public readonly int FirstLevel => (int)(Level & ((1 << BitsOfLevel) - 1));

    /// <summary>Gets the index of the <see cref="GpuGradientStop"/> with the one color that the target gets for all pixels, or -1 if they keep their colors.</summary>
    public readonly int Tint => (Flags & FlagTint) != 0 ? (int)(Level >> BitsOfLevel) : -1;

    /// <summary>Lets all pixels get one color, multiplied by their alpha.</summary>
    /// <param name="stop">The index of the stop with what the target gets.</param>
    public void SetTint(int stop)
    {
        Flags |= FlagTint;
        Level |= (uint)stop << BitsOfLevel;
    }

    /// <summary>Gets whether it reads more than the largest level.</summary>
    public readonly bool HasNextLevels => FirstLevel > 0 || NextShare > 0;

    /// <summary>Finds out whether each pixel shows exactly one of the largest level, without a scale and on whole pixels.</summary>
    /// <param name="way">How far a pixel of the image is from the one of the target.</param>
    public readonly bool TryGetCopy(out Point32 way)
    {
        way = new((int)Offset.X, (int)Offset.Y);
        var isCopy = (GpuImageFilter)((Flags >> 20) & 0xF) == GpuImageFilter.Nearest && (Flags & FlagTint) == 0 && Matrix == new Vector4(1, 0, 0, 1) && Offset == new Vector2(way.X, way.Y);
        if (HasTiles(Flags))
        {
            var first = UnpackRect(First, End);
            way = new(way.X + first.Left, way.Y + first.Top);
        }
        return isCopy;
    }

    /// <summary>Creates the paint before the nine parts of an image.</summary>
    /// <param name="matrix">Moves a pixel of the target to the space of the edges.</param>
    /// <param name="first">The index of the first part among the paints.</param>
    /// <param name="middle">Where the part in the middle is. An edge that is infinite has no part behind it.</param>
    public static GpuPaint CreateParts(in Matrix3x2F64 matrix, int first, RectF64 middle)
    {
        var result = new GpuPaint
        {
            Flags = (uint)GpuPaintKind.ImageInParts,
            FirstStop = (uint)first,
            Start = new(Clamp(middle.Left), Clamp(middle.Top), Clamp(middle.Right), Clamp(middle.Bottom)),
        };
        if (PaintTable.IsSmall(matrix))
        {
            result.Matrix = new((float)matrix.M11, (float)matrix.M12, (float)matrix.M21, (float)matrix.M22);
            result.Offset = new((float)matrix.M31, (float)matrix.M32);
        }
        return result;

        // A GPU need not know infinity.
        static float Clamp(double value) => (float)Math.Clamp(value, -float.MaxValue, float.MaxValue);
    }

    /// <summary>
    /// Gets whether it draws a smaller copy of an image larger than this copy, so that the image has pixels that would make it sharper. If it also reads a level
    /// that is smaller than the copy, it would do the same with all of the image.
    /// </summary>
    /// <param name="copy">The size of the copy, which is the largest level.</param>
    /// <param name="image">The size of the image.</param>
    public readonly bool EnlargesCopy(Size32 copy, Size32 image) => !HasNextLevels && Enlarges(copy, image);

    /// <summary>Gets whether it draws a level of an image larger than this level, in a direction in which the image has more pixels.</summary>
    /// <param name="level">The size of the level.</param>
    /// <param name="image">The size of the image.</param>
    public readonly bool Enlarges(Size32 level, Size32 image)
    {
        // An image with one row only has fewer columns, and one that is stretched can need them alone, so each side counts for itself. One of nine parts can be empty.
        return Matrix != default && ((level.Width < image.Width && IsEnlarged(Matrix.X, Matrix.Z)) || (level.Height < image.Height && IsEnlarged(Matrix.Y, Matrix.W)));

        // How far one goes in the columns, or in the rows, with a step to the next pixel.
        static bool IsEnlarged(float x, float y) => new Vector2(x, y).Length() < 1 - MaxScaleError;
    }

    /// <summary>
    /// Lets it read only some of the pixels that it could read until now. It stays at a larger level if a smaller one has none of them. It has no
    /// <see cref="ImageTile"/>.
    /// </summary>
    /// <param name="image">What the renderer has of the image.</param>
    /// <param name="part">The pixels of the largest level. It is not empty.</param>
    public void SetPart(in ImagePlace image, RectF64 part)
    {
        var levels = new ImageLevels(image.Size, part, FirstLevel + (double)NextShare, image.PartialLevels);
        First = Pack(levels.Pixels.Left, levels.Pixels.Top);
        End = Pack(levels.Pixels.Right, levels.Pixels.Bottom);
        if ((GpuImageFilter)((Flags >> 20) & 0xF) != GpuImageFilter.Pixelated)
        {
            NextFirst = Pack(levels.NextPixels.Left, levels.NextPixels.Top);
            NextEnd = Pack(levels.NextPixels.Right, levels.NextPixels.Bottom);
        }
        (Level, NextShare) = (Level - (uint)FirstLevel + (uint)levels.Level, levels.NextShare);
    }

    /// <summary>Gets the pixels of a tile: up to the nearest edges between two pixels, but at least the pixel that it covers most.</summary>
    /// <param name="part">The tile. It has at least a part of one pixel of the image.</param>
    /// <param name="size">The size of the image.</param>
    public static Rect32 GetTile(RectF64 part, Size32 size)
    {
        var ((left, right), (top, bottom)) = (Round(part.Left, part.Right, size.Width), Round(part.Top, part.Bottom, size.Height));
        return new(left, top, right, bottom);

        static (int Start, int End) Round(double start, double end, int size)
        {
            var first = Math.Clamp(Math.Round(start, MidpointRounding.AwayFromZero), 0, size);
            var last = Math.Clamp(Math.Round(end, MidpointRounding.AwayFromZero), 0, size);
            if (first >= last)
            {
                // Compare the two overlaps directly. Their midpoint could round to the edge.
                first = Math.Clamp(first - start > end - first ? first - 1 : first, 0, size - 1);
                last = first + 1;
            }
            return ((int)first, (int)last);
        }
    }

    /// <summary>Gets how many pixels of an image are in one pixel of the target.</summary>
    /// <param name="matrix">Moves a pixel of the target to the pixels of the image.</param>
    /// <param name="filter">
    /// The filter. For <see cref="ImageFilter.Pixelated"/>, it is the larger number of the two directions of the image, because each of them has its own multiple,
    /// however the image is turned. For the others, it is the one of the two directions of the target.
    /// </param>
    public static double GetScale(in Matrix3x2F64 matrix, ImageFilter filter) => filter == ImageFilter.Pixelated
        ? Math.Max(double.Hypot(matrix.M11, matrix.M21), double.Hypot(matrix.M12, matrix.M22))
        : Math.Max(Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12), Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22));

    // Inlining this into ImagePaints.Create on ARM64 leaves a call for the filter and another for the flags of every image.
    /// <summary>Creates an image, without its texture.</summary>
    /// <param name="image">What the renderer has of it.</param>
    /// <param name="source">The image.</param>
    /// <param name="part">The pixels to show. It is not empty. With a tile, it has at least one pixel of the image.</param>
    /// <param name="matrix">Moves a pixel of the target to the pixels of the image.</param>
    /// <param name="filter">The filter.</param>
    /// <param name="pattern">The pattern, or null for a draw of the image.</param>
    /// <param name="target">What the target gets.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GpuImage Create(in ImagePlace image, ImageSource source, RectF64 part, in Matrix3x2F64 matrix, ImageFilter filter, ImagePattern? pattern, GpuPaintTarget target)
    {
        var size = source.Size;
        var toPixels = matrix;
        if (image.Size != size || image.BeforeReduction != size)
        {
            part = image.GetPart(part, size);
            var mapped = image.Reduction > 0 ? image.BeforeReduction : image.Size;
            if (size != mapped)
            {
                toPixels *= Matrix3x2F64.CreateScale((double)mapped.Width / size.Width, (double)mapped.Height / size.Height);
            }
            if (image.Reduction > 0)
            {
                toPixels *= Matrix3x2F64.CreateScale(1.0 / (1L << image.Reduction));
            }
        }

        var tile = image.Size;
        var count = image.Levels;
        var (columns, rows) = (ImageTile.Clamp, ImageTile.Clamp);
        if (pattern is not null)
        {
            (columns, rows) = (pattern.TileX, pattern.TileY);
            tile = SetTile(image.Size, ref part, ref toPixels, ref count, columns, rows);
        }
        var scale = GetScale(toPixels, filter);
        if (!IsUsable(toPixels, scale))
        {
            // The whole image is in much less than a pixel. A large translation alone does not change its size.
            toPixels = new(0, 0, 0, 0, part.Center.X, part.Center.Y);
            scale = double.PositiveInfinity;
        }

        var isAligned = TryAlign(ref toPixels, scale, out var step);
        var isSmaller = IsSmaller(scale);
        var multiple = GetMultiple(toPixels, filter);
        var hasLevels = UsesLevels(filter, isSmaller, multiple);
        var level = hasLevels ? ImageLevels.GetLevel(image.Size, count, part, isAligned ? step : scale, isAligned) : 0;
        var levels = new ImageLevels(image.Size, part, level, image.PartialLevels);
        var gpuFilter = GetFilter(filter, isSmaller, isCopy: isAligned && step == 1, multiple);
        return new()
        {
            Matrix = new((float)toPixels.M11, (float)toPixels.M12, (float)toPixels.M21, (float)toPixels.M22),
            Offset = new((float)Reduce(toPixels.M31, tile.Width, columns), (float)Reduce(toPixels.M32, tile.Height, rows)),
            Flags = CreateFlags(gpuFilter, image.Colors, target, columns, rows),
            First = Pack(levels.Pixels.Left, levels.Pixels.Top),
            End = Pack(levels.Pixels.Right, levels.Pixels.Bottom),
            NextFirst = gpuFilter == GpuImageFilter.Pixelated ? (uint)multiple.Width : Pack(levels.NextPixels.Left, levels.NextPixels.Top),
            NextEnd = gpuFilter == GpuImageFilter.Pixelated ? (uint)multiple.Height : Pack(levels.NextPixels.Right, levels.NextPixels.Bottom),
            Place = Pack(image.Place.X, image.Place.Y),
            Size = Pack(tile.Width, tile.Height),
            Level = (uint)levels.Level,
            NextShare = levels.NextShare,
        };

        // Take the remainder before rounding to float. For a distant pattern even a double can lose the last period in a subtraction.
        static double Reduce(double offset, int size, ImageTile tile)
            => tile is ImageTile.Repeat or ImageTile.Mirror ? offset % (2.0 * size) : Math.Clamp(offset, -float.MaxValue, float.MaxValue);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size32 SetTile(Size32 size, ref RectF64 part, ref Matrix3x2F64 toPixels, ref int count, ImageTile columns, ImageTile rows)
    {
        var tile = size;
        var pixels = GetTile(part, size);
        if (pixels.Size != size)
        {
            // For a live image the tile has no copy of its own. Stop before a smaller level would lose either edge.
            count = Math.Min(count, ImageLevels.GetTileLevels(size, pixels));
        }
        if ((columns, rows) != (ImageTile.Clamp, ImageTile.Clamp))
        {
            // The shader counts from the first pixel of the tile. With clamp alone it counts from the start of the image.
            tile = pixels.Size;
            toPixels *= Matrix3x2F64.CreateFromRects(part, new(PointF64.Zero, tile));
        }
        else if (part != pixels)
        {
            toPixels *= Matrix3x2F64.CreateFromRects(part, pixels);
        }
        part = pixels;
        return tile;
    }

    /// <summary>Gets how often to repeat each pixel in x and y before filtering, or zero to filter the image itself.</summary>
    public static Size32 GetMultiple(in Matrix3x2F64 matrix, ImageFilter filter)
    {
        return filter == ImageFilter.Pixelated ? GetPixelMultiple(matrix) : default;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Size32 GetPixelMultiple(in Matrix3x2F64 matrix)
    {
        if (matrix.M11 == 0 && matrix.M12 == 0 && matrix.M21 == 0 && matrix.M22 == 0)
        {
            return default;
        }
        var x = Count(matrix.M11, matrix.M21);
        var y = Count(matrix.M12, matrix.M22);
        return (x, y) == (1, 1) ? default : new(x, y);

        static int Count(double x, double y)
        {
            // Inverting a rotation can put an exact half a few steps below the tie. At 1.5 this would switch to smaller levels.
            var scale = 1 / double.Hypot(x, y);
            return (int)Math.Clamp(Math.Floor(scale + 0.5 + scale * 1e-15), 1, int.MaxValue);
        }
    }

    /// <summary>Gets whether a draw needs the smaller copies. If one direction repeats pixels, read the original in both.</summary>
    public static bool UsesLevels(ImageFilter filter, bool isSmaller, Size32 multiple)
        => isSmaller && multiple == default && filter is ImageFilter.LinearMipmap or ImageFilter.Cubic or ImageFilter.Pixelated;

    /// <summary>Gets whether a matrix gives places in the image. With a larger scale, the whole image is in much less than a pixel.</summary>
    /// <param name="toPixels">Moves a pixel of the target to the pixels of the image.</param>
    /// <param name="scale">Its <see cref="GetScale"/>.</param>
    public static bool IsUsable(in Matrix3x2F64 toPixels, double scale) => toPixels.IsFinite && !(scale >= 1e30);

    /// <summary>Gets whether an image is drawn smaller than it is.</summary>
    /// <param name="scale">The <see cref="GetScale"/> of its matrix.</param>
    public static bool IsSmaller(double scale) => scale > 1 + MaxScaleError;

    /// <summary>Finds out whether an image has its own size or 1/2, 1/4 and so on of it, is not turned, and has whole pixels in each pixel. The matrix then becomes exact.</summary>
    /// <param name="toPixels">Moves a pixel of the target to the pixels of the image.</param>
    /// <param name="scale">Its <see cref="GetScale"/>.</param>
    /// <param name="step">The nearest of 1, 2, 4 and so on.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryAlign(ref Matrix3x2F64 toPixels, double scale, out int step)
    {
        step = scale is > 1.5 and < 1 << 17 ? 1 << Math.ILogB(scale * 1.25) : 1;
        var (x, y) = (Math.Round(toPixels.M31 / step) * step, Math.Round(toPixels.M32 / step) * step);
        if (!(Math.Abs(toPixels.M11 - step) <= MaxCopyScaleError && Math.Abs(toPixels.M12) <= MaxCopyScaleError && Math.Abs(toPixels.M21) <= MaxCopyScaleError
            && Math.Abs(toPixels.M22 - step) <= MaxCopyScaleError && Math.Abs(toPixels.M31 - x) <= MaxCopyMoveError && Math.Abs(toPixels.M32 - y) <= MaxCopyMoveError))
        {
            return false;
        }
        toPixels = new(step, 0, 0, step, x, y);
        return true;
    }

    /// <summary>Gets the <see cref="Flags"/>.</summary>
    /// <param name="filter">How the shader reads the image.</param>
    /// <param name="colors">Which numbers its pixels can have.</param>
    /// <param name="target">What the target gets.</param>
    /// <param name="columns">What is at the left and at the right of the image.</param>
    /// <param name="rows">What is above and below the image.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint CreateFlags(GpuImageFilter filter, ImageColors colors, GpuPaintTarget target, ImageTile columns = ImageTile.Clamp, ImageTile rows = ImageTile.Clamp)
    {
        if (colors == ImageColors.Srgb)
        {
            target &= ~GpuPaintTarget.Clipped; // It is already
        }
        var targetP3 = (target & GpuPaintTarget.DisplayP3) != 0 ? TargetDisplayP3Flag : 0u;
        return (uint)GpuPaintKind.Image | (uint)columns << 8 | targetP3 | ((uint)target & 0xFu) << 16 | (uint)filter << 20 | (uint)rows << 24 | (uint)colors << ColorsShift;
    }

    /// <summary>Gets how the shader reads an image.</summary>
    /// <param name="filter">What the picture asks for.</param>
    /// <param name="isSmaller">Whether the image is drawn smaller than it is.</param>
    /// <param name="isCopy">Whether each pixel shows exactly one of the image.</param>
    /// <param name="multiple">What <see cref="GetMultiple"/> gave.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GpuImageFilter GetFilter(ImageFilter filter, bool isSmaller, bool isCopy, Size32 multiple) => filter switch
    {
        ImageFilter.Nearest => GpuImageFilter.Nearest,
        ImageFilter.Cubic when !isSmaller => GpuImageFilter.Cubic, // It also cuts a color off at its alpha, so it is never a plain copy

        // To read only this pixel gives the same as a linear filter, and is the fastest.
        _ when isCopy => GpuImageFilter.Nearest,
        _ when multiple != default => GpuImageFilter.Pixelated,
        _ => GpuImageFilter.Linear,
    };
}
