// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Fills all pixels with a noise that looks like clouds or marble, as <c>feTurbulence</c> of SVG.</summary>
/// <remarks>
/// <para>
/// The same seed gives the same picture as in a browser. The program in the specification skips some of the random numbers, but no browser does. A pixel gets the
/// noise of its upper left corner. The noise is in the space of the layer, and moves with it.
/// </para>
/// <para>
/// All four numbers of a color have a noise of their own, also the alpha. They have the meaning that <see cref="LayerFilter.BlendSpace"/> gives them. Without a
/// <see cref="LayerFilter.Region"/>, the noise fills all that can be seen: the clips around the layer end it.
/// </para>
/// </remarks>
/// <example>
/// Gray grain that is over all that the layer has drawn:
/// <code>
/// var noise = new NoiseFilter(new SizeF64(0.8, 0.8)) { OctaveCount = 3, IsFractal = true };
/// var gray = new ColorMatrixFilter(ColorMatrix.CreateSaturation(0)) { Input = noise };
/// var grain = new BlendFilter(BlendMode.SourceAtop, LayerFilter.Source) { Input = new ColorMatrixFilter(ColorMatrix.CreateOpacity(0.2)) { Input = gray } };
/// </code>
/// </example>
/// <param name="frequency">
/// How many waves a unit of the layer has from left to right, and from top to bottom: <c>baseFrequency</c> of SVG. Useful ones are from about 0.005 to 1. A number
/// below 0 counts as 0, which is no change in this direction.
/// </param>
[DebuggerDisplay("Noise {Frequency}")]
public sealed class NoiseFilter(SizeF64 frequency) : LayerFilter
{
    /// <summary>
    /// The most octaves that are computed. Each one has half the strength of the one before, so all others together are less than an eighth of a step of 8 bits.
    /// </summary>
    internal const int MaxOctaves = 12;

    /// <summary>How many cells there are until the noise begins again.</summary>
    internal const int CellCount = 256;

    /// <summary>How many items <see cref="Table"/> has.</summary>
    internal const int TableLength = CellCount / 4 + 2 * CellCount;

    private Vector4[]? _table;

    /// <summary>Gets how many waves a unit of the layer has from left to right, and from top to bottom.</summary>
    public SizeF64 Frequency { get; } = frequency;

    /// <summary>
    /// Gets how many noises are added: <c>numOctaves</c> of SVG. Each one has twice the frequency and half the strength of the one before. The default is 1. More than
    /// 12 count as 12, because nobody can see the others. With 0 or less, there is no noise.
    /// </summary>
    public int OctaveCount { get; init; } = 1;

    /// <summary>Gets the number that gives another picture of the same kind. The default is 0.</summary>
    public int Seed { get; init; }

    /// <summary>
    /// Gets whether the noise goes up and down around the middle: <c>type="fractalNoise"</c> of SVG. The default is <see langword="false"/>, which is <c>turbulence</c>:
    /// it begins at 0, and has sharp valleys.
    /// </summary>
    public bool IsFractal { get; init; }

    /// <summary>
    /// Gets whether opposite edges of the <see cref="LayerFilter.Region"/> of this step fit together, so that a <see cref="TileFilter"/> shows no seams:
    /// <c>stitchTiles</c> of SVG. The frequencies change a little for this. The default is <see langword="false"/>. It has no effect without a region.
    /// </summary>
    public bool IsStitched { get; init; }

    internal override FilterNodeKind Kind => FilterNodeKind.Noise;

    internal override int InputCount => 0;

    internal override int NumberCount => 2;

    /// <summary>
    /// The random numbers of the seed: first the cells, four in each item. Then two items for each of the 256 slopes: the ones to the right for the four numbers of
    /// a color, and the ones down.
    /// </summary>
    internal ReadOnlySpan<Vector4> Table => _table ?? CreateTable();

    internal override void CopyNumbers(Span<double> numbers) => (numbers[0], numbers[1]) = (Frequency.Width, Frequency.Height);

    /// <summary>Gets the next frequency with which a length has whole cells, where next is the smaller ratio.</summary>
    /// <param name="frequency">The frequency.</param>
    /// <param name="length">The length.</param>
    internal static double FitFrequency(double frequency, double length)
    {
        var cells = frequency * length;
        if (!(cells > 0))
        {
            return 0;
        }
        var (low, high) = (Math.Floor(cells) / length, Math.Ceiling(cells) / length);
        return low > 0 && frequency / low < high / frequency ? low : high;
    }

    // As the program in section 9.21 of Filter Effects Level 1, but for directions that are longer than 1 before they are divided by their length. The specification
    // draws new numbers for these, and no browser does. Two threads can do so at once. Then all layers get the same one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Vector4[] CreateTable()
    {
        const int channelCount = 4;
        var table = new Vector4[TableLength];
        var slopes = table.AsSpan(CellCount / 4);
        Span<int> cells = stackalloc int[CellCount];
        var random = Seed <= 0 ? -(Seed % (long)(int.MaxValue - 1)) + 1 : Math.Min(Seed, int.MaxValue - 1);
        for (var channel = 0; channel < channelCount; channel++)
        {
            for (var i = 0; i < CellCount; i++)
            {
                double x, y;
                do
                {
                    (x, y) = (GetNumber(ref random), GetNumber(ref random));
                }
                while (x == 0 && y == 0);
                var length = Math.Sqrt(x * x + y * y);
                (slopes[2 * i][channel], slopes[2 * i + 1][channel]) = ((float)(x / length), (float)(y / length));
            }
        }
        for (var i = 0; i < CellCount; i++)
        {
            cells[i] = i;
        }
        for (var i = CellCount - 1; i > 0; i--)
        {
            random = GetNext(random);
            var other = (int)(random % CellCount);
            (cells[i], cells[other]) = (cells[other], cells[i]);
        }
        for (var i = 0; i < CellCount; i++)
        {
            table[i / 4][i % 4] = cells[i];
        }
        return Interlocked.CompareExchange(ref _table, table, null) ?? table;

        static long GetNext(long number) => number * 16807 % int.MaxValue;

        static double GetNumber(ref long random)
        {
            random = GetNext(random);
            return (double)(random % (2 * CellCount) - CellCount) / CellCount;
        }
    }
}
