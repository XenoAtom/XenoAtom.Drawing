// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Reads the path data of SVG 2, the text of the attribute <c>d</c>, into a builder.</summary>
/// <remarks>
/// It stops at the first error. What is complete before it is in the builder, which is what SVG draws. All points in the builder are finite.
/// </remarks>
internal ref struct SvgPathReader(ReadOnlySpan<char> text, PathBuilder builder)
{
    private readonly ReadOnlySpan<char> _text = text;
    private readonly PathBuilder _builder = builder;
    private bool _isRelative;
    private PointF64 _start;
    private PointF64 _current;

    // The last control point, and what had it: `c` after a cubic curve, `q` after a quadratic one. Only the same kind goes on smoothly.
    private PointF64 _control;
    private char _curve;

    /// <summary>Gets a list for the verbs inside of an arc, where one of its curves goes on with the next one, or <c>null</c>. The text has no point there.</summary>
    public List<int>? InnerVerbs { get; init; }

    /// <summary>Gets where the reader is. After an error, this is the character that cannot be there, or the number that is too large.</summary>
    public int Position { get; private set; }

    /// <summary>Gets what should be at <see cref="Position"/>, after an error.</summary>
    public string? Expected { get; private set; }

    private readonly bool IsAtEnd
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Position >= _text.Length;
    }

    /// <summary>Reads everything.</summary>
    /// <returns><c>false</c> if there is an error.</returns>
    public bool TryRead()
    {
        SkipSpaces();
        if (!IsAtEnd && _text[Position] is not ('M' or 'm'))
        {
            return Fail("`M` or `m`, because each path starts with a move");
        }
        while (!IsAtEnd)
        {
            if (!TryReadCommand())
            {
                return false;
            }
            SkipSpaces();
        }
        return true;
    }

    /// <summary>Gets a text for the exception.</summary>
    public readonly string GetErrorMessage()
    {
        const int maxLength = 16;
        var rest = _text[Position..];
        var found = rest.IsEmpty ? "the text ends" : rest.Length <= maxLength ? $"there is `{rest}`" : $"there is `{rest[..maxLength]}...`";
        return string.Create(CultureInfo.InvariantCulture, $"The SVG path has an error at index {Position}. Expected {Expected}, but {found}.");
    }

    private bool TryReadCommand()
    {
        var letter = _text[Position];
        var command = (char)(letter | 0x20);
        if (command is not ('m' or 'z' or 'l' or 'h' or 'v' or 'c' or 's' or 'q' or 't' or 'a'))
        {
            return Fail("a command, one of the letters `MZLHVCSQTA`");
        }
        _isRelative = letter == command;
        Position++;
        if (command == 'z')
        {
            _builder.Close();
            _current = _start;
            _curve = default;
            return true;
        }

        SkipSpaces();
        do
        {
            if (!TryReadSegment(command))
            {
                return false;
            }
            if (command == 'm')
            {
                // More points after the first one are lines.
                command = 'l';
            }
        }
        while (HasNextSegment());
        return true;
    }

    // Reads the numbers of a command once, and adds what they draw.
    private bool TryReadSegment(char command)
    {
        PointF64 control, control2, end;
        var curve = default(char);
        switch (command)
        {
            case 'm':
                if (!TryReadPoint(out end))
                {
                    return false;
                }
                _builder.MoveTo(end);
                _start = end;
                break;

            case 'l':
                if (!TryReadPoint(out end))
                {
                    return false;
                }
                _builder.LineTo(end);
                break;

            case 'h':
                if (!TryReadCoordinate(_current.X, out var x))
                {
                    return false;
                }
                end = new(x, _current.Y);
                _builder.LineTo(end);
                break;

            case 'v':
                if (!TryReadCoordinate(_current.Y, out var y))
                {
                    return false;
                }
                end = new(_current.X, y);
                _builder.LineTo(end);
                break;

            case 'c' or 's':
                if (command == 's' ? !TryReflectControl('c', out control) : !(TryReadPoint(out control) && SkipSeparator()))
                {
                    return false;
                }
                if (!(TryReadPoint(out control2) && SkipSeparator() && TryReadPoint(out end)))
                {
                    return false;
                }
                _builder.CubicTo(control, control2, end);
                _control = control2;
                curve = 'c';
                break;

            case 'q' or 't':
                if (command == 't' ? !TryReflectControl('q', out control) : !(TryReadPoint(out control) && SkipSeparator()))
                {
                    return false;
                }
                if (!TryReadPoint(out end))
                {
                    return false;
                }
                _builder.QuadraticTo(control, end);
                _control = control;
                curve = 'q';
                break;

            default:
                if (!TryReadArc(out end))
                {
                    return false;
                }
                break;
        }
        _current = end;
        _curve = curve;
        return true;
    }

    private bool TryReadArc(out PointF64 end)
    {
        end = default;
        var position = Position;
        if (!(TryReadNumber(out var radiusX) && SkipSeparator() && TryReadNumber(out var radiusY) && SkipSeparator() && TryReadNumber(out var degrees) && SkipSeparator()
            && TryReadFlag(out var isLargeArc) && SkipSeparator() && TryReadFlag(out var isClockwise) && SkipSeparator() && TryReadPoint(out end)))
        {
            return false;
        }

        var rotation = Math.IEEERemainder(degrees, 360) * (Math.PI / 180);
        if (Arc.TryCreate(_current, new(radiusX, radiusY), rotation, isLargeArc, isClockwise, end, out var arc))
        {
            // Not directly into the builder, because the points can be infinite although all numbers are finite.
            Span<PointF64> points = stackalloc PointF64[Arc.MaxCurveCount * 3];
            points = points[..(arc.CurveCount * 3)];
            arc.GetCurves(points);
            foreach (var point in points)
            {
                if (!point.IsFinite)
                {
                    return FailTooLarge(position);
                }
            }
            for (var i = 0; i < points.Length; i += 3)
            {
                _builder.CubicTo(points[i], points[i + 1], points[i + 2]);
                if (i + 3 < points.Length)
                {
                    InnerVerbs?.Add(_builder.Verbs.Length - 1);
                }
            }
        }
        else if (end != _current)
        {
            _builder.LineTo(end);
        }
        return true;
    }

    // S and T start in the direction in which a curve of their own kind ended.
    private bool TryReflectControl(char curve, out PointF64 control)
    {
        control = _curve == curve ? _current + (_current - _control) : _current;
        return control.IsFinite || FailTooLarge(Position);
    }

    // The numbers of a command can follow again without its letter.
    private bool HasNextSegment()
    {
        SkipSpaces();
        if (IsAtEnd)
        {
            return false;
        }
        if (_text[Position] == ',')
        {
            // Now a number has to follow. If it does not, the next segment finds the error.
            Position++;
            SkipSpaces();
            return true;
        }
        return _text[Position] is '+' or '-' or '.' or (>= '0' and <= '9');
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryReadPoint(out PointF64 point)
    {
        point = default;
        if (!(TryReadCoordinate(_current.X, out var x) && SkipSeparator() && TryReadCoordinate(_current.Y, out var y)))
        {
            return false;
        }
        point = new(x, y);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryReadCoordinate(double current, out double value)
    {
        var position = Position;
        if (!TryReadNumber(out value))
        {
            return false;
        }
        if (_isRelative)
        {
            value += current;
            return double.IsFinite(value) || FailTooLarge(position);
        }
        return true;
    }

    // A flag is one character. What follows can be the next number, without anything between them.
    private bool TryReadFlag(out bool value)
    {
        value = false;
        if (IsAtEnd || _text[Position] is not ('0' or '1'))
        {
            return Fail("a flag, `0` or `1`");
        }
        value = _text[Position++] == '1';
        return true;
    }

    private bool TryReadNumber(out double value)
    {
        var text = _text;
        var start = Position;
        var i = start;
        value = 0;
        var isNegative = false;
        if ((uint)i < (uint)text.Length && text[i] is '+' or '-')
        {
            isNegative = text[i] == '-';
            i++;
        }

        // More than 19 digits overflow, but then the mantissa is not used.
        ulong mantissa = 0;
        var digits = ReadDigits(text, ref i, ref mantissa);
        var exponent = 0;
        if ((uint)i < (uint)text.Length && text[i] == '.')
        {
            i++;
            var decimals = ReadDigits(text, ref i, ref mantissa);
            if (decimals == 0)
            {
                Position = i;
                return Fail("a digit after the decimal point");
            }
            digits += decimals;
            exponent = -decimals;
        }
        if (digits == 0)
        {
            Position = i;
            return Fail(i == start ? "a number" : "a digit after the sign");
        }

        // An `e` without digits does not belong to the number.
        if ((uint)i < (uint)text.Length && (text[i] | 0x20) == 'e')
        {
            var next = i + 1;
            var isNegativeExponent = false;
            if ((uint)next < (uint)text.Length && text[next] is '+' or '-')
            {
                isNegativeExponent = text[next] == '-';
                next++;
            }
            ulong size = 0;
            var exponentDigits = ReadDigits(text, ref next, ref size);
            if (exponentDigits > 0)
            {
                i = next;
                const int unknown = 1 << 20;
                var change = exponentDigits <= 4 ? (int)size : unknown;
                exponent += isNegativeExponent ? -change : change;
            }
        }

        // Both the mantissa and the power of 10 are exact here, so there is only one rounding, and the result is the nearest number.
        var powers = PowersOf10;
        if (digits <= 19 && mantissa <= 1UL << 53 && Math.Abs(exponent) < powers.Length)
        {
            value = exponent < 0 ? mantissa / powers[-exponent] : mantissa * powers[exponent];
            value = isNegative ? -value : value;
        }
        else
        {
            value = double.Parse(text[start..i], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
            if (!double.IsFinite(value))
            {
                return FailTooLarge(start);
            }
        }
        Position = i;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadDigits(ReadOnlySpan<char> text, ref int position, ref ulong value)
    {
        var i = position;
        while ((uint)i < (uint)text.Length && (uint)(text[i] - '0') <= 9)
        {
            value = value * 10 + (uint)(text[i] - '0');
            i++;
        }
        var count = i - position;
        position = i;
        return count;
    }

    // Spaces, and at most one comma between them. It always returns true, so that it fits between two numbers.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool SkipSeparator()
    {
        SkipSpaces();
        if (!IsAtEnd && _text[Position] == ',')
        {
            Position++;
            SkipSpaces();
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void SkipSpaces()
    {
        // Most calls find none, because all places between two numbers ask.
        if ((uint)Position < (uint)_text.Length && _text[Position] <= ' ')
        {
            SkipManySpaces();
        }
    }

    private void SkipManySpaces()
    {
        var i = Position;
        while ((uint)i < (uint)_text.Length && _text[i] is ' ' or '\t' or '\n' or '\f' or '\r')
        {
            i++;
        }
        Position = i;
    }

    private bool FailTooLarge(int position)
    {
        Position = position;
        return Fail("a number that is not too large");
    }

    private bool Fail(string expected)
    {
        Expected = expected;
        return false;
    }

    private static ReadOnlySpan<double> PowersOf10
        => [1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22];
}
