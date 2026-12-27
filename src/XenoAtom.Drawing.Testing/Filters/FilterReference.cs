// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>
/// The steps of a filter as the formulas of the W3C in Filter Effects Level 1, slow and in <see cref="double"/>. All colors are multiplied by their alpha,
/// and are in the numbers in which the step works. No function cuts its result: this is <see cref="Cut"/>.
/// </summary>
/// <remarks>The modes of <c>feBlend</c> and <c>feComposite</c> are in <see cref="ReferenceBlender"/>, and <c>feTurbulence</c> is in <see cref="NoiseReference"/>.</remarks>
public static class FilterReference
{
    /// <summary>Cuts a result to what a color can be: an alpha from 0 to 1, and numbers from 0 to this alpha.</summary>
    public static Vector4D Cut(Vector4D color)
    {
        var alpha = Math.Clamp(color.W, 0, 1);
        return new(Math.Clamp(color.X, 0, alpha), Math.Clamp(color.Y, 0, alpha), Math.Clamp(color.Z, 0, alpha), alpha);
    }

    /// <summary>Gives a color the numbers of another space.</summary>
    public static Vector4D Convert(Vector4D color, BlendSpace from, BlendSpace to)
        => from == to ? color : ChangeLight(color, to == BlendSpace.Linear ? Decode : Encode);

    /// <summary>Gets the linear light of a number of sRGB.</summary>
    public static double Decode(double value)
        => Math.CopySign(Math.Abs(value) <= 0.04045 ? Math.Abs(value) / 12.92 : Math.Pow((Math.Abs(value) + 0.055) / 1.055, 2.4), value);

    /// <summary>Gets the number of sRGB of linear light. It is exactly 1 for 1, where some modes have a jump.</summary>
    public static double Encode(double value)
    {
        var power = Math.Pow(Math.Abs(value), 1 / 2.4);
        return Math.CopySign(Math.Abs(value) <= 0.0031308 ? Math.Abs(value) * 12.92 : power + 0.055 * (power - 1), value);
    }

    /// <summary>Changes red, green and blue without their alpha.</summary>
    public static Vector4D ChangeLight(Vector4D color, Func<double, double> change)
        => color.W > 0 ? new(change(color.X / color.W) * color.W, change(color.Y / color.W) * color.W, change(color.Z / color.W) * color.W, color.W) : default;

    /// <summary><c>feColorMatrix</c>. The new color is cut before it is multiplied by its new alpha, or a negative number could not be told from a small one.</summary>
    /// <param name="color">The color.</param>
    /// <param name="matrix">20 numbers, in the order of SVG.</param>
    public static Vector4D ApplyMatrix(Vector4D color, ReadOnlySpan<double> matrix)
    {
        var (red, green, blue) = color.W > 0 ? (color.X / color.W, color.Y / color.W, color.Z / color.W) : default;
        Span<double> result = stackalloc double[4];
        for (var i = 0; i < result.Length; i++)
        {
            var row = matrix.Slice(5 * i, 5);
            result[i] = Math.Clamp(row[0] * red + row[1] * green + row[2] * blue + row[3] * color.W + row[4], 0, 1);
        }
        return new(result[0] * result[3], result[1] * result[3], result[2] * result[3], result[3]);
    }

    /// <summary>Gets the matrix of a function of CSS, after section 13.1 of the specification. It writes some of them as curves, which are straight lines.</summary>
    /// <param name="function">The name in CSS.</param>
    /// <param name="amount">The value, in degrees for <c>hue-rotate</c>.</param>
    public static double[] CreateMatrix(string function, double amount)
    {
        var left = 1 - Math.Min(amount, 1);
        var (sin, cos) = Math.SinCos(amount * Math.PI / 180);
        return function switch
        {
            "grayscale" =>
            [
                0.2126 + 0.7874 * left, 0.7152 - 0.7152 * left, 0.0722 - 0.0722 * left, 0, 0,
                0.2126 - 0.2126 * left, 0.7152 + 0.2848 * left, 0.0722 - 0.0722 * left, 0, 0,
                0.2126 - 0.2126 * left, 0.7152 - 0.7152 * left, 0.0722 + 0.9278 * left, 0, 0,
                0, 0, 0, 1, 0,
            ],
            "sepia" =>
            [
                0.393 + 0.607 * left, 0.769 - 0.769 * left, 0.189 - 0.189 * left, 0, 0,
                0.349 - 0.349 * left, 0.686 + 0.314 * left, 0.168 - 0.168 * left, 0, 0,
                0.272 - 0.272 * left, 0.534 - 0.534 * left, 0.131 + 0.869 * left, 0, 0,
                0, 0, 0, 1, 0,
            ],
            "saturate" =>
            [
                0.213 + 0.787 * amount, 0.715 - 0.715 * amount, 0.072 - 0.072 * amount, 0, 0,
                0.213 - 0.213 * amount, 0.715 + 0.285 * amount, 0.072 - 0.072 * amount, 0, 0,
                0.213 - 0.213 * amount, 0.715 - 0.715 * amount, 0.072 + 0.928 * amount, 0, 0,
                0, 0, 0, 1, 0,
            ],
            "hue-rotate" =>
            [
                0.213 + cos * 0.787 - sin * 0.213, 0.715 - cos * 0.715 - sin * 0.715, 0.072 - cos * 0.072 + sin * 0.928, 0, 0,
                0.213 - cos * 0.213 + sin * 0.143, 0.715 + cos * 0.285 + sin * 0.140, 0.072 - cos * 0.072 - sin * 0.283, 0, 0,
                0.213 - cos * 0.213 - sin * 0.787, 0.715 - cos * 0.715 + sin * 0.715, 0.072 + cos * 0.928 + sin * 0.072, 0, 0,
                0, 0, 0, 1, 0,
            ],
            "invert" => CreateLine(2 * left - 1, 1 - left),
            "brightness" => CreateLine(amount, 0),
            "contrast" => CreateLine(amount, 0.5 - 0.5 * amount),
            "opacity" => [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1 - left, 0],
            _ => throw new ArgumentOutOfRangeException(nameof(function)),
        };

        static double[] CreateLine(double slope, double start) => [slope, 0, 0, 0, start, 0, slope, 0, 0, start, 0, 0, slope, 0, start, 0, 0, 0, 1, 0];
    }

