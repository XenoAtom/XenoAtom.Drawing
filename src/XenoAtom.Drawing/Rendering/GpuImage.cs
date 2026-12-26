// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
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
}

/// <summary>What a renderer keeps of an image.</summary>
/// <param name="place">Where the largest level begins in its texture.</param>
/// <param name="size">The size of the largest level. It can be smaller than the image.</param>
/// <param name="levels">The number of levels, with the largest one.</param>
/// <param name="colors">Which numbers its pixels can have.</param>
internal readonly struct ImagePlace(Point32 place, Size32 size, int levels, ImageColors colors)
{
    public readonly Point32 Place = place;
    public readonly Size32 Size = size;
    public readonly int Levels = levels;
    public readonly ImageColors Colors = colors;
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

    // Where the ImageColors are in the flags.
    private const int ColorsShift = 28;

    /// <summary>From pixels to the ones of the largest level of the image: the two columns.</summary>
    public Vector4 Matrix;

    /// <summary>What the matrix adds.</summary>
    public Vector2 Offset;

    /// <summary>
    /// The bits of <see cref="GpuPaint.Flags"/>, with the <see cref="ImageTile"/> of the columns in the place of the spread. Then the
    /// <see cref="GpuImageFilter"/> (from bit 20 on), the one of the rows (24), and the <see cref="ImageColors"/> (28).
    /// </summary>
    public uint Flags;

    /// <summary>The place of the texture in the array of the draw call.</summary>
    public uint Texture;

    /// <summary>The first pixel to read in the larger of the two levels.</summary>
    public uint First;

    /// <summary>The end of the pixels to read there.</summary>
    public uint End;

    /// <summary>The first pixel to read in the next level.</summary>
    public uint NextFirst;

    /// <summary>The end of the pixels to read there.</summary>
    public uint NextEnd;

    /// <summary>Where the largest level of the image begins in the texture.</summary>
    public uint Place;

    /// <summary>The size of the largest level.</summary>
    public uint Size;

    /// <summary>The larger of the two levels.</summary>
    public uint Level;

    /// <summary>The share of the next level.</summary>
    public float NextShare;

    // GpuPaint.IsRare, for an image. It is common without tiles, with a simple filter, and with colors that no target has to cut off.
    internal static bool IsRare(uint flags) => (ImageTile)((flags >> 8) & 0xF) != ImageTile.Clamp || (ImageTile)((flags >> 24) & 0xF) != ImageTile.Clamp
        || (GpuImageFilter)((flags >> 20) & 0xF) is not (GpuImageFilter.Linear or GpuImageFilter.Nearest) || GetColors(flags) != ImageColors.Srgb;

    /// <summary>Gets which numbers the pixels can have.</summary>
    public static ImageColors GetColors(uint flags) => (ImageColors)(flags >> ColorsShift);

    /// <summary>Puts two numbers together: x in the lower 16 bits, and y in the upper ones.</summary>
    public static uint Pack(int x, int y) => (uint)x | (uint)y << 16;

    /// <summary>Gets a rectangle whose corners are pairs.</summary>
    public static Rect32 UnpackRect(uint first, uint end) => new((int)(first & 0xFFFF), (int)(first >> 16), (int)(end & 0xFFFF), (int)(end >> 16));

    /// <summary>Gets what the target needs instead of colors in linear light.</summary>
    public readonly GpuPaintTarget Target => (GpuPaintTarget)(Flags >> 16 & 0xF);

    /// <summary>Gets whether it reads more than the largest level.</summary>
    public readonly bool HasNextLevels => Level > 0 || NextShare > 0;

    /// <summary>Finds out whether each pixel shows exactly one of the largest level, without a scale and on whole pixels.</summary>
    /// <param name="way">How far a pixel of the image is from the one of the target.</param>
    public readonly bool TryGetCopy(out Point32 way)
    {
        way = new((int)Offset.X, (int)Offset.Y);
        return (GpuImageFilter)((Flags >> 20) & 0xF) == GpuImageFilter.Nearest && Matrix == new Vector4(1, 0, 0, 1) && Offset == new Vector2(way.X, way.Y);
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

    /// <summary>Lets it read only some of the pixels that it could read until now. It stays at a larger level if a smaller one has none of them.</summary>
    /// <param name="image">What the renderer has of the image.</param>
    /// <param name="part">The pixels of the largest level. It is not empty.</param>
    public void SetPart(in ImagePlace image, RectF64 part)
    {
        var levels = new ImageLevels(image.Size, part, Level + (double)NextShare);
        First = Pack(levels.Pixels.Left, levels.Pixels.Top);
        End = Pack(levels.Pixels.Right, levels.Pixels.Bottom);
        NextFirst = Pack(levels.NextPixels.Left, levels.NextPixels.Top);
        NextEnd = Pack(levels.NextPixels.Right, levels.NextPixels.Bottom);
        (Level, NextShare) = ((uint)levels.Level, levels.NextShare);
    }

    /// <summary>Creates an image, without its texture.</summary>
    /// <param name="image">What the renderer has of it.</param>
    /// <param name="source">The image.</param>
    /// <param name="part">The pixels to show. It is not empty.</param>
    /// <param name="matrix">Moves a pixel of the target to the pixels of the image.</param>
    /// <param name="filter">The filter.</param>
    /// <param name="columns">What is at the left and at the right of the image.</param>
    /// <param name="rows">What is above and below the image.</param>
    /// <param name="target">What the target gets.</param>
    public static GpuImage Create(in ImagePlace image, ImageSource source, RectF64 part, in Matrix3x2F64 matrix, ImageFilter filter, ImageTile columns, ImageTile rows, GpuPaintTarget target)
    {
        var size = source.Size;
        var toPixels = matrix;
        if (image.Size != size)
        {
            part = new(ScaleEdge(part.Left, size.Width, image.Size.Width), ScaleEdge(part.Top, size.Height, image.Size.Height),
                ScaleEdge(part.Right, size.Width, image.Size.Width), ScaleEdge(part.Bottom, size.Height, image.Size.Height));
            toPixels *= Matrix3x2F64.CreateScale((double)image.Size.Width / size.Width, (double)image.Size.Height / size.Height);
        }
        var scale = Math.Max(Math.Sqrt(toPixels.M11 * toPixels.M11 + toPixels.M12 * toPixels.M12), Math.Sqrt(toPixels.M21 * toPixels.M21 + toPixels.M22 * toPixels.M22));
        if (!toPixels.IsFinite || scale >= 1e30)
        {
            // The whole image is in much less than a pixel. A large translation alone does not change its size.
            toPixels = new(0, 0, 0, 0, part.Center.X, part.Center.Y);
            scale = double.PositiveInfinity;
        }

        var step = scale is > 1.5 and < 1 << 17 ? 1 << Math.ILogB(scale * 1.25) : 1; // The nearest of 1, 2, 4 and so on
        var isAligned = TryAlign(ref toPixels, step);
        var isCopy = isAligned && step == 1;
        var isSmaller = scale > 1 + MaxScaleError;
        var level = isSmaller && filter is ImageFilter.LinearMipmap or ImageFilter.Cubic ? ImageLevels.GetLevel(image.Size, image.Levels, part, isAligned ? step : scale, isAligned) : 0;
        var levels = new ImageLevels(image.Size, part, level);
        var gpuFilter = filter switch
        {
            ImageFilter.Nearest => GpuImageFilter.Nearest,
            ImageFilter.Cubic when !isSmaller => GpuImageFilter.Cubic, // It also cuts a color off at its alpha, so it is never a plain copy

            // Each pixel shows exactly one of the image. To read only this one gives the same as a linear filter, and is the fastest.
            _ when isCopy => GpuImageFilter.Nearest,
            _ => GpuImageFilter.Linear,
        };
        if (image.Colors == ImageColors.Srgb)
        {
            target &= ~GpuPaintTarget.Clipped; // It is already
        }
        return new()
        {
            Matrix = new((float)toPixels.M11, (float)toPixels.M12, (float)toPixels.M21, (float)toPixels.M22),
            Offset = new((float)Reduce(toPixels.M31, image.Size.Width, columns), (float)Reduce(toPixels.M32, image.Size.Height, rows)),
            Flags = (uint)GpuPaintKind.Image | (uint)columns << 8 | (uint)target << 16 | (uint)gpuFilter << 20 | (uint)rows << 24 | (uint)image.Colors << ColorsShift,
            First = Pack(levels.Pixels.Left, levels.Pixels.Top),
            End = Pack(levels.Pixels.Right, levels.Pixels.Bottom),
            NextFirst = Pack(levels.NextPixels.Left, levels.NextPixels.Top),
            NextEnd = Pack(levels.NextPixels.Right, levels.NextPixels.Bottom),
            Place = Pack(image.Place.X, image.Place.Y),
            Size = Pack(image.Size.Width, image.Size.Height),
            Level = (uint)levels.Level,
            NextShare = levels.NextShare,
        };

        // Whether an image has its own size or 1/2, 1/4 and so on of it, is not turned, and has whole pixels in each pixel. The matrix then becomes exact.
        static bool TryAlign(ref Matrix3x2F64 matrix, int step)
        {
            var (x, y) = (Math.Round(matrix.M31 / step) * step, Math.Round(matrix.M32 / step) * step);
            if (!(Math.Abs(matrix.M11 - step) <= MaxCopyScaleError && Math.Abs(matrix.M12) <= MaxCopyScaleError && Math.Abs(matrix.M21) <= MaxCopyScaleError
                && Math.Abs(matrix.M22 - step) <= MaxCopyScaleError && Math.Abs(matrix.M31 - x) <= MaxCopyMoveError && Math.Abs(matrix.M32 - y) <= MaxCopyMoveError))
            {
                return false;
            }
            matrix = new(step, 0, 0, step, x, y);
            return true;
        }

        // Divide last so that a whole pixel stays whole when ImageLevels rounds out. Outside, avoid overflow for very large edges.
        static double ScaleEdge(double edge, int from, int to) => edge >= 0 && edge <= from ? edge * to / from : edge * ((double)to / from);

        // Take the remainder before rounding to float. For a distant pattern even a double can lose the last period in a subtraction.
        static double Reduce(double offset, int size, ImageTile tile)
            => tile is ImageTile.Repeat or ImageTile.Mirror ? offset % (2.0 * size) : Math.Clamp(offset, -float.MaxValue, float.MaxValue);
    }
}
