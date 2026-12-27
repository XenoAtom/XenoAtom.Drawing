using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>
/// Compares the pixels of a file with the picture of resvg. Inside of a shape they are the same. At an edge, both sides have an error: resvg counts 4 × 4 points
/// of a pixel, and we may be a tenth of a pixel away. So a difference there is a share of the contrast, which is about a distance in pixels.
/// </summary>
/// <remarks>
/// It finds what is drawn in a wrong way, and not every small fault: resvg is not exact enough for that. A thin line that is 5 % too wide passes. Tests with exact
/// references find these: <c>Rects_AreExact</c>, <c>PathsWithoutOverlaps_AreExact</c> and <c>Strokes_AreExact</c> for the place of an edge and the width of a line,
/// <c>TurnedRectsAndLines</c> and <c>ThinStrokes_KeepTheirArea</c> for thin lines, and <c>AnyGradient_HasTheColorsOfTheReference</c> for gradients.
/// </remarks>
public sealed class SvgComparison
{
    /// <summary>What two roundings to 8 bits can differ, with one of them in a layer.</summary>
    private const int Rounding = 2;

    /// <summary>
    /// The limit for one pixel. Most of it is for resvg, which misses a quarter with its 4 points in a row. Against an exact stroke of a curve, it is up to 0.47
    /// away and we are up to 0.14.
    /// </summary>
    public const double MaxShare = 0.55;

    /// <summary>The limit for the root of the mean square. It finds a shape that is moved.</summary>
    public const double MaxSquare = 0.14;

    /// <summary>The limit for the mean with its sign. It finds a shape that is a bit too large or too small everywhere.</summary>
    public const double MaxMean = 0.03;

    private readonly int _width;
    private readonly int _height;
    private readonly uint[] _expected;
    private readonly uint[] _actual;
    private readonly int _count;
    private readonly double _share;
    private readonly double _square;
    private readonly double _mean;

    /// <param name="expected">The picture of resvg, with a straight alpha.</param>
    /// <param name="actual">The first pixel, multiplied by its alpha.</param>
    /// <param name="stride">The number of pixels to the next row.</param>
    public SvgComparison(Bitmap expected, ReadOnlySpan<ColorRgba8> actual, int stride)
    {
        (_width, _height) = (expected.Width, expected.Height);
        var colors = MemoryMarshal.Cast<byte, ColorRgba8>(expected.Pixels).ToArray();
        foreach (ref var color in colors.AsSpan())
        {
            byte Multiply(byte value, byte alpha) => (byte)((value * alpha + 127) / 255);
            color = new(Multiply(color.R, color.A), Multiply(color.G, color.A), Multiply(color.B, color.A), color.A);
        }
        _expected = MemoryMarshal.Cast<ColorRgba8, uint>(colors).ToArray();
        _actual = new uint[_expected.Length];
        for (var y = 0; y < _height; y++)
        {
            MemoryMarshal.Cast<ColorRgba8, uint>(actual.Slice(y * stride, _width)).CopyTo(_actual.AsSpan(y * _width));
        }

        // Nearly every file has the same black frame, 1.5 of 200 units wide with its margin. It would hide the errors of what is in it.
        var border = Math.Max(_width, _height) / 100 + 1;
        var (contrasts, squares, contrastSquares) = (0L, 0L, 0L);
        var sums = Vector128<int>.Zero;
        for (var y = 0; y < _height; y++)
        {
            for (var x = 0; x < _width; x++)
            {
                var index = y * _width + x;
                var difference = GetLargest(_expected[index], _actual[index]);
                var contrast = GetContrast(x, y);
                var isInside = x >= border && x < _width - border && y >= border && y < _height - border;
                if (contrast > Rounding && isInside)
                {
                    contrasts += contrast;
                    contrastSquares += contrast * contrast;
                }
                if (difference > Rounding)
                {
                    _count++;
                    // Without an edge in the picture of resvg, there is nothing to be beside of
                    _share = Math.Max(_share, IsFlat(_expected, x, y) ? 1 : (difference - Rounding) / (double)contrast);
                    if (isInside)
                    {
                        squares += difference * difference;
                        sums += Widen(_actual[index]) - Widen(_expected[index]);
                    }
                }
            }
        }
        sums = Vector128.Abs(sums);
        _square = Math.Sqrt(squares / (double)Math.Max(contrastSquares, 1));
        _mean = Math.Max(Math.Max(sums[0], sums[1]), Math.Max(sums[2], sums[3])) / (double)Math.Max(contrasts, 1);
    }

    /// <summary>Gets the three values that have limits: the largest one of a pixel, the root of the mean square, and the mean without its sign.</summary>
    public (double Pixel, double Square, double Mean) Values => (_share, _square, _mean);

