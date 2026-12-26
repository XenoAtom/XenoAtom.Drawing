// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A part of a gradient in which the numbers of the target are polynomials of the place.</summary>
/// <remarks>
/// <para>
/// With <c>u = clamp((place - Start) * Scale, 0, 1)</c>, where NaN becomes 0, the color is <c>((Color3 * u + Color2) * u + Color1) * u + Color0</c>. It is
/// multiplied by its alpha, which is <c>Color1.W * u + Color0.W</c>. If the target only has numbers from 0 to 1, the color is cut off at 0 and at the alpha.
/// </para>
/// <para>
/// Where u is 0 or 1, nothing changes any more, or a new piece begins. There is no pattern against bands. Everywhere else, the pattern takes the size of a step
/// from the color itself: see <see cref="GradientPieces.GetStep"/>.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct GradientPiece
{
    /// <summary>The color at the start.</summary>
    public Vector4 Color0;

    /// <summary>What grows with the place.</summary>
    public Vector4 Color1;

    /// <summary>What grows with its square. W is the <see cref="Start"/>.</summary>
    public Vector4 Color2;

    /// <summary>What grows with its third power. W is the <see cref="Scale"/>.</summary>
    public Vector4 Color3;

    /// <summary>Gets the first place of the piece. The first piece also has all places before it.</summary>
    public readonly float Start => Color2.W;

    /// <summary>Gets 1 divided by the length, or 0 for a piece with one color.</summary>
    public readonly float Scale => Color3.W;

    /// <summary>Gets the color at a place, multiplied by its alpha.</summary>
    /// <param name="place">The place in the gradient.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    public readonly Vector4 GetColor(float place, bool isClipped)
    {
        var u = (place - Start) * Scale;
        u = u > 0 ? Math.Min(u, 1) : 0;
        var alpha = Color1.W * u + Color0.W;
        var color = ((Color3 * u + Color2) * u + Color1) * u + Color0;
        color.W = alpha;
        return isClipped ? Vector4.Clamp(color, Vector4.Zero, new(alpha)) : color;
    }
}

/// <summary>All colors of a gradient, as the numbers of a target. A renderer finds the piece of a pixel, and computes a polynomial.</summary>
/// <remarks>
/// <para>
/// No color is more than an eighth of a step of 10 bits away from the exact one, as the number that a target stores. Most gradients need one piece between
/// two stops: all that mix the numbers of the target, and those in Oklab for linear light, unless the color and the alpha change together. The others need 2
/// to 7 on average, and rarely more than 20. They are short where a curve bends, close to black or to an alpha of 0. The pieces begin and end at the stops, so
/// a hard change stays one.
/// </para>
/// <para>
/// There are at most 64 pieces between two stops, and at most 65,536 pieces of 64 bytes in a gradient, or as many as it has stops. So with more than 1,024
/// stops, there can be fewer pieces between two of them than this accuracy needs. More than <see cref="MaxCompared"/> pieces have a <see cref="Table"/> of 1 KB.
/// </para>
/// </remarks>
internal sealed class GradientPieces
{
    /// <summary>Up to so many pieces, a renderer compares the place with all of them. There is no table.</summary>
    public const int MaxCompared = 8;

    /// <summary>How many equal parts the table has for the places from 0 to 1.</summary>
    public const int Cells = 256;

    /// <summary>The largest place at which a piece begins. A part of the gradient beyond it, or before the negative one, is cut off.</summary>
    public const float MaxPlace = 1e30f;

    // The numbers of the table are floats among the records, 8 in each.
    private const int RecordsOfTable = Cells / 8 + 1;

    private const int MaxCount = 1 << 16;
    private const int MaxPiecesOfStops = 64;

    // A shorter part of the way between two stops is always one piece.
    private const float MinLength = 1 / 4096f;

    // An eighth of a step of 10 bits, the finest numbers that anybody sees. The check has only some places, and between them the error can be a little larger.
    private const float MaxError = 0.7f / (8 * 1023);

    private readonly GradientPiece[] _pieces;
    private readonly float[] _table = [];

