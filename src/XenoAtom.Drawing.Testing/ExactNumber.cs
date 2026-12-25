using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>
/// A number without rounding errors: an integer times a power of two. Every finite <see cref="double"/> is one, and so are their sums and
/// products. It judges code that rounds.
/// </summary>
public readonly struct ExactNumber : IComparable<ExactNumber>
{
    private readonly BigInteger _mantissa;
    private readonly int _exponent;

    private ExactNumber(BigInteger mantissa, int exponent)
    {
        _mantissa = mantissa;
        _exponent = exponent;
    }

    /// <summary>Gets the absolute value.</summary>
    public ExactNumber Abs() => new(BigInteger.Abs(_mantissa), _exponent);

    /// <inheritdoc />
    public int CompareTo(ExactNumber other) => (this - other)._mantissa.Sign;

    /// <summary>Gets the nearest <see cref="double"/>, for messages and for error bounds.</summary>
    public double ToDouble()
    {
        var bits = (int)BigInteger.Abs(_mantissa).GetBitLength();
        var shift = Math.Max(0, bits - 64);
        return Math.ScaleB((double)(_mantissa >> shift), _exponent + shift);
    }

    /// <inheritdoc />
    public override string ToString() => ToDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    public static implicit operator ExactNumber(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Only a finite number is exact.");
        }
        var bits = BitConverter.DoubleToInt64Bits(value);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var mantissa = bits & 0xFFFFFFFFFFFFF;
        mantissa = exponent == 0 ? mantissa : mantissa | (1L << 52);
        return new(bits < 0 ? -mantissa : mantissa, Math.Max(exponent, 1) - 1075);
    }

    public static ExactNumber operator +(ExactNumber left, ExactNumber right)
    {
        var exponent = Math.Min(left._exponent, right._exponent);
        return new((left._mantissa << (left._exponent - exponent)) + (right._mantissa << (right._exponent - exponent)), exponent);
    }

    public static ExactNumber operator -(ExactNumber value) => new(-value._mantissa, value._exponent);

    public static ExactNumber operator -(ExactNumber left, ExactNumber right) => left + -right;

    public static ExactNumber operator *(ExactNumber left, ExactNumber right) => new(left._mantissa * right._mantissa, left._exponent + right._exponent);

    public static bool operator <(ExactNumber left, ExactNumber right) => left.CompareTo(right) < 0;

    public static bool operator >(ExactNumber left, ExactNumber right) => left.CompareTo(right) > 0;

    public static bool operator <=(ExactNumber left, ExactNumber right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ExactNumber left, ExactNumber right) => left.CompareTo(right) >= 0;
}