    /// <summary>Gets whether no pixel differs by more than its rounding.</summary>
    public bool IsEqual => _count == 0;

    /// <summary>Gets whether the differences are within the limits.</summary>
    public bool IsSame => _share <= MaxShare && _square <= MaxSquare && _mean <= MaxMean;

    /// <summary>Gets whether the differences are those of a line in the list. Another GPU rounds in another way, but does not draw something else.</summary>
    /// <param name="numbers">The values for one pixel, the mean square and the mean, as <see cref="ToString"/> writes them.</param>
    public bool IsAs(string numbers)
    {
        var values = numbers.Split(' ').Select(number => double.Parse(number, CultureInfo.InvariantCulture)).ToArray();

        // A pixel that has no edge in the picture of resvg counts as 1 as soon as it differs by one step more than the rounding, and the renderers can round it to
        // different sides. So above the limit, only the two means say how large the difference is.
        var isSamePixel = Math.Abs(_share - values[0]) <= 0.1 || Math.Min(_share, values[0]) > MaxShare;
        return isSamePixel && Math.Abs(_square - values[1]) <= 0.02 && Math.Abs(_mean - values[2]) <= 0.01;
    }

    /// <summary>Writes the three values that have limits.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{_share:0.00} {_square:0.000} {_mean:0.000}");

    /// <summary>Gets how much the pixels around one differ from each other in both pictures: the height of an edge.</summary>
    private int GetContrast(int x, int y)
    {
        if (IsFlat(_expected, x, y) && IsFlat(_actual, x, y))
        {
            return 0; // Most of a picture, and much faster on a computer without SIMD
        }
        var (least, most) = (Vector128<byte>.AllBitsSet, Vector128<byte>.Zero);
        for (var row = Math.Max(0, y - 1); row <= Math.Min(_height - 1, y + 1); row++)
        {
            for (var index = row * _width + Math.Max(0, x - 1); index <= row * _width + Math.Min(_width - 1, x + 1); index++)
            {
                Vector128<byte> expected = Vector128.Create(_expected[index]).AsByte(), actual = Vector128.Create(_actual[index]).AsByte();
                least = Vector128.Min(least, Vector128.Min(expected, actual));
                most = Vector128.Max(most, Vector128.Max(expected, actual));
            }
        }
        return GetLargest(most.AsUInt32()[0], least.AsUInt32()[0]);
    }

    /// <summary>Gets whether a pixel and those around it have the color that the pixel has in the picture of resvg.</summary>
    private bool IsFlat(uint[] pixels, int x, int y)
    {
        var color = _expected[y * _width + x];
        var (left, count) = (Math.Max(0, x - 1), Math.Min(_width - 1, x + 1) - Math.Max(0, x - 1) + 1);
        for (var row = Math.Max(0, y - 1); row <= Math.Min(_height - 1, y + 1); row++)
        {
            if (pixels.AsSpan(row * _width + left, count).ContainsAnyExcept(color))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Gets the largest difference of a component.</summary>
    private static int GetLargest(uint left, uint right)
    {
        if (left == right)
        {
            return 0;
        }
        var difference = Vector128.Abs(Widen(left) - Widen(right));
        return Math.Max(Math.Max(difference[0], difference[1]), Math.Max(difference[2], difference[3]));
    }

    private static Vector128<int> Widen(uint color) => Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(color).AsByte())).AsInt32();

    /// <summary>Writes three pictures side by side over white: the one of resvg, ours, and where they differ.</summary>
    public void Save(string path)
    {
        var pixels = new List<(byte, byte, byte)>(3 * _expected.Length);
        for (var y = 0; y < _height; y++)
        {
            var expected = _expected.AsSpan(y * _width, _width);
            var actual = _actual.AsSpan(y * _width, _width);
            foreach (var color in (ReadOnlySpan<uint>)[.. expected, .. actual])
            {
                var values = Widen(color);
                // The pattern against bands can make a color 1 larger than its alpha
                values = Vector128.Min(values + Vector128.Create(255 - values[3]), Vector128.Create(255));
                pixels.Add(((byte)values[0], (byte)values[1], (byte)values[2]));
            }
            for (var x = 0; x < _width; x++)
            {
                var difference = GetLargest(expected[x], actual[x]);
                pixels.Add(difference <= Rounding ? ((byte)0, (byte)0, (byte)(difference * 60)) : ((byte)Math.Min(255, 60 + difference * 3), (byte)difference, (byte)0));
            }
        }
        PngFile.Write(path, _width * 3, _height, pixels);
    }
}