    /// <summary><c>feComponentTransfer</c>, with a function for each of red, green, blue and alpha.</summary>
    public static Vector4D ApplyCurves(Vector4D color, Func<double, double> red, Func<double, double> green, Func<double, double> blue, Func<double, double> alpha)
    {
        var (x, y, z) = color.W > 0 ? (color.X / color.W, color.Y / color.W, color.Z / color.W) : default;
        var w = Apply(alpha, color.W);
        return new(Apply(red, x) * w, Apply(green, y) * w, Apply(blue, z) * w, w);

        static double Apply(Func<double, double> curve, double value) => Math.Clamp(curve(Math.Clamp(value, 0, 1)), 0, 1);
    }

    /// <summary>The type <c>table</c>: straight lines between values that are as far from each other.</summary>
    public static double GetFromTable(double value, ReadOnlySpan<double> table)
    {
        if (table.Length < 2)
        {
            return table.IsEmpty ? value : table[0];
        }
        var place = value * (table.Length - 1);
        var index = Math.Min((int)place, table.Length - 2);
        return table[index] + (place - index) * (table[index + 1] - table[index]);
    }

    /// <summary>The type <c>discrete</c>: steps of the same width.</summary>
    public static double GetFromSteps(double value, ReadOnlySpan<double> table)
        => table.IsEmpty ? value : table[Math.Min((int)(value * table.Length), table.Length - 1)];

    /// <summary><c>feComposite</c> with <c>arithmetic</c>.</summary>
    public static Vector4D ApplyArithmetic(Vector4D top, Vector4D below, double k1, double k2, double k3, double k4)
    {
        return new(Mix(top.X, below.X), Mix(top.Y, below.Y), Mix(top.Z, below.Z), Mix(top.W, below.W));

        double Mix(double i1, double i2) => k1 * i1 * i2 + k2 * i1 + k3 * i2 + k4;
    }

    /// <summary><c>feMorphology</c>: the largest or the smallest number of each channel in a rectangle around a pixel.</summary>
    /// <param name="source">The pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="radiusX">How many pixels count at the left and at the right of the one in the middle.</param>
    /// <param name="radiusY">How many pixels count above and below it.</param>
    /// <param name="isErosion">Whether it takes the smallest numbers.</param>
    public static Vector4D ApplyMorphology(FilterPixels source, int x, int y, int radiusX, int radiusY, bool isErosion)
    {
        var result = source[x, y];
        for (var row = y - radiusY; row <= y + radiusY; row++)
        {
            for (var column = x - radiusX; column <= x + radiusX; column++)
            {
                var other = source[column, row];
                result = isErosion
                    ? new(Math.Min(result.X, other.X), Math.Min(result.Y, other.Y), Math.Min(result.Z, other.Z), Math.Min(result.W, other.W))
                    : new(Math.Max(result.X, other.X), Math.Max(result.Y, other.Y), Math.Max(result.Z, other.Z), Math.Max(result.W, other.W));
            }
        }
        return result;
    }

    /// <summary><c>feConvolveMatrix</c>. The bias is multiplied by the new alpha.</summary>
    /// <param name="source">The pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="kernel">The rows of the kernel, in the order of SVG, which turns it by 180 degrees.</param>
    /// <param name="target">The place in the kernel that is above the pixel.</param>
    /// <param name="divisor">What the sum is divided by.</param>
    /// <param name="bias">What is added.</param>
    /// <param name="area">The pixels that the step can see.</param>
    /// <param name="edges">What it sees outside of them.</param>
    /// <param name="preservesAlpha">Whether the alpha stays, and the colors are mixed without it.</param>
    public static Vector4D ApplyConvolution(FilterPixels source, int x, int y, double[,] kernel, Point32 target, double divisor, double bias, Rect32 area, ImageTile edges, bool preservesAlpha)
    {
        var (rows, columns) = (kernel.GetLength(0), kernel.GetLength(1));
        var sum = default(Vector4D);
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                var color = source.Get(x - target.X + j, y - target.Y + i, area, edges);
                if (preservesAlpha && color.W > 0)
                {
                    color *= 1 / color.W;
                }
                sum += color * kernel[rows - i - 1, columns - j - 1];
            }
        }
        sum *= 1 / divisor;
        var alpha = preservesAlpha ? source.Get(x, y, area, edges).W : sum.W + bias;
        var light = new Vector4D(sum.X + bias * alpha, sum.Y + bias * alpha, sum.Z + bias * alpha, 1);
        return preservesAlpha ? Cut(light) * alpha : light with { W = alpha };
    }

    /// <summary><c>feTile</c>: the pixels of a tile, again and again.</summary>
    /// <param name="source">The pixels.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="tile">The tile, which is the region of the input.</param>
    public static Vector4D ApplyTile(FilterPixels source, int x, int y, Rect32 tile) => source.Get(x, y, tile, ImageTile.Repeat);
}
