using System.Globalization;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>The middle of several measurements, and the range of all of them.</summary>
internal readonly record struct Spread(double Median, double Least, double Most)
{
    public static Spread Of(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return new(sorted[sorted.Length / 2], sorted[0], sorted[^1]);
    }

    public string ToString(string format)
    {
        var culture = CultureInfo.InvariantCulture;
        return $"{Median.ToString(format, culture)} ({Least.ToString(format, culture)} to {Most.ToString(format, culture)})";
    }
}
