using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>
/// Compares the pixels of a file with the picture of resvg. Inside of a shape they are the same. At an edge, both sides have an error: resvg counts 4 × 4 points
/// of a pixel, and we may be a quarter of a pixel away. So a difference there is a share of the contrast, which is about a distance in pixels.
/// </summary>
internal sealed class SvgComparison
{
    /// <summary>What two roundings to 8 bits can differ, with one of them in a layer.</summary>
    private const int Rounding = 2;

    /// <summary>
    /// The limit for one pixel: a diagonal edge a quarter of a pixel away changes 0.35 of it, and resvg misses a quarter with its 4 points in a row. Against an
    /// exact stroke of a curve, it is up to 0.47 away and we are up to 0.24.
    /// </summary>
    private const double MaxShare = 0.6;

    /// <summary>The limit for the root of the mean square. It finds a shape that is moved.</summary>
    private const double MaxSquare = 0.125;

    /// <summary>The limit for the mean with its sign. It finds a shape that is a bit too large or too small everywhere.</summary>
    private const double MaxMean = 0.025;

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

        var (contrasts, squares, contrastSquares) = (0L, 0L, 0L);
        var sums = Vector128<int>.Zero;
        for (var y = 0; y < _height; y++)
        {
            for (var x = 0; x < _width; x++)
            {
                var index = y * _width + x;
                var difference = GetLargest(_expected[index], _actual[index]);
                var contrast = GetContrast(x, y);
                if (difference > Rounding)
                {
                    _count++;
                    _share = Math.Max(_share, (difference - Rounding) / (double)Math.Max(contrast, 1));
                }
                if (contrast > Rounding)
                {
                    contrasts += contrast;
                    contrastSquares += contrast * contrast;
                    squares += difference * difference;
                    sums += Widen(_actual[index]) - Widen(_expected[index]);
                }
            }
        }
        sums = Vector128.Abs(sums);
        _square = Math.Sqrt(squares / (double)Math.Max(contrastSquares, 1));
        _mean = Math.Max(Math.Max(sums[0], sums[1]), Math.Max(sums[2], sums[3])) / (double)Math.Max(contrasts, 1);
    }

    /// <summary>Gets whether no pixel differs by more than its rounding.</summary>
    public bool IsEqual => _count == 0;

    /// <summary>Gets whether the differences are within the limits.</summary>
    public bool IsSame => _share <= MaxShare && _square <= MaxSquare && _mean <= MaxMean;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{_count} pixels differ by at most {_share:0.00} of the contrast (limit {MaxShare}), mean square {_square:0.000} ({MaxSquare}), mean {_mean:0.000} ({MaxMean})");

    /// <summary>Gets how much the pixels around one differ from each other in both pictures: the height of an edge.</summary>
    private int GetContrast(int x, int y)
    {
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
                pixels.Add(((byte)(values[0] + 255 - values[3]), (byte)(values[1] + 255 - values[3]), (byte)(values[2] + 255 - values[3])));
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
