// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Mixes the pixels around each pixel with a table of factors, as <c>feConvolveMatrix</c> of SVG: to sharpen a picture, or to find edges.</summary>
/// <remarks>
/// <para>
/// The table is the one of SVG, whose formula turns it by 180°: the first factor is for the pixel at the lower right, and the last one for the pixel at the upper
/// left. The sum is divided by <see cref="Divisor"/>, and <see cref="Bias"/> is added. The result is cut to what a color can be.
/// </para>
/// <para>
/// The table counts pixels of the target, whatever the scale of the layer is. So the result depends on this scale, as in browsers. Without a
/// <see cref="LayerFilter.Region"/>, nobody knows how far these pixels reach in the space of the layer, and its bounds are the ones of the clips around it. If the
/// layer is turned or mirrored, all steps are drawn straight, and turned at the end. What lies below a layer has the table as it is.
/// </para>
/// </remarks>
/// <example>
/// A picture that becomes sharper, with colors that keep their alpha:
/// <code>
/// var sharp = new ConvolutionFilter(3, 3, 0, -1, 0, -1, 5, -1, 0, -1, 0) { PreservesAlpha = true };
/// </code>
/// </example>
[DebuggerDisplay("Convolution {Columns} x {Rows}")]
public sealed class ConvolutionFilter : LayerFilter
{
    internal const int MaxSideValue = 32;

    /// <summary>Gets the most columns, and the most rows.</summary>
    /// <remarks>
    /// The time grows with the number of factors. So a table with more than 64 of them, such as one larger than 8 × 8, takes more of the limit for the pixels of all
    /// layers, <see cref="RenderLimitKinds.LayerPixels"/>: each of its pixels counts once for every 64 factors.
    /// </remarks>
    public static int MaxSide => MaxSideValue;

    // A number that was a float is off by at most 2^-24 of its size, and so a sum by this part of all sizes together. This is twice as much, which leaves room for
    // the rounding of the sum itself: at most 1,023 times 2^-53.
    private const double RoundingOfSum = 1.0 / (1 << 23);

    private readonly double[] _kernel;
    private readonly double _sum;

    /// <summary>Creates a step that mixes pixels.</summary>
    /// <param name="columns">The number of columns of the table, from 1 to <see cref="MaxSide"/>.</param>
    /// <param name="rows">The number of its rows, from 1 to <see cref="MaxSide"/>.</param>
    /// <param name="kernel">The factors, row by row: <c>kernelMatrix</c> of SVG.</param>
    /// <exception cref="ArgumentOutOfRangeException">There are no columns or rows, or too many.</exception>
    /// <exception cref="ArgumentException">The number of factors is not the one of the columns times the one of the rows.</exception>
    public ConvolutionFilter(int columns, int rows, params ReadOnlySpan<double> kernel)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, MaxSideValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, MaxSideValue);
        if (kernel.Length != columns * rows)
        {
            throw new ArgumentException($"A table with {columns} columns and {rows} rows needs {columns * rows} factors, and not {kernel.Length}.", nameof(kernel));
        }
        (Columns, Rows, _kernel) = (columns, rows, kernel.ToArray());
        var size = 0.0;
        foreach (var factor in _kernel)
        {
            _sum += factor;
            size += Math.Abs(factor);
        }
        if (Math.Abs(_sum) < RoundingOfSum * size) // Not for an infinite sum
        {
            _sum = 0;
        }
    }

    /// <summary>Gets the number of columns of the table.</summary>
    public int Columns { get; }

    /// <summary>Gets the number of its rows.</summary>
    public int Rows { get; }

    /// <summary>Gets the factors, row by row.</summary>
    public ReadOnlySpan<double> Kernel => _kernel;

    /// <summary>Gets what the sum is divided by. The default is 0, which stands for the sum of all factors, or for 1 if this sum is 0.</summary>
    /// <remarks>
    /// The sum of eight times 0.1 and -0.8 is not exactly 0, because these numbers are rounded. So a sum counts as 0 if it is so small that factors with the precision
    /// of a <see cref="float"/> can leave it: less than 2<sup>-23</sup> of the sum of the factors without their signs. Set a divisor if such a small sum is meant.
    /// </remarks>
    public double Divisor { get; init; }

    /// <summary>
    /// Gets what is added to the result. The default is 0. It is added to the alpha, and to the colors that are already multiplied by their alpha. With
    /// <see cref="PreservesAlpha"/>, only the colors get it, before they are multiplied by the alpha of the pixel.
    /// </summary>
    /// <remarks>Browsers do the same. The formula of SVG also multiplies the bias by the alpha of the result.</remarks>
    public double Bias { get; init; }

    /// <summary>
    /// Gets the column and the row of the table that are over the pixel itself, from the left and from the top. The default is <see langword="null"/>: the ones in the
    /// middle, or behind it if there is an even number.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The table has no such column or row.</exception>
    public Point32? Target
    {
        get;
        init
        {
            if (value is { } target && ((uint)target.X >= (uint)Columns || (uint)target.Y >= (uint)Rows))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, $"The table has {Columns} columns and {Rows} rows.");
            }
            field = value;
        }
    }

    /// <summary>
    /// Gets what the step sees beside the area of its input: <c>edgeMode</c> of SVG. The default is <see cref="ImageTile.Clamp"/>: the last pixels go on. Where the
    /// area is, and how the result ends there, is as for <see cref="BlurFilter.Edges"/>.
    /// </summary>
    public ImageTile Edges { get; init; } = ImageTile.Clamp;

    /// <summary>
    /// Gets whether each pixel keeps its alpha, and the colors are mixed without theirs: <c>preserveAlpha</c> of SVG. The default is <see langword="false"/>. The color
    /// of a pixel with an alpha below 1/255 counts in proportion to it.
    /// </summary>
    public bool PreservesAlpha { get; init; }

    /// <summary>Gets what it changes. The default is <see cref="LayerFilter.Source"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The graph would have more than 256 steps, or more than 1,024 inputs.</exception>
    public LayerFilter Input
    {
        get => InputOrSource;
        init => InputOrSource = value;
    }

    /// <summary>The place of the pixel in the table, with the default one.</summary>
    internal Point32 Center => Target ?? new(Columns / 2, Rows / 2);

    /// <summary>What a sum is multiplied by.</summary>
    internal double Factor => 1 / (Divisor != 0 ? Divisor : _sum != 0 ? _sum : 1);

    internal override FilterNodeKind Kind => FilterNodeKind.Convolution;

    internal override ImageTile EdgesOfInput => Edges;

    internal override int NumberCount => 0;

    internal override bool IsFinite
    {
        get
        {
            foreach (var factor in _kernel)
            {
                if (!double.IsFinite(factor))
                {
                    return false;
                }
            }
            return double.IsFinite(_sum) && double.IsFinite(Divisor) && double.IsFinite(Bias) && double.IsFinite(Factor);
        }
    }

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