    /// <summary>Computes the pieces of a gradient.</summary>
    /// <param name="gradient">The gradient. Its <see cref="Gradient.Spread"/> and its geometry do not matter.</param>
    /// <param name="isEncoded">Whether the target has the numbers of sRGB, and not linear light.</param>
    [SkipLocalsInit]
    public GradientPieces(Gradient gradient, bool isEncoded)
    {
        var stops = gradient.Stops;
        var values = gradient.Values;
        var builder = new Builder(gradient.Interpolation, isEncoded, stops.Length, stackalloc GradientPiece[MaxCompared]);
        var last = stops.Length - 1;
        if (last < 1 || IsHardChange(stops, 0))
        {
            // Before the first stop. It has no place of its own.
            builder.AddColor(last < 0 ? default : values[0], last < 0 ? 0 : GetPlace(stops[0].Offset));
        }
        for (var i = 0; i < last; i++)
        {
            Vector4 from = values[i], to = values[i + 1];
            double start = stops[i].Offset, end = stops[i + 1].Offset;
            if (start < -MaxPlace || end > MaxPlace)
            {
                (from, to) = (GetValue(from, to, GetShare(start)), GetValue(from, to, GetShare(end)));

                // Where the cut is between both stops. Their distance can be infinite, so all numbers are halves.
                double GetShare(double offset) => (GetPlace(offset) * 0.5 - start * 0.5) / (end * 0.5 - start * 0.5);

                static Vector4 GetValue(Vector4 from, Vector4 to, double share) => from * (float)(1 - share) + to * (float)share;
            }
            builder.Add(from, to, GetPlace(start), GetPlace(end));
        }
        if (last > 0 && (IsHardChange(stops, last - 1) || stops[last].Offset > MaxPlace))
        {
            builder.AddColor(values[last], GetPlace(stops[last].Offset));
        }
        _pieces = builder.ToArray();

        if (_pieces.Length > MaxCompared)
        {
            _table = new float[Cells + 1];
            for (int cell = 0, piece = 0; cell <= Cells; cell++)
            {
                while (piece + 1 < _pieces.Length && _pieces[piece + 1].Start <= (float)cell / Cells)
                {
                    piece++;
                }
                _table[cell] = piece;
            }
        }

        static bool IsHardChange(ReadOnlySpan<GradientStop> stops, int index) => GetPlace(stops[index].Offset) == GetPlace(stops[index + 1].Offset);

        static float GetPlace(double offset) => (float)Math.Clamp(offset, -MaxPlace, MaxPlace);
    }

    /// <summary>Gets the pieces in their order. There is at least one.</summary>
    public ReadOnlySpan<GradientPiece> Pieces => _pieces;

    /// <summary>
    /// Gets the piece at the start of each of the <see cref="Cells"/>, and the one at the end. A place in a cell has a piece between its number and the next
    /// one. A place below 0 has no piece after the first number, and one from 1 on has none before the last cell. The table is empty if there are few pieces.
    /// </summary>
    public ReadOnlySpan<float> Table => _table;

    /// <summary>Gets how many places the pieces need among the stops of a frame.</summary>
    public int RecordCount => GetRecordsBeforePieces(_pieces.Length) + _pieces.Length * (Unsafe.SizeOf<GradientPiece>() / Unsafe.SizeOf<GpuGradientStop>());

    private static int GetRecordsBeforePieces(int count) => count > MaxCompared ? RecordsOfTable : count > 1 ? 1 : 0;

