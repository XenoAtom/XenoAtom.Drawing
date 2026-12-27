// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Three numbers: a color in some space.</summary>
internal readonly record struct ColorVector(double X, double Y, double Z)
{
    /// <summary>Gets the color with a chromaticity and the brightness 1, in XYZ.</summary>
    public static ColorVector FromChromaticity(double x, double y) => new(x / y, 1, (1 - x - y) / y);
}

/// <summary>A matrix between two color spaces. It is multiplied by a color at its right side, and stored as its three columns.</summary>
internal readonly record struct ColorSpaceMatrix(ColorVector Column0, ColorVector Column1, ColorVector Column2)
{
    /// <summary>The white of sRGB and of most displays, in XYZ.</summary>
    public static readonly ColorVector D65 = ColorVector.FromChromaticity(0.3127, 0.3290);

    /// <summary>The white to which all colors of an ICC profile relate.</summary>
    public static readonly ColorVector D50 = new(0.9642, 1, 0.8249);

    // From XYZ to something like the three kinds of cones in the eye. White is adapted there, as ICC recommends it.
    private static readonly ColorSpaceMatrix s_bradford = new(new(0.8951, -0.7502, 0.0389), new(0.2664, 1.7135, -0.0685), new(-0.1614, 0.0367, 1.0296));

    private static readonly ColorSpaceMatrix s_srgbToXyz = FromPrimaries(new(0.3127, 0.3290), new(0.64, 0.33), new(0.30, 0.60), new(0.15, 0.06));

    private static readonly ColorSpaceMatrix s_xyzToSrgb = s_srgbToXyz.Invert();

    /// <summary>The matrix from XYZ, where white is <see cref="D50"/>, to red, green and blue of sRGB in linear light.</summary>
    public static readonly ColorSpaceMatrix XyzD50ToSrgb = s_xyzToSrgb * Adapt(D50, D65);

    /// <summary>The matrix from red, green and blue of Display P3 to those of sRGB, in linear light. <c>Image.glsl</c> has the same numbers.</summary>
    public static readonly ColorSpaceMatrix DisplayP3ToSrgb = ToSrgb((0.3127, 0.3290), (0.680, 0.320), (0.265, 0.690), (0.150, 0.060));

    /// <summary>The matrix from red, green and blue of Rec. 2020 to those of sRGB, in linear light.</summary>
    public static readonly ColorSpaceMatrix Rec2020ToSrgb = ToSrgb((0.3127, 0.3290), (0.708, 0.292), (0.170, 0.797), (0.131, 0.046));

    /// <summary>The matrix from red, green and blue of sRGB to those of Display P3, in linear light.</summary>
    public static readonly ColorSpaceMatrix SrgbToDisplayP3 = DisplayP3ToSrgb.Invert();

    /// <summary>The matrix from red, green and blue of sRGB to those of Rec. 2020, in linear light.</summary>
    public static readonly ColorSpaceMatrix SrgbToRec2020 = Rec2020ToSrgb.Invert();

    /// <summary>Gets the matrix from red, green and blue with some primaries to those of sRGB, all in linear light.</summary>
    /// <param name="white">The chromaticity of white. It becomes the white of sRGB.</param>
    /// <param name="red">The chromaticity of red.</param>
    /// <param name="green">The chromaticity of green.</param>
    /// <param name="blue">The chromaticity of blue.</param>
    /// <returns>A matrix with numbers that are not finite if there are no such primaries.</returns>
    public static ColorSpaceMatrix ToSrgb((double X, double Y) white, (double X, double Y) red, (double X, double Y) green, (double X, double Y) blue)
        => s_xyzToSrgb * Adapt(ColorVector.FromChromaticity(white.X, white.Y), D65) * FromPrimaries(white, red, green, blue);

    /// <summary>Gets the matrix from red, green and blue to those of sRGB, from the three colors of an ICC profile.</summary>
    public static ColorSpaceMatrix ToSrgb(ColorVector red, ColorVector green, ColorVector blue) => XyzD50ToSrgb * new ColorSpaceMatrix(red, green, blue);

    /// <summary>Gets whether all numbers are finite, and none is so large that no real primaries can have it.</summary>
    public bool IsUsable
    {
        get
        {
            return IsFine(Column0) && IsFine(Column1) && IsFine(Column2);

            static bool IsFine(ColorVector column) => Math.Abs(column.X) < 100 && Math.Abs(column.Y) < 100 && Math.Abs(column.Z) < 100;
        }
    }

    /// <summary>
    /// Gets whether this matrix is that of sRGB, except for how files round it. Usual profiles of sRGB differ from it by 0.0003.
    /// </summary>
    public bool IsCloseToIdentity => IsCloseTo(new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));

    public static ColorVector operator *(ColorSpaceMatrix matrix, ColorVector color) => new(
        matrix.Column0.X * color.X + matrix.Column1.X * color.Y + matrix.Column2.X * color.Z,
        matrix.Column0.Y * color.X + matrix.Column1.Y * color.Y + matrix.Column2.Y * color.Z,
        matrix.Column0.Z * color.X + matrix.Column1.Z * color.Y + matrix.Column2.Z * color.Z);

    /// <summary>Gets the matrix that does what the right one does, and then what the left one does.</summary>
    public static ColorSpaceMatrix operator *(ColorSpaceMatrix left, ColorSpaceMatrix right) => new(left * right.Column0, left * right.Column1, left * right.Column2);

    /// <summary>Gets whether this matrix is another one, except for how files round it.</summary>
    public bool IsCloseTo(ColorSpaceMatrix other)
    {
        return IsClose(Column0, other.Column0) && IsClose(Column1, other.Column1) && IsClose(Column2, other.Column2);

        static bool IsClose(ColorVector a, ColorVector b) => Math.Abs(a.X - b.X) < 0.0005 && Math.Abs(a.Y - b.Y) < 0.0005 && Math.Abs(a.Z - b.Z) < 0.0005;
    }

    /// <summary>Gets the matrix that does the opposite. Its numbers are not finite if there is none.</summary>
    public ColorSpaceMatrix Invert()
    {
        var (a, b, c) = (Column0, Column1, Column2);
        var (row0, row1, row2) = (Cross(b, c), Cross(c, a), Cross(a, b));
        var scale = 1 / (a.X * row0.X + a.Y * row0.Y + a.Z * row0.Z);
        return new(new(row0.X * scale, row1.X * scale, row2.X * scale), new(row0.Y * scale, row1.Y * scale, row2.Y * scale), new(row0.Z * scale, row1.Z * scale, row2.Z * scale));

        static ColorVector Cross(ColorVector a, ColorVector b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    // To XYZ, with the brightness of each primary such that all three together are white.
    private static ColorSpaceMatrix FromPrimaries((double X, double Y) white, (double X, double Y) red, (double X, double Y) green, (double X, double Y) blue)
    {
        var colors = new ColorSpaceMatrix(ColorVector.FromChromaticity(red.X, red.Y), ColorVector.FromChromaticity(green.X, green.Y), ColorVector.FromChromaticity(blue.X, blue.Y));
        var (r, g, b) = colors.Invert() * ColorVector.FromChromaticity(white.X, white.Y);
        return new(Scale(colors.Column0, r), Scale(colors.Column1, g), Scale(colors.Column2, b));

        static ColorVector Scale(ColorVector color, double scale) => new(color.X * scale, color.Y * scale, color.Z * scale);
    }

    private static ColorSpaceMatrix Adapt(ColorVector from, ColorVector to)
    {
        var (source, target) = (s_bradford * from, s_bradford * to);
        var scale = new ColorSpaceMatrix(new(target.X / source.X, 0, 0), new(0, target.Y / source.Y, 0), new(0, 0, target.Z / source.Z));
        return s_bradford.Invert() * scale * s_bradford;
    }
}
