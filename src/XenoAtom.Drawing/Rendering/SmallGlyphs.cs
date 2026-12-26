// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>At which places within a pixel the images of a run can be.</summary>
internal enum GlyphPlaces : byte
{
    /// <summary>Four from left to right, and one from top to bottom: for a line that goes to the right or to the left on the screen.</summary>
    AlongX,

    /// <summary>One from left to right, and four from top to bottom: for a line that goes down or up.</summary>
    AlongY,

    /// <summary>16 in both directions.</summary>
    Exact,
}

/// <summary>Where the glyphs of a small text are, and which pixels they have. All renderers follow these rules, or a text would look different.</summary>
/// <remarks>
/// A text draws the same letters again and again. So a small glyph that is not turned is an image, and it is moved to one of a few places within a pixel.
/// The other glyphs are drawn as paths, exactly where they are.
/// </remarks>
internal static class SmallGlyphs
{
    /// <summary>
    /// The size in pixels up to which glyphs are small. The images of each letter of a larger font take much memory, and there are few of them on a screen.
    /// </summary>
    public const double MaxSize = 64;

    /// <summary>How far the pixels of an image can be from the position of its glyph, with the size of the image. What is farther away has no image.</summary>
    public const int Reach = 2048;

    /// <summary>The number of columns that an image can have.</summary>
    public const int MaxWidth = byte.MaxValue;

    /// <summary>The number of rows that an image can have.</summary>
    public const int MaxHeight = 96;

    // From the whole pixel of its position to the corner of an image. With its size, this is less than the reach.
    private const int MaxOffset = 1024;

    // The part of the screen that shows one color is a third of a pixel beside the next one.
    private const double SubpixelWidth = 1 / 3.0;

    /// <summary>Gets whether the glyphs of a run are small.</summary>
    /// <param name="matrix">Moves the outlines to pixels, with the size of the font.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AreSmall(in Matrix3x2F64 matrix)
        => matrix.IsAxisAligned && Math.Max(Math.Abs(matrix.M11) + Math.Abs(matrix.M12), Math.Abs(matrix.M21) + Math.Abs(matrix.M22)) <= MaxSize;

    /// <summary>Gets at which places the images of a run can be.</summary>
    /// <param name="matrix">Moves the outlines to pixels, with the size of the font.</param>
    /// <param name="options">What the run wants.</param>
    /// <param name="isVertical">Whether the line of the run goes down before the matrix turns it.</param>
    public static GlyphPlaces GetPlaces(in Matrix3x2F64 matrix, GlyphOptions options, bool isVertical)
    {
        // Where letters follow each other, their distances matter: there are four places within a pixel. In the other direction there is one, so that a
        // line looks the same everywhere, and letters stand on the same row.
        return options.IsExact ? GlyphPlaces.Exact : matrix.IsScaleTranslation != isVertical ? GlyphPlaces.AlongX : GlyphPlaces.AlongY;
    }

    /// <summary>Gets what a run can have of the look of a frame.</summary>
    /// <param name="look">What the frame wants for its texts.</param>
    /// <param name="matrix">Moves the outlines to pixels, with the size of the font.</param>
    /// <param name="options">What the run wants.</param>
    /// <param name="places">What <see cref="GetPlaces"/> gave.</param>
    public static GlyphLook GetLook(GlyphLook look, in Matrix3x2F64 matrix, GlyphOptions options, GlyphPlaces places)
    {
        // The colors of a pixel lie side by side, and only the heights of letters are fitted. So both need upright letters. And a height that is fitted to
        // whole pixels needs a baseline that is on one.
        return matrix.IsScaleTranslation
            ? new(options.IsGray ? SubpixelOrder.None : look.Order, look.IsFitted && places == GlyphPlaces.AlongX && matrix.M22 is > GlyphFit.MinSize and < GlyphFit.MaxSize)
            : default;
    }

    /// <summary>Splits the position of a run into whole pixels and the rest.</summary>
    /// <param name="transform">Moves the positions of the glyphs to pixels.</param>
    /// <param name="origin">Gets the whole pixels. It is 0 if they are too many for the numbers of an image.</param>
    /// <param name="isNear">Gets whether they are not too many.</param>
    /// <returns>Moves the positions to pixels that count from there.</returns>
    public static Matrix3x2F64 GetMatrixFromOrigin(in Matrix3x2F64 transform, out Size32 origin, out bool isNear)
    {
        // This is rounded, so that another way to the same place gives the same images.
        const double maxDistance = 1 << 29, fractionsPerPixel = 4096;
        double x = Math.Round(transform.M31 * fractionsPerPixel) / fractionsPerPixel, y = Math.Round(transform.M32 * fractionsPerPixel) / fractionsPerPixel;
        isNear = Math.Abs(x) <= maxDistance && Math.Abs(y) <= maxDistance;
        double wholeX = isNear ? Math.Floor(x) : 0, wholeY = isNear ? Math.Floor(y) : 0;
        origin = new((int)wholeX, (int)wholeY);
        return new(transform.M11, transform.M12, transform.M21, transform.M22, x - wholeX, y - wholeY);
    }