    /// <summary>
    /// Writes the pieces as a shader reads them, among the stops of the frame. Before several pieces is what finds one: the starts of the ones after the first,
    /// as 8 numbers, or the <see cref="Table"/>. Every number is a float, because a GPU can take the bits of a small integer as 0.
    /// </summary>
    /// <param name="records">Gets them, with <see cref="RecordCount"/> elements.</param>
    public void WriteRecords(Span<GpuGradientStop> records)
    {
        var before = GetRecordsBeforePieces(_pieces.Length);
        var numbers = MemoryMarshal.Cast<GpuGradientStop, float>(records[..before]);
        if (_table.Length > 0)
        {
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = _table[Math.Min(i, Cells)];
            }
        }
        else
        {
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = i + 1 < _pieces.Length ? _pieces[i + 1].Start : float.PositiveInfinity;
            }
        }
        _pieces.CopyTo(MemoryMarshal.Cast<GpuGradientStop, GradientPiece>(records[before..]));
    }

    /// <summary>Reads what <see cref="WriteRecords"/> has written.</summary>
    /// <param name="records">The stops of the frame, from the first record on.</param>
    /// <param name="count">The number of pieces.</param>
    public static GradientRecords ReadRecords(ReadOnlySpan<GpuGradientStop> records, int count)
    {
        var before = GetRecordsBeforePieces(count);
        var table = count > MaxCompared ? MemoryMarshal.Cast<GpuGradientStop, float>(records[..before]) : default;
        return new(table, MemoryMarshal.Cast<GpuGradientStop, GradientPiece>(records[before..])[..count]);
    }

    /// <summary>
    /// Gets how much light a step of the numbers of sRGB is: <c>max(1.7308 * sqrt(light) + 0.6061 * light - 0.0214, 1 / 12.92)</c>. GetSteps in Paint.glsl has
    /// the same formula.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The exact size is the derivative of <see cref="ColorSpaces.DecodeSrgb"/>, which is <c>2.275 * pow(light, 7 / 12)</c>, and 1 / 12.92 close to black. The
    /// exponent is close to 1/2, so a square root and a line are less than 2 % away from it. They need no power for each pixel.
    /// </para>
    /// <para>
    /// The light is the one that the target gets: multiplied by the opacity, and cut off at 0 and at the alpha. So a piece cannot know the size. A polynomial
    /// for it was up to 3.5 times too large where a color is cut off.
    /// </para>
    /// </remarks>
    /// <param name="light">The light, at least 0, and not <c>NaN</c>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> GetStep(Vector128<float> light)
        => Vector128.MaxNative(Vector128.Sqrt(light) * 1.7308f + light * 0.6061f - Vector128.Create(0.0214f), Vector128.Create(1 / 12.92f));

    /// <inheritdoc cref="GradientRecords.Find"/>
    public int Find(float place) => new GradientRecords(_table, _pieces).Find(place);

    // Colors of a gradient for four places
    private struct Colors(Vector128<float> red, Vector128<float> green, Vector128<float> blue)
    {
        public Vector128<float> Red = red;
        public Vector128<float> Green = green;
        public Vector128<float> Blue = blue;
    }

    private ref struct Builder(ColorInterpolation interpolation, bool isEncoded, int stopCount, Span<GradientPiece> memory)
    {
        private Span<GradientPiece> _pieces = memory;
        private int _count;
        private GradientPiece[]? _pooled;

        // How many times the parts between two stops may still become two.
        private int _splits;

        // Where the polynomials are checked. The ones of the colors are exact at 0, 1/4, 3/4 and 1, so their errors are the largest between these places.
        private static Vector128<float> FirstPlaces => Vector128.Create(0.03f, 0.12f, 0.18f, 0.4f);

        private static Vector128<float> LastPlaces => Vector128.Create(0.6f, 0.82f, 0.88f, 0.97f);

        // One color. There is no step, so it gets no pattern.
        public void AddColor(Vector4 value, float start)
        {
            var colors = GetColors(value, value, Vector128<float>.Zero, out var alpha);
            AddPiece(new()
            {
                Color0 = new(colors.Red.ToScalar(), colors.Green.ToScalar(), colors.Blue.ToScalar(), alpha.ToScalar()),
                Color2 = new(0, 0, 0, start),
            });
        }

        private void AddPiece(in GradientPiece piece)
        {
            if (_count == _pieces.Length)
            {
                var pooled = ArrayPool<GradientPiece>.Shared.Rent(_count * 2);
                _pieces.CopyTo(pooled);
                Return();
                _pieces = _pooled = pooled;
            }
            _pieces[_count++] = piece;
        }

        private void Return()
        {
            if (_pooled is not null)
            {
                ArrayPool<GradientPiece>.Shared.Return(_pooled);
                _pooled = null;
            }
        }

        // The end of the builder
        public GradientPiece[] ToArray()
        {
            var result = _pieces[.._count].ToArray();
            Return();
            return result;
        }

        // The colors between two stops
        public void Add(Vector4 from, Vector4 to, float start, float end)
        {
            if (!(start < end))
            {
                return;
            }
            if (from == to)
            {
                AddColor(from, start);
                return;
            }

            // The numbers of the target grow evenly, also if a color only fades. And in Oklab with the same alpha, light is a polynomial of degree 3.
            var isExact = interpolation == (isEncoded ? ColorInterpolation.EncodedSrgb : ColorInterpolation.Linear) || Math.Min(from.W, to.W) < Paint.MinAlpha
                || (interpolation == ColorInterpolation.Oklab && !isEncoded && from.W == to.W);
            _splits = isExact ? 0 : Math.Clamp(MaxCount / stopCount, 1, MaxPiecesOfStops) - 1;
            AddPart(from, to, start, end, 0, 1);
        }

        // A part from one share of the way to another one. It becomes two if a polynomial is not exact enough.
        private void AddPart(Vector4 from, Vector4 to, float start, float end, float first, float last)
        {
            var (length, middle) = (last - first, (first + last) * 0.5f);
            float partStart = GetPlace(first), partEnd = GetPlace(last), partMiddle = GetPlace(middle);

            // The polynomials through the colors at 0, 1/4, 3/4 and 1
            var colors = GetColors(from, to, Vector128.Create(0, 0.25f, 0.75f, 1) * length + Vector128.Create(first), out var alpha);
            Vector4 red = GetPolynomial(colors.Red), green = GetPolynomial(colors.Green), blue = GetPolynomial(colors.Blue);
            if (_splits > 0 && length > MinLength && partStart < partMiddle && partMiddle < partEnd
                && !(IsExactAt(FirstPlaces, from, to, first, length, red, green, blue) && IsExactAt(LastPlaces, from, to, first, length, red, green, blue)))
            {
                _splits--;
                AddPart(from, to, start, end, first, middle);
                AddPart(from, to, start, end, middle, last);
                return;
            }

            AddPiece(new()
            {
                Color0 = new(red.X, green.X, blue.X, alpha.ToScalar()),
                Color1 = new(red.Y, green.Y, blue.Y, alpha[3] - alpha.ToScalar()),
                Color2 = new(red.Z, green.Z, blue.Z, partStart),
                Color3 = new(red.W, green.W, blue.W, 1 / (partEnd - partStart)),
            });

            float GetPlace(float share) => share == 1 ? end : start + (end - start) * share;
        }

        private readonly bool IsExactAt(Vector128<float> places, Vector4 from, Vector4 to, float first, float length, Vector4 red, Vector4 green, Vector4 blue)
        {
            var colors = GetColors(from, to, places * length + Vector128.Create(first), out _);
            return IsExact(colors.Red, red, places) && IsExact(colors.Green, green, places) && IsExact(colors.Blue, blue, places);
        }

        private readonly bool IsExact(Vector128<float> values, Vector4 polynomial, Vector128<float> places)
        {
            // An error in light counts as the one of the number of sRGB. Large numbers have the same relative error.
            var size = Vector128.Abs(values);
            var limit = (isEncoded ? Vector128<float>.One : GetStep(size)) * Vector128.Max(size, Vector128<float>.One) * MaxError;
            return Vector128.LessThanOrEqualAll(Vector128.Abs(values - Compute(polynomial, places)), limit);
        }

        private static Vector4 GetPolynomial(Vector128<float> values) => new(
            values.ToScalar(),
            Vector128.Dot(values, Vector128.Create(-19 / 3f, 8, -8 / 3f, 1)),
            Vector128.Dot(values, Vector128.Create(32 / 3f, -56 / 3f, 40 / 3f, -16 / 3f)),
            Vector128.Dot(values, Vector128.Create(-16 / 3f, 32 / 3f, -32 / 3f, 16 / 3f)));

        private static Vector128<float> Compute(Vector4 polynomial, Vector128<float> places)
            => ((places * polynomial.W + Vector128.Create(polynomial.Z)) * places + Vector128.Create(polynomial.Y)) * places + Vector128.Create(polynomial.X);

        // The exact colors at shares of the way between two stops, for the target, and multiplied by their alpha.
        private readonly Colors GetColors(Vector4 from, Vector4 to, Vector128<float> shares, out Vector128<float> alpha)
        {
            alpha = Mix(from.W, to.W);
            Vector128<float> red = Mix(from.X, to.X), green = Mix(from.Y, to.Y), blue = Mix(from.Z, to.Z);
            if (interpolation == (isEncoded ? ColorInterpolation.EncodedSrgb : ColorInterpolation.Linear))
            {
                return new(red, green, blue);
            }
            var isVisible = Vector128.GreaterThanOrEqual(alpha, Vector128.Create(Paint.MinAlpha));
            var divisor = Vector128.ConditionalSelect(isVisible, alpha, Vector128<float>.One);
            (red, green, blue) = (red / divisor, green / divisor, blue / divisor);
            if (interpolation == ColorInterpolation.Oklab)
            {
                var longCone = red + green * 0.39633778f + blue * 0.21580376f;
                var mediumCone = red - green * 0.10556135f - blue * 0.06385417f;
                var shortCone = red - green * 0.08948418f - blue * 1.2914855f;
                (longCone, mediumCone, shortCone) = (longCone * longCone * longCone, mediumCone * mediumCone * mediumCone, shortCone * shortCone * shortCone);
                red = longCone * 4.0767416f - mediumCone * 3.3077116f + shortCone * 0.23096990f;
                green = mediumCone * 2.6097574f - longCone * 1.2684380f - shortCone * 0.34131938f;
                blue = shortCone * 1.7076147f - longCone * 0.0041960761f - mediumCone * 0.70341861f;
            }
            if (isEncoded)
            {
                (red, green, blue) = (VectorMath.EncodeSrgb(red), VectorMath.EncodeSrgb(green), VectorMath.EncodeSrgb(blue));
            }
            else if (interpolation == ColorInterpolation.EncodedSrgb)
            {
                (red, green, blue) = (VectorMath.DecodeSrgb(red), VectorMath.DecodeSrgb(green), VectorMath.DecodeSrgb(blue));
            }
            var factor = alpha & isVisible;
            return new(red * factor, green * factor, blue * factor);

            Vector128<float> Mix(float first, float last) => (Vector128<float>.One - shares) * first + shares * last;
        }
    }
}

