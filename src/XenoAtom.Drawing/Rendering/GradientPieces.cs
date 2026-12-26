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
/// The pattern against bands moves a color by <c>pattern * steps</c>, where <c>steps = (Step2 * u + Step1) * u + Step0</c> and the pattern is a number of
/// <see cref="GradientKernels.GetPattern"/>, divided by 255 or 1023. The alpha loses <c>pattern * steps.W</c>, and what a color would be below 0. Where u is
/// 0 or 1, nothing changes any more, or a new piece begins. There is no pattern.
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

    /// <summary>How much a step of the target is at the start: red, green, blue, and what the alpha loses.</summary>
    public Vector4 Step0;

    /// <summary>What grows with the place.</summary>
    public Vector4 Step1;

    /// <summary>What grows with its square.</summary>
    public Vector4 Step2;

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
/// There are at most 64 pieces between two stops, and at most 65,536 pieces of 112 bytes in a gradient, or as many as it has stops. So with more than 1,024
/// stops, there can be fewer pieces between two of them than this accuracy needs. More than <see cref="MaxCompared"/> pieces have a <see cref="Table"/> of 1 KB.
/// </para>
/// </remarks>
internal sealed class GradientPieces
{
    /// <summary>Up to so many pieces, a renderer compares the place with all of them. There is no table.</summary>
    public const int MaxCompared = 8;

    /// <summary>How many equal parts of the gradient the table has.</summary>
    public const int Cells = 256;

    private const int MaxCount = 1 << 16;
    private const int MaxPiecesOfStops = 64;

    // A shorter part of the way between two stops is always one piece.
    private const float MinLength = 1 / 4096f;

    // An eighth of a step of 10 bits, the finest numbers that anybody sees. The check has only some places, and between them the error can be a little larger.
    private const float MaxError = 0.7f / (8 * 1023);

