// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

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
/// In the common spaces, <see cref="ColorSpace.Oklab"/>, <see cref="ColorSpace.EncodedSrgb"/> and <see cref="ColorSpace.Linear"/>, no color is more than an
/// eighth of a step of 10 bits away from the exact one, as the number that a target stores. In the others, with an alpha of its own or with a
/// <see cref="GradientStop.MiddleOffset"/>, it is a quarter, and a half for light that is more than 4 times as strong as white. Most gradients need one piece
/// between two stops: all that mix the numbers of the target, and those in Oklab for linear light, unless the color and the alpha change together. The others
/// need 2 to 7 on average, and rarely more than 20. They are short where a curve bends, close to black or to an alpha of 0. The pieces begin and end at the
/// stops, so a hard change stays one.
/// </para>
/// <para>
/// Where <see cref="Gradient.Gamut"/> changes colors, the search in <see cref="Color.FitTo"/> can give small steps. There the builder aims for
/// half a step of 10 bits at its sample points. It stops splitting at 1/16384 of the way. Near a jump in the search the difference
/// can be as large as the jump itself.
/// </para>
/// <para>
/// There are at most 64 pieces between two stops if the numbers grow evenly in a common space, and 256 for all else. A gradient has at most 65,536 pieces of 64
/// bytes, or as many as it has stops. So with very many stops, there can be fewer pieces between two of them than this accuracy needs. More than
/// <see cref="MaxCompared"/> pieces have a <see cref="Table"/> of 1 KB.
/// </para>
/// <para>
/// If that is not enough, all pieces between the two stops get a larger error. In the first and the last 1/4096 of the way, the curve of a
/// <see cref="GradientStop.MiddleOffset"/> can be steeper than any polynomial, and has any color between the ones at both ends of that part.
/// </para>
/// <para>
/// A place is a <see cref="float"/>. Between two stops that are only some of these numbers apart, a place has the color of the way up to one number beside it.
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
    private const int MaxPiecesOfRareWays = 256;

    // A shorter part of the way between two stops is always one piece. The steepest curve of a hint needs 1/150,000 outside of its steep end.
    private const float MinLength = 1 / 1048576f;

    // The part of the way beside each stop where the curve of a hint can be steeper than any polynomial, and the shortest piece there
    private const float SteepEnd = 1 / 4096f;
    private const float MinLengthAtSteepEnd = 1 / 16384f;

    // An eighth of a step of 10 bits, the finest numbers that anybody sees. The check has only some places, and between them the error can be a little larger.
    private const float MaxError = 0.7f / (8 * 1023);

    // Do not subdivide a smooth curve to follow the small steps of the chroma search in Color.FitTo.
    private const float FittedError = 0.5f / 1023;

    // If the pieces are not enough for this one, there is no other try.
    private const float LargestError = 0.01f;

    private readonly GradientPiece[] _pieces;
    private readonly float[] _table = [];

    /// <summary>Computes the pieces of a gradient.</summary>
    /// <param name="gradient">The gradient. Its <see cref="Gradient.Spread"/> and its geometry do not matter.</param>
    /// <param name="blendSpace">What the target mixes.</param>
    [SkipLocalsInit]
    public GradientPieces(Gradient gradient, BlendSpace blendSpace)
    {
        var stops = gradient.Stops;
        var builder = new Builder(gradient, blendSpace, stackalloc GradientPiece[MaxCompared]);
        var last = stops.Length - 1;
        if (last < 1)
        {
            builder.AddColor(last < 0 ? default : builder.GetOwnColor(0), last < 0 ? 0 : GetPlace(stops[0].Offset));
        }
        for (var i = 0; i < last; i++)
        {
            var (start, end) = (GetPlace(stops[i].Offset), GetPlace(stops[i + 1].Offset));
            builder.SetWay(i);
            if (i == 0 && (start == end || builder.Way.IsChangedAtStart || stops[0].Components is { IsWhole: false }))
            {
                // Before the first stop. It has no place of its own.
                builder.AddColor(builder.GetOwnColor(0), start);
            }
            builder.Add(start, end);
            if (i == last - 1 && (start == end || builder.Way.IsChangedAtEnd || stops[last].Offset > MaxPlace || stops[last].Components is { IsWhole: false }))
            {
                builder.AddColor(builder.GetOwnColor(last), end);
            }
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

    }

    private static float GetPlace(double offset) => (float)Math.Clamp(offset, -MaxPlace, MaxPlace);

    /// <summary>Gets the pieces in their order. There is at least one.</summary>
    public ReadOnlySpan<GradientPiece> Pieces => _pieces;

    /// <summary>
    /// Gets the piece at the start of each of the <see cref="Cells"/>, and the one at the end. A place in a cell has a piece between its number and the next
    /// one. A place below 0 has no piece after the first number, and one from 1 on has none before the last cell. The table is empty if there are few pieces.
    /// </summary>
    public ReadOnlySpan<float> Table => _table;

    /// <summary>Gets how many places a piece needs among the stops of a frame.</summary>
    public static int RecordsOfPiece => Unsafe.SizeOf<GradientPiece>() / Unsafe.SizeOf<GpuGradientStop>();

    /// <summary>Gets how many places the pieces need among the stops of a frame.</summary>
    public int RecordCount => GetRecordsBeforePieces(_pieces.Length) + _pieces.Length * RecordsOfPiece;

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

    /// <summary>Writes one piece, which has the mean of all colors from 0 to 1, for a gradient that repeats them within less than a pixel.</summary>
    /// <param name="records">Gets it, with <see cref="RecordsOfPiece"/> elements.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    public void WriteMean(Span<GpuGradientStop> records, bool isClipped)
    {
        var sum = Vector4.Zero;
        for (var i = 0; i < _pieces.Length; i++)
        {
            // Before the piece and after it, its first and its last color go on.
            ref readonly var piece = ref _pieces[i];
            var start = i == 0 ? 0 : Math.Clamp(piece.Start, 0, 1);
            var end = i + 1 < _pieces.Length ? Math.Clamp(_pieces[i + 1].Start, 0, 1) : 1;
            var (first, last) = (Math.Clamp(piece.Start, start, end), Math.Clamp(piece.Scale > 0 ? piece.Start + 1 / piece.Scale : piece.Start, start, end));
            sum += GetSum(piece, start, first) + GetSumOfPiece(piece, first, last) + GetSum(piece, last, end);
        }
        MemoryMarshal.Cast<GpuGradientStop, GradientPiece>(records)[0] = new() { Color0 = sum };

        // Where a color is cut off, it is no polynomial. So the piece is then many short ones.
        Vector4 GetSumOfPiece(in GradientPiece piece, float start, float end)
        {
            const int parts = 32;
            var (sum, isCut) = (Vector4.Zero, false);
            for (var i = 0; isClipped && i <= parts && !isCut; i++)
            {
                var place = float.Lerp(start, end, i / (float)parts);
                isCut = Vector4.Distance(piece.GetColor(place, isClipped: false), piece.GetColor(place, isClipped: true)) > 1e-5f;
            }
            if (!isCut)
            {
                return GetSum(piece, start, end);
            }
            for (var i = 0; i < parts; i++)
            {
                sum += GetSum(piece, float.Lerp(start, end, i / (float)parts), float.Lerp(start, end, (i + 1) / (float)parts));
            }
            return sum;
        }

        // The rule of Gauss with four places, which is exact for a polynomial.
        Vector4 GetSum(in GradientPiece piece, float start, float end)
        {
            var (middle, half) = ((start + end) * 0.5f, (end - start) * 0.5f);
            return half > 0
                ? ((piece.GetColor(middle - half * 0.86113631f, isClipped) + piece.GetColor(middle + half * 0.86113631f, isClipped)) * 0.34785485f
                    + (piece.GetColor(middle - half * 0.33998104f, isClipped) + piece.GetColor(middle + half * 0.33998104f, isClipped)) * 0.65214515f) * half
                : Vector4.Zero;
        }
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

    private ref struct Builder(Gradient gradient, BlendSpace blendSpace, Span<GradientPiece> memory)
    {
        private readonly ColorSpace _space = gradient.Interpolation;
        private Span<GradientPiece> _pieces = memory;
        private int _count;
        private PooledBuffer<GradientPiece> _pooled;

        // How many times the parts between two stops may still become two, whether they may at all, whether that was not enough, and the largest error of a part
        private int _splits;
        private bool _canSplit;
        private bool _needsMoreSplits;
        private bool _hasFittedColor;
        private float _maxError;

        // The second color of the last way, which is the first one of the next.
        private ColorComponents _last;
        private bool _isLastRounded;

        // Most ways are a line in a common space. These are the numbers at both ends, multiplied by their alpha, and the alpha.
        private bool _isSimple;
        private Vector4 _from;
        private Vector4 _to;

        // Where the polynomials are checked. The ones of the colors are exact at 0, 1/4, 3/4 and 1, so their errors are the largest between these places.
        private static Vector128<float> FirstPlaces => Vector128.Create(0.03f, 0.12f, 0.18f, 0.4f);

        private static Vector128<float> LastPlaces => Vector128.Create(0.6f, 0.82f, 0.88f, 0.97f);

        /// <summary>The way between two stops.</summary>
        public GradientWay Way;

        /// <summary>Starts with the way between a stop and the next one. The stops come in their order.</summary>
        public void SetWay(int index)
        {
            var (from, isFromRounded) = (_last, _isLastRounded);
            if (index == 0)
            {
                from = gradient.GetComponents(0, out isFromRounded);
            }
            var to = _last = gradient.GetComponents(index + 1, out _isLastRounded);
            var (start, end) = (gradient.Stops[index], gradient.Stops[index + 1]);
            ColorComponents.Match(ref from, ref to, gradient.HueDirection, isFromRounded || _isLastRounded);
            Way = new(gradient, blendSpace, from, to, start.Offset, end.Offset, start.MiddleOffset, MaxPlace);
            _hasFittedColor = false;
            _isSimple = Way.IsLine && (_space is ColorSpace.Linear or ColorSpace.EncodedSrgb or ColorSpace.Oklab
                || (_space == ColorSpace.DisplayP3 && blendSpace == BlendSpace.EncodedDisplayP3));
            (_from, _to) = (GetValue(from), GetValue(to));

            static Vector4 GetValue(in ColorComponents color)
            {
                var (first, second, third, alpha) = color.Values;
                var factor = Math.Clamp((float)alpha, 0, 1);
                return new(new Vector3((float)first, (float)second, (float)third) * factor, factor);
            }
        }

        /// <summary>Gets the color of a stop alone, for the target, and multiplied by its alpha. A number that is missing is 0.</summary>
        public readonly Vector4 GetOwnColor(int index)
        {
            if (gradient.BoundedGamut is { } gamut)
            {
                // There is no mix here. A conversion to the interpolation space can lose a component, as in HSL at lightness zero.
                var own = gradient.Stops[index].Color.FitTo(gamut);
                var alpha = Math.Clamp(own.A, 0, 1);
                if (alpha < Paint.MinAlpha)
                {
                    return new(0, 0, 0, alpha);
                }
                var (r, g, b) = ColorSpaces.FromLinear(blendSpace.ToColorSpace(), own.R, own.G, own.B);
                return new((float)r * alpha, (float)g * alpha, (float)b * alpha, alpha);
            }
            var color = ColorComponents.From(gradient.Stops[index].Color, _space);
            return new GradientWay(gradient, blendSpace, color, color, 0, 0, null, MaxPlace).GetColorOfStop(0);
        }

        private readonly Vector4 GetSimpleColor(Vector4 value)
        {
            var colors = GetSimpleColors(value, value, Vector128<float>.Zero, out var alpha);
            return new(colors.Red.ToScalar(), colors.Green.ToScalar(), colors.Blue.ToScalar(), alpha.ToScalar());
        }

        // One color. There is no step, so it gets no pattern.
        public void AddColor(Vector4 color, float start) => AddPiece(new() { Color0 = color, Color2 = new(0, 0, 0, start) });

        private void AddPiece(in GradientPiece piece)
        {
            if (_count == _pieces.Length)
            {
                _pooled.Grow(_pieces, _count + 1);
                _pieces = _pooled.Span;
            }
            _pieces[_count++] = piece;
        }

        // The end of the builder
        public GradientPiece[] ToArray()
        {
            var result = _pieces[.._count].ToArray();
            _pooled.Dispose();
            return result;
        }

        /// <summary>Adds the colors between two stops.</summary>
        public void Add(float start, float end)
        {
            if (!(start < end))
            {
                return;
            }
            if (Way.IsChangedAtStart || Way.IsChangedAtEnd || (_isSimple ? _from == _to : Way.IsOneColor))
            {
                AddColor(_isSimple ? GetSimpleColor(_from) : Way.GetColorOfStop(Way.IsChangedAtStart ? 1 : 0), start);
                return;
            }

            // The numbers of the target grow evenly, also if a color only fades. And in Oklab with the same alpha, light is a polynomial of degree 3.
            var isExact = _isSimple && (_space == blendSpace.ToColorSpace() || Math.Min(_from.W, _to.W) < Paint.MinAlpha
                || (_space == ColorSpace.Oklab && !blendSpace.IsEncoded() && _from.W == _to.W));
            if (isExact)
            {
                _canSplit = false;
                AddPart(start, end, 0, 1);
                return;
            }
            _splits = Math.Clamp(MaxCount / gradient.Stops.Length, 1, _isSimple ? MaxPiecesOfStops : MaxPiecesOfRareWays) - 1;

            // A polynomial cannot bend at once, so the parts end where the way does it.
            Span<float> bends = stackalloc float[GradientWay.MaxBends];
            bends = bends[..Way.GetBends(bends)];
            bends = bends.Length <= _splits ? bends : [];

            _canSplit = _splits > 0;

            // If there are too few pieces, all parts get larger errors, and not only the last ones. With 4 times the error, there are about 30 % fewer pieces.
            var (count, splits) = (_count, _splits - bends.Length);
            for (_maxError = MaxError; ; _maxError *= 4)
            {
                (_count, _splits, _needsMoreSplits) = (count, splits, false);
                var first = 0f;
                foreach (var bend in bends)
                {
                    if (GetPlaceOf(start, end, first) < GetPlaceOf(start, end, bend) && GetPlaceOf(start, end, bend) < end)
                    {
                        AddPart(start, end, first, bend);
                        first = bend;
                    }
                }
                AddPart(start, end, first, 1);
                if (!_needsMoreSplits || _maxError > LargestError)
                {
                    break;
                }
            }
        }

        private static float GetPlaceOf(float start, float end, float share) => share == 1 ? end : start + (end - start) * share;

        // A part from one share of the way to another one. It becomes two if a polynomial is not exact enough.
        private void AddPart(float start, float end, float first, float last, scoped ReadOnlySpan<GradientWay.Sample> ends = default)
        {
            var (length, middle) = (last - first, (first + last) * 0.5f);
            float partStart = GetPlaceOf(start, end, first), partEnd = GetPlaceOf(start, end, last), partMiddle = GetPlaceOf(start, end, middle);

            // The polynomials through the colors at 0, 1/4, 3/4 and 1
            var shares = Vector128.Create(0, 0.25f, 0.75f, 1) * length + Vector128.Create(first);
            var colors = GetColors(shares, out var alpha, ends);
            Vector4 red = GetPolynomial(colors.Red), green = GetPolynomial(colors.Green), blue = GetPolynomial(colors.Blue);
            // The search for chroma can change by several steps of 8 bits on the long way from yellow to cyan in Oklch.
            // Subdividing to follow its last digit uses up the pieces that the rest of the curve needs.
            var minLength = _hasFittedColor || last <= SteepEnd || first >= 1 - SteepEnd ? MinLengthAtSteepEnd : MinLength;
            if (_canSplit && length > minLength && partStart < partMiddle && partMiddle < partEnd
                && !(IsExactAt(_hasFittedColor ? FirstPlaces.WithElement(3, 0.5f) : FirstPlaces, first, length, red, green, blue, alpha, out var inner)
                    && IsExactAt(LastPlaces, first, length, red, green, blue, alpha, out _)))
            {
                if (_splits > 0)
                {
                    _splits--;
                    if (_hasFittedColor)
                    {
                        // Fitting can take a chroma search at each sample. Keep the actual shares: the first check may
                        // still have used 0.4 instead of 0.5, and after a bend two ways of computing an end can round differently.
                        ReadOnlySpan<GradientWay.Sample> samples =
                        [
                            new(shares[0], new(colors.Red[0], colors.Green[0], colors.Blue[0], alpha[0])),
                            inner,
                            new(shares[3], new(colors.Red[3], colors.Green[3], colors.Blue[3], alpha[3])),
                        ];
                        AddPart(start, end, first, middle, samples[..2]);
                        AddPart(start, end, middle, last, samples[1..]);
                    }
                    else
                    {
                        AddPart(start, end, first, middle);
                        AddPart(start, end, middle, last);
                    }
                    return;
                }
                _needsMoreSplits = true;
            }
            if (!_isSimple && length <= minLength)
            {
                // The curve can be too steep for a polynomial, which would go far beyond both colors.
                (red, green, blue) = (GetLine(colors.Red), GetLine(colors.Green), GetLine(colors.Blue));
            }

            AddPiece(new()
            {
                Color0 = new(red.X, green.X, blue.X, alpha.ToScalar()),
                Color1 = new(red.Y, green.Y, blue.Y, alpha[3] - alpha.ToScalar()),
                Color2 = new(red.Z, green.Z, blue.Z, partStart),
                Color3 = new(red.W, green.W, blue.W, 1 / (partEnd - partStart)),
            });

            static Vector4 GetLine(Vector128<float> values) => new(values.ToScalar(), values[3] - values.ToScalar(), 0, 0);
        }

        // The alphas are the ones at the places of the polynomials.
        private bool IsExactAt(Vector128<float> places, float first, float length, Vector4 red, Vector4 green, Vector4 blue, Vector128<float> alphas,
            out GradientWay.Sample fourth)
        {
            var shares = places * length + Vector128.Create(first);
            var colors = GetColors(shares, out var alpha);
            fourth = new(shares[3], new(colors.Red[3], colors.Green[3], colors.Blue[3], alpha[3]));
            var error = _hasFittedColor ? Math.Max(_maxError, FittedError) : _maxError;
            return IsExact(colors.Red, red, places, error) && IsExact(colors.Green, green, places, error) && IsExact(colors.Blue, blue, places, error)
                && (!Way.HasCurvedAlpha || IsExact(alpha, new(alphas[0], alphas[3] - alphas[0], 0, 0), places, _maxError)); // A color is cut off at its alpha.
        }

        private readonly bool IsExact(Vector128<float> values, Vector4 polynomial, Vector128<float> places, float error)
        {
            // An error in light counts as the one of the number of sRGB. Large numbers have the same relative error.
            var size = Vector128.Abs(values);
            var limit = (blendSpace.IsEncoded() ? Vector128<float>.One : GetStep(size)) * VectorHelper.Max(size, Vector128<float>.One) * error;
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
        private Colors GetColors(Vector128<float> shares, out Vector128<float> alpha, scoped ReadOnlySpan<GradientWay.Sample> ends = default)
            => _isSimple ? GetSimpleColors(_from, _to, shares, out alpha) : GetExactColors(shares, out alpha, ends);

        private Colors GetExactColors(Vector128<float> shares, out Vector128<float> alpha, scoped ReadOnlySpan<GradientWay.Sample> ends)
        {
            _hasFittedColor |= Way.GetColors(shares, out var red, out var green, out var blue, out alpha, ends);
            return new(red, green, blue);
        }

        private readonly Colors GetSimpleColors(Vector4 from, Vector4 to, Vector128<float> shares, out Vector128<float> alpha)
        {
            alpha = Mix(from.W, to.W);
            Vector128<float> red = Mix(from.X, to.X), green = Mix(from.Y, to.Y), blue = Mix(from.Z, to.Z);
            if (_space == blendSpace.ToColorSpace())
            {
                return new(red, green, blue);
            }
            var isVisible = Vector128.GreaterThanOrEqual(alpha, Vector128.Create(Paint.MinAlpha));
            var divisor = Vector128.ConditionalSelect(isVisible, alpha, Vector128<float>.One);
            (red, green, blue) = (red / divisor, green / divisor, blue / divisor);
            if (_space == ColorSpace.Oklab)
            {
                var longCone = red + green * 0.39633778f + blue * 0.21580376f;
                var mediumCone = red - green * 0.10556135f - blue * 0.06385417f;
                var shortCone = red - green * 0.08948418f - blue * 1.2914855f;
                (longCone, mediumCone, shortCone) = (longCone * longCone * longCone, mediumCone * mediumCone * mediumCone, shortCone * shortCone * shortCone);
                red = longCone * 4.0767416f - mediumCone * 3.3077116f + shortCone * 0.23096990f;
                green = mediumCone * 2.6097574f - longCone * 1.2684380f - shortCone * 0.34131938f;
                blue = shortCone * 1.7076147f - longCone * 0.0041960761f - mediumCone * 0.70341861f;
            }
            else if (_space == ColorSpace.EncodedSrgb)
            {
                (red, green, blue) = (VectorMath.DecodeSrgb(red), VectorMath.DecodeSrgb(green), VectorMath.DecodeSrgb(blue));
            }
            if (blendSpace.IsDisplayP3())
            {
                var m = ColorSpaceMatrix.SrgbToDisplayP3;
                (red, green, blue) = (
                    red * (float)m.Column0.X + green * (float)m.Column1.X + blue * (float)m.Column2.X,
                    red * (float)m.Column0.Y + green * (float)m.Column1.Y + blue * (float)m.Column2.Y,
                    red * (float)m.Column0.Z + green * (float)m.Column1.Z + blue * (float)m.Column2.Z);
            }
            if (blendSpace.IsEncoded())
            {
                (red, green, blue) = (VectorMath.EncodeSrgb(red), VectorMath.EncodeSrgb(green), VectorMath.EncodeSrgb(blue));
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