/// <summary>The pieces of a gradient, as a renderer without a GPU reads them from the stops of a frame.</summary>
/// <param name="table">The <see cref="GradientPieces.Table"/>, or nothing.</param>
/// <param name="pieces">The pieces in their order.</param>
internal readonly ref struct GradientRecords(ReadOnlySpan<float> table, ReadOnlySpan<GradientPiece> pieces)
{
    private readonly ReadOnlySpan<float> _table = table;

    /// <summary>The pieces in their order. There is at least one.</summary>
    public readonly ReadOnlySpan<GradientPiece> Pieces = pieces;

    /// <summary>Gets the index of the piece for a place: the last one that begins there or before, or else the first one.</summary>
    /// <param name="place">The place. NaN is before the start.</param>
    public int Find(float place)
    {
        var (low, high) = (0, Pieces.Length - 1);
        if (_table.Length > 0)
        {
            var cell = place >= 0 ? (int)Math.Min(place * GradientPieces.Cells, GradientPieces.Cells - 1) : -1;
            (low, high) = cell < 0 ? (0, (int)_table[0]) : ((int)_table[cell], place < 1 ? (int)_table[cell + 1] : high);
        }
        while (low < high)
        {
            var middle = (low + high + 1) >> 1;
            if (Pieces[middle].Start <= place)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }
        return low;
    }
}
