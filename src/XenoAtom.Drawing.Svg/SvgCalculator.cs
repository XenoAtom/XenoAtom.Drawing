// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>What a value of CSS counts.</summary>
internal enum SvgUnitKind : byte
{
    Number,

    /// <summary>In the unit of the picture.</summary>
    Length,

    /// <summary>In degrees.</summary>
    Angle,
}

/// <summary>Reads the functions of CSS that calculate: <c>calc</c>, <c>min</c>, <c>max</c> and <c>clamp</c>.</summary>
/// <param name="text">The text.</param>
/// <param name="style">The style with the size of the font.</param>
/// <param name="whole">What 100 % is, or <c>NaN</c> if there can be no percentage.</param>
/// <param name="kindOfWhole">What a percentage counts.</param>
internal ref struct SvgCalculator(ReadOnlySpan<char> text, SvgStyle style, double whole, SvgUnitKind kindOfWhole)
{
    /// <summary>How many parentheses can be in each other. Nobody writes that many.</summary>
    private const int MaxDepth = 32;

    // Functions that the reader does not know. The other names are no functions of a number
    private static readonly HashSet<string> s_unknown =
        ["abs", "acos", "asin", "atan", "atan2", "cos", "env", "exp", "hypot", "log", "mod", "pow", "progress", "rem", "round", "sign", "sin", "sqrt", "tan"];

    private ReadOnlySpan<char> _rest = text.Trim(SvgText.Spaces);

    /// <summary>Reads a whole text that is one function.</summary>
    /// <param name="kind">What the text has to count.</param>
    /// <param name="value">The result.</param>
    public bool TryRead(SvgUnitKind kind, out double value)
        => TryReadFunction(0, out value, out var actual) && actual == kind && _rest.IsEmpty && double.IsFinite(value);

    private bool TryReadFunction(int depth, out double value, out SvgUnitKind kind)
    {
        (value, kind) = (0, default);
        var start = _rest.IndexOf('(');
        if (start <= 0 || depth == MaxDepth)
        {
            return false;
        }
        var name = _rest[..start].ToString().ToLowerInvariant();
        _rest = _rest[(start + 1)..].TrimStart(SvgText.Spaces);
        var count = 0;
        var values = (First: 0.0, Second: 0.0, Third: 0.0);
        do
        {
            if (!TryReadSum(depth + 1, out var next, out var nextKind) || (count > 0 && nextKind != kind))
            {
                if (s_unknown.Contains(name))
                {
                    style.Omit($"the function '{name}'");
                }
                return false;
            }
            kind = nextKind;
            values = (name, count) switch
            {
                (_, 0) => (next, 0, 0),
                ("min", _) => (Math.Min(values.First, next), 0, 0),
                ("max", _) => (Math.Max(values.First, next), 0, 0),
                (_, 1) => (values.First, next, 0),
                _ => (values.First, values.Second, next),
            };
            count++;
        }
        while (TrySkip(','));
        value = name == "clamp" ? Math.Max(values.First, Math.Min(values.Second, values.Third)) : values.First;
        if (s_unknown.Contains(name))
        {
            style.Omit($"the function '{name}'");
            return false;
        }
        return TrySkip(')') && name switch { "calc" => count == 1, "min" or "max" => true, "clamp" => count == 3, _ => false };
    }

    private bool TryReadSum(int depth, out double value, out SvgUnitKind kind)
    {
        if (!TryReadProduct(depth, out value, out kind))
        {
            return false;
        }

        // The sign needs a space on both sides, or it belongs to a number
        while (_rest.TrimStart(SvgText.Spaces) is ['+' or '-', ' ' or '\t' or '\r' or '\n' or '\f', ..] next && next.Length < _rest.Length)
        {
            _rest = next[1..].TrimStart(SvgText.Spaces);
            if (!TryReadProduct(depth, out var other, out var otherKind) || otherKind != kind)
            {
                return false;
            }
            value += next[0] == '+' ? other : -other;
        }
        return true;
    }

    private bool TryReadProduct(int depth, out double value, out SvgUnitKind kind)
    {
        if (!TryReadValue(depth, out value, out kind))
        {
            return false;
        }
        while (true)
        {
            var isProduct = TrySkip('*');
            if (!isProduct && !TrySkip('/'))
            {
                return true;
            }
            if (!TryReadValue(depth, out var other, out var otherKind) || (otherKind != SvgUnitKind.Number && (!isProduct || kind != SvgUnitKind.Number)))
            {
                return false;
            }
            value = isProduct ? value * other : value / other;
            kind = otherKind == SvgUnitKind.Number ? kind : otherKind;
        }
    }

    private bool TryReadValue(int depth, out double value, out SvgUnitKind kind)
    {
        kind = SvgUnitKind.Number;
        if (TrySkip('('))
        {
            value = 0;
            return depth < MaxDepth && TryReadSum(depth + 1, out value, out kind) && TrySkip(')');
        }
        if (!SvgText.TryReadNumber(ref _rest, out value))
        {
            return TryReadFunction(depth, out value, out kind);
        }
        var length = _rest is ['%', ..] ? 1 : 0;
        while (length < _rest.Length && char.IsAsciiLetter(_rest[length]))
        {
            length++;
        }
        var unit = _rest[..length];
        _rest = _rest[length..];
        if (unit.IsEmpty)
        {
            return true;
        }
        if (SvgText.TryGetDegrees(unit, out var degrees))
        {
            (value, kind) = (value * degrees, SvgUnitKind.Angle);
            return true;
        }
        kind = unit is "%" ? kindOfWhole : SvgUnitKind.Length;
        return SvgText.TryApplyUnit(unit, style, whole, ref value);
    }

    private bool TrySkip(char letter)
    {
        var next = _rest.TrimStart(SvgText.Spaces);
        if (next.IsEmpty || next[0] != letter)
        {
            return false;
        }

        // The spaces before another letter stay, and those after a parenthesis: a sign needs one
        _rest = letter == ')' ? next[1..] : next[1..].TrimStart(SvgText.Spaces);
        return true;
    }
}