    private readonly GradientPiece[] _pieces;
    private readonly int[] _table = [];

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
            // Before the start. It has no place of its own.
            builder.AddColor(last < 0 ? default : values[0], 0);
        }
        for (var i = 0; i < last; i++)
        {
            builder.Add(values[i], values[i + 1], (float)stops[i].Offset, (float)stops[i + 1].Offset);
        }
        if (last > 0 && IsHardChange(stops, last - 1))
        {
            builder.AddColor(values[last], (float)stops[last].Offset);
        }
        _pieces = builder.ToArray();

        if (_pieces.Length > MaxCompared)
        {
            _table = new int[Cells + 1];
            for (int cell = 0, piece = 0; cell <= Cells; cell++)
            {
                while (piece + 1 < _pieces.Length && _pieces[piece + 1].Start <= (float)cell / Cells)
                {
                    piece++;
                }
                _table[cell] = piece;
            }
        }

        static bool IsHardChange(ReadOnlySpan<GradientStop> stops, int index) => (float)stops[index].Offset == (float)stops[index + 1].Offset;
    }

    /// <summary>Gets the pieces in their order. There is at least one.</summary>
    public ReadOnlySpan<GradientPiece> Pieces => _pieces;

    /// <summary>
    /// Gets the piece at the start of each of the <see cref="Cells"/>, and the one at the end. A place in a cell has a piece between its number and the next
    /// one. The table is empty if there are few pieces.
    /// </summary>
    public ReadOnlySpan<int> Table => _table;

    /// <summary>Gets the index of the piece for a place: the last one that begins there or before, or else the first one.</summary>
    /// <param name="place">The place. NaN is before the start.</param>
    public int Find(float place)
    {
        var (low, high) = (0, _pieces.Length - 1);
        if (_table.Length > 0)
        {
            var cell = place >= 0 ? (int)Math.Min(place * Cells, Cells - 1) : -1;
            (low, high) = cell < 0 ? (0, 0) : (_table[cell], _table[cell + 1]);
        }
        while (low < high)
        {
            var middle = (low + high + 1) >> 1;
            if (_pieces[middle].Start <= place)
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

            var piece = new GradientPiece
            {
                Color0 = new(red.X, green.X, blue.X, alpha.ToScalar()),
                Color1 = new(red.Y, green.Y, blue.Y, alpha[3] - alpha.ToScalar()),
                Color2 = new(red.Z, green.Z, blue.Z, partStart),
                Color3 = new(red.W, green.W, blue.W, 1 / (partEnd - partStart)),
            };
            SetSteps(ref piece, red, green, blue, alpha);
            AddPiece(piece);

            float GetPlace(float share) => share == 1 ? end : start + (end - start) * share;
        }

        private readonly bool IsExactAt(Vector128<float> places, Vector4 from, Vector4 to, float first, float length, Vector4 red, Vector4 green, Vector4 blue)
        {
            var colors = GetColors(from, to, places * length + Vector128.Create(first), out _);
            return IsExact(colors.Red, red, places) && IsExact(colors.Green, green, places) && IsExact(colors.Blue, blue, places);
        }

        // The size of a step is the derivative of the curve of sRGB. Its polynomial has the smallest relative errors at the places of the check, because a
        // pattern that is much too strong in dark colors could be seen.
        private readonly void SetSteps(ref GradientPiece piece, Vector4 red, Vector4 green, Vector4 blue, Vector128<float> alphas)
        {
            if (isEncoded)
            {
                piece.Step0 = new(1, 1, 1, 0);
                return;
            }

            // Least squares for four numbers at once. The functions 1, v and v^2 - 1/3 with v = 2u - 1 need fewer digits than 1, u and u^2.
            Vector4 m00 = default, m01 = default, m02 = default, m11 = default, m12 = default, m22 = default, r0 = default, r1 = default, r2 = default;
            for (var half = 0; half < 2; half++)
            {
                var places = half == 0 ? FirstPlaces : LastPlaces;
                var alpha = places * (alphas[3] - alphas.ToScalar()) + Vector128.Create(alphas.ToScalar());
                Vector128<float> r = GetLight(red), g = GetLight(green), b = GetLight(blue);
                var largest = GetStep(Max(r, g, b) + (Vector128<float>.One - alpha));
                (r, g, b) = (GetStep(r), GetStep(g), GetStep(b));
                var rest = largest - Max(r, g, b);
                var steps = Matrix4x4.Transpose(Matrix4x4.Create(r.AsVector4(), g.AsVector4(), b.AsVector4(), rest.AsVector4()));
                for (var i = 0; i < Vector128<float>.Count; i++)
                {
                    // The part of the alpha can be 0, so its error is not relative.
                    var step = steps.GetRow(i);
                    var size = step with { W = 1 };
                    var weight = Vector4.One / (size * size);
                    var v = 2 * places[i] - 1;
                    var square = v * v - 1 / 3f;
                    var weighted = weight * step;
                    m00 += weight;
                    m01 += weight * v;
                    m02 += weight * square;
                    m11 += weight * (v * v);
                    m12 += weight * (v * square);
                    m22 += weight * (square * square);
                    r0 += weighted;
                    r1 += weighted * v;
                    r2 += weighted * square;
                }

                Vector128<float> GetLight(Vector4 polynomial) => Vector128.Min(Vector128.Max(Compute(polynomial, places), Vector128<float>.Zero), alpha);
            }
            Vector4 c00 = m11 * m22 - m12 * m12, c01 = m02 * m12 - m01 * m22, c02 = m01 * m12 - m02 * m11;
            Vector4 c11 = m00 * m22 - m02 * m02, c12 = m01 * m02 - m00 * m12, c22 = m00 * m11 - m01 * m01;
            var factor = Vector4.One / (m00 * c00 + m01 * c01 + m02 * c02);
            Vector4 p0 = (c00 * r0 + c01 * r1 + c02 * r2) * factor, p1 = (c01 * r0 + c11 * r1 + c12 * r2) * factor, p2 = (c02 * r0 + c12 * r1 + c22 * r2) * factor;
            piece.Step0 = p0 - p1 + p2 * (2 / 3f);
            piece.Step1 = 2 * p1 - 4 * p2;
            piece.Step2 = 4 * p2;

            static Vector128<float> Max(Vector128<float> x, Vector128<float> y, Vector128<float> z) => Vector128.Max(Vector128.Max(x, y), z);
        }

        private readonly bool IsExact(Vector128<float> values, Vector4 polynomial, Vector128<float> places)
        {
            // An error in light counts as the one of the number of sRGB. Large numbers have the same relative error.
            var size = Vector128.Abs(values);
            var limit = (isEncoded ? Vector128<float>.One : GetStep(size)) * Vector128.Max(size, Vector128<float>.One) * MaxError;
            return Vector128.LessThanOrEqualAll(Vector128.Abs(values - Compute(polynomial, places)), limit);
        }

        // How much light a step of the numbers of sRGB is.
        private static Vector128<float> GetStep(Vector128<float> light)
            => Vector128.Max(VectorMath.Pow(Vector128.Max(light, Vector128.Create(0.0001f)), 0.58333333f) * 2.275f, Vector128.Create(1 / 12.92f));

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
