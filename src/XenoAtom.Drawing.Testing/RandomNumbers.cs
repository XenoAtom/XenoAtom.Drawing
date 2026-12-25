namespace XenoAtom.Drawing.Testing;

/// <summary>Random numbers that find faults: of all sizes, and the special ones that code forgets.</summary>
/// <param name="seed">The start of the sequence. The same one gives the same numbers.</param>
public sealed class RandomNumbers(int seed)
{
    private static readonly double[] s_special =
    [
        double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -0.0, 1, -1, 0.5, -0.5, 2, 3, 1e-300, -1e-300, 1e300, -1e300,
        double.Epsilon, double.MaxValue, double.MinValue, int.MaxValue, int.MinValue, (1 << 30) - 0.5, -(1 << 30) - 0.5,
    ];

    private readonly Random _random = new(seed);

    /// <summary>Gets an integer from 0 to a limit, which is not included.</summary>
    public int NextInt(int limit) => _random.Next(limit);

    /// <summary>Gets a finite number between two others.</summary>
    public double Next(double min, double max) => min + _random.NextDouble() * (max - min);

    /// <summary>Gets a small whole number, so that equal values and shared edges are common.</summary>
    public double NextSmall() => _random.Next(-4, 5);

    /// <summary>Gets a finite number of any size from about 10⁻⁹ to 10⁹, with any sign.</summary>
    public double NextFinite() => Math.ScaleB(_random.NextDouble() * 2 - 1, _random.Next(-30, 31));

    /// <summary>Gets one of all kinds: small, of any size, or a special one such as an infinite number or one that is none.</summary>
    public double NextAny() => _random.Next(3) switch
    {
        0 => s_special[_random.Next(s_special.Length)],
        1 => NextSmall(),
        _ => NextFinite(),
    };
}