    /// <summary>Rounds the position of a glyph to one that has an image.</summary>
    /// <param name="position">The position in pixels.</param>
    /// <param name="places">What <see cref="GetPlaces"/> gave.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PointF64 RoundPosition(PointF64 position, GlyphPlaces places)
    {
        return places == GlyphPlaces.AlongX ? new(Quarter(position.X), Math.Floor(position.Y + 0.5))
            : places == GlyphPlaces.AlongY ? new(Math.Floor(position.X + 0.5), Quarter(position.Y))
            : new(Sixteenth(position.X), Sixteenth(position.Y));

        static double Quarter(double value) => Math.Floor(value * 4 + 0.5) * 0.25;

        static double Sixteenth(double value) => Math.Floor(value * 16 + 0.5) * 0.0625;
    }

    /// <summary>Gets the place of a glyph within a pixel.</summary>
    /// <param name="position">What <see cref="RoundPosition"/> gave.</param>
    /// <param name="pixel">Gets the pixel.</param>
    /// <returns>The place in units of 1/16 pixel: x, and y in the next four bits.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint GetFraction(PointF64 position, out Point32 pixel)
    {
        const int unitsPerPixel = 16;
        pixel = new((int)Math.Floor(position.X), (int)Math.Floor(position.Y));
        return (uint)((position.X - pixel.X) * unitsPerPixel) | ((uint)((position.Y - pixel.Y) * unitsPerPixel) << 4);
    }

    /// <summary>Gets the matrix from the outline of a glyph to the pixels that count from the one of its position.</summary>
    /// <param name="matrix">Moves the outlines to pixels, without a translation.</param>
    /// <param name="fraction">What <see cref="GetFraction"/> gave.</param>
    public static Matrix3x2F64 GetMatrix(in Matrix3x2F64 matrix, uint fraction) => matrix * Matrix3x2F64.CreateTranslation((fraction & 15) / 16.0, (fraction >> 4) / 16.0);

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

    /// <summary>Gets the pixels of an image.</summary>
    /// <param name="bounds">A rectangle around the glyph, in pixels. It is finite and not empty.</param>
    /// <param name="order">The colors in a pixel, if each one gets a coverage of its own.</param>
    /// <param name="pixels">Gets the pixels. For numbers that are too large, they are not right.</param>
    /// <returns>Whether the glyph can have an image. Otherwise it is drawn as a path, at the same place.</returns>
    public static bool TryGetPixels(RectF64 bounds, SubpixelOrder order, out Rect32 pixels)
    {
        pixels = (order == SubpixelOrder.None ? bounds : new RectF64(bounds.Left - SubpixelWidth, bounds.Top, bounds.Right + SubpixelWidth, bounds.Bottom)).RoundOut();
        return pixels.Height <= MaxHeight && pixels.Width <= MaxWidth && Math.Abs((long)pixels.Left) <= MaxOffset && Math.Abs((long)pixels.Top) <= MaxOffset;
    }

    /// <summary>Gets how many coverages a pixel has: one for all colors, or one for each.</summary>
    /// <param name="order">The colors in a pixel, if each one gets a coverage of its own.</param>
    public static int GetPartCount(SubpixelOrder order) => order == SubpixelOrder.None ? 1 : 3;

    /// <summary>Gets how far an outline is moved to the right for the coverage of one color.</summary>
    /// <param name="order">The colors in a pixel, if each one gets a coverage of its own.</param>
    /// <param name="part">The color: 0 for red, 1 for green and 2 for blue.</param>
    /// <returns>The distance in pixels. The color gets the coverage of a whole pixel around its place.</returns>
    public static double GetShift(SubpixelOrder order, int part) => order switch
    {
        SubpixelOrder.None => 0,
        SubpixelOrder.Bgr => (part - 1) * SubpixelWidth,
        _ => (1 - part) * SubpixelWidth,
    };
}
