namespace XenoAtom.Drawing.Testing;

/// <summary>How much of each pixel is covered, from 0 to 1.</summary>
/// <param name="pixels">The pixels of the map.</param>
public sealed class CoverageMap(Rect32 pixels)
{
    private readonly double[] _values = new double[pixels.Width * pixels.Height];

    /// <summary>Gets the pixels of this map.</summary>
    public Rect32 Pixels { get; } = pixels;

    /// <summary>Gets the coverage of a pixel.</summary>
    public double this[int x, int y] => GetRow(y)[x - Pixels.Left];

    /// <summary>Gets the covered area.</summary>
    public double Area => _values.Sum();

    /// <summary>Gets the coverage of a row of pixels, from the left to the right.</summary>
    public Span<double> GetRow(int y) => _values.AsSpan((y - Pixels.Top) * Pixels.Width, Pixels.Width);

    /// <summary>Finds the pixel where another map of the same size differs most.</summary>
    public (double Difference, Point32 Pixel) FindLargestDifference(CoverageMap other)
    {
        CheckSize(other);
        var index = 0;
        for (var i = 0; i < _values.Length; i++)
        {
            // A difference that is NaN is the largest one.
            if (!(Math.Abs(_values[i] - other._values[i]) <= Math.Abs(_values[index] - other._values[index])))
            {
                index = i;
            }
        }
        return (Math.Abs(_values[index] - other._values[index]), new(Pixels.Left + index % Pixels.Width, Pixels.Top + index / Pixels.Width));
    }

    /// <summary>Writes a picture: what is covered is black.</summary>
    public void SavePng(string path) => PngFile.Write(path, Pixels.Width, Pixels.Height, _values.Select(value => (ToByte(1 - value), ToByte(1 - value), ToByte(1 - value))));

    /// <summary>Writes a picture that compares: gray is covered in both, red only in this map, and blue only in the other one.</summary>
    public void SavePng(string path, CoverageMap other)
    {
        CheckSize(other);
        PngFile.Write(path, Pixels.Width, Pixels.Height, _values.Zip(other._values, (value, second) =>
        {
            var common = 1 - Math.Min(value, second) * 0.5;
            return (ToByte(common - Math.Max(0, second - value)), ToByte(common - Math.Abs(value - second)), ToByte(common - Math.Max(0, value - second)));
        }));
    }

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);

    private void CheckSize(CoverageMap other)
    {
        if (other.Pixels != Pixels)
        {
            throw new ArgumentException($"The maps have other pixels: {Pixels} and {other.Pixels}.", nameof(other));
        }
    }
}
