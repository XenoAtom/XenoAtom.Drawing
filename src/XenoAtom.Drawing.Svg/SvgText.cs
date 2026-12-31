// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;

namespace XenoAtom.Drawing.Svg;

/// <summary>Reads a value of an attribute. The text of the style gives the units.</summary>
internal delegate bool SvgParser<T>(string text, SvgStyle style, out T value);

/// <summary>Reads the values of attributes: numbers, lengths, transforms and colors. Each number is finite.</summary>
internal static class SvgText
{
    public const string Spaces = " \t\r\n\f";

    /// <summary>Splits a text at its spaces, but not at those in parentheses.</summary>
    public static string[] Split(string text) => SplitOutside(text, ' ', '\t', '\r', '\n', '\f');

    /// <summary>Splits a text at its spaces and commas, but not at those in parentheses.</summary>
    public static string[] SplitList(string text) => SplitOutside(text, ' ', ',', '\t', '\r', '\n', '\f');

    private static string[] SplitOutside(string text, params char[] letters)
    {
        if (!text.Contains('('))
        {
            return text.Split(letters, StringSplitOptions.RemoveEmptyEntries);
        }
        var parts = new List<string>();
        var rest = text.AsSpan();
        for (var next = 0; next >= 0; rest = rest[(next + 1)..])
        {
            next = IndexOfOutside(rest, letters);
            var part = next < 0 ? rest : rest[..next];
            if (!part.IsEmpty)
            {
                parts.Add(part.ToString());
            }
        }
        return [.. parts];
    }

    /// <summary>
    /// Finds a letter of CSS that means something: not one in a text between quotes, in parentheses, or after a <c>\</c>. A text without an end is none, as it ends with its line.
    /// </summary>
    /// <returns>The place of the first one, or -1.</returns>
    public static int IndexOfOutside(ReadOnlySpan<char> text, params ReadOnlySpan<char> letters)
    {
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var letter = text[i];
            if (depth == 0 && letters.Contains(letter))
            {
                return i;
            }
            switch (letter)
            {
                case '\\':
                    i++;
                    break;
                case '"' or '\'':
                    i += GetQuotedLength(text[i..]) - 1;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth = Math.Max(0, depth - 1);
                    break;
            }
        }
        return -1;
    }

    /// <summary>Gets the length of a text with its quotes. One without an end goes on to the end of its line.</summary>
    /// <param name="text">What starts with a quote.</param>
    public static int GetQuotedLength(ReadOnlySpan<char> text)
    {
        for (var i = 1; i < text.Length; i++)
        {
            if (text[i] == text[0])
            {
                return i + 1;
            }
            if (text[i] is '\n' or '\r' or '\f')
            {
                return i;
            }
            i += text[i] == '\\' ? 1 : 0;
        }
        return text.Length;
    }

    /// <summary>Gets a value as CSS compares it: a single word is in small letters. Others can have names in them, so they stay as they are.</summary>
    public static string GetValue(ReadOnlySpan<char> text)
    {
        text = text.Trim(Spaces);
        foreach (var letter in text)
        {
            if (!char.IsAsciiLetter(letter) && letter != '-')
            {
                return text.ToString();
            }
        }
        return text.ContainsAnyInRange('A', 'Z') ? text.ToString().ToLowerInvariant() : text.ToString();
    }

    /// <summary>Reads a number at the start of a text, and removes it from there.</summary>
    public static bool TryReadNumber(ref ReadOnlySpan<char> text, out double value)
    {
        value = 0;
        var i = text is ['+' or '-', ..] ? 1 : 0;
        var digits = CountDigits(text[i..]);
        i += digits;
        if (i < text.Length && text[i] == '.' && (digits > 0 || CountDigits(text[(i + 1)..]) > 0))
        {
            i += 1 + CountDigits(text[(i + 1)..]);
        }
        else if (digits == 0)
        {
            return false;
        }
        if (i < text.Length && text[i] is 'e' or 'E')
        {
            var exponent = i + 1 < text.Length && text[i + 1] is '+' or '-' ? i + 2 : i + 1;
            var count = CountDigits(text[Math.Min(exponent, text.Length)..]);
            i = count > 0 ? exponent + count : i; // Without digits, it is the start of a unit
        }
        if (!double.TryParse(text[..i], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value))
        {
            return false;
        }
        text = text[i..];
        return true;

        static int CountDigits(ReadOnlySpan<char> text)
        {
            var count = text.IndexOfAnyExceptInRange('0', '9');
            return count < 0 ? text.Length : count;
        }
    }

    /// <summary>Reads the numbers before the first thing that is none.</summary>
    /// <param name="text">The text.</param>
    /// <param name="isWhole">Whether there is nothing else in the text.</param>
    public static double[] ParseNumbers(ReadOnlySpan<char> text, out bool isWhole)
    {
        var numbers = new List<double>();
        text = text.TrimStart(Spaces + ",");
        while (TryReadNumber(ref text, out var number))
        {
            numbers.Add(number);
            text = text.TrimStart(Spaces + ",");
        }
        isWhole = text.IsEmpty;
        return [.. numbers];
    }

    public static bool TryParseNumber(ReadOnlySpan<char> text, out double value)
    {
        text = text.Trim(Spaces);
        return TryReadNumber(ref text, out value) && text.IsEmpty;
    }

    /// <summary>Reads a number of CSS, which can be calculated.</summary>
    public static bool TryParseNumber(string text, SvgStyle style, out double value)
        => TryParseNumber(text, out value) || (text.Contains('(') && new SvgCalculator(text, style, double.NaN, SvgUnitKind.Number).TryRead(SvgUnitKind.Number, out value));

    /// <summary>Reads an opacity or an offset: a number from 0 to 1, or its percentage.</summary>
    public static bool TryParseShare(string text, SvgStyle style, out double value)
    {
        var number = text.AsSpan().TrimEnd(Spaces);
        var isPercentage = number.EndsWith('%');
        var isNumber = TryParseNumber(isPercentage ? number[..^1] : number, out value) || (text.Contains('(') && new SvgCalculator(text, style, 1, SvgUnitKind.Number).TryRead(SvgUnitKind.Number, out value));
        value = Math.Clamp(isPercentage ? value / 100 : value, 0, 1);
        return isNumber;
    }

    /// <summary>Reads a length in the unit of the picture.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style with the size of the font.</param>
    /// <param name="whole">What 100 % is, or <c>NaN</c> if there can be no percentage.</param>
    /// <param name="value">The length.</param>
    public static bool TryParseLength(string text, SvgStyle style, double whole, out double value)
    {
        var rest = text.AsSpan().Trim(Spaces);
        if (!TryReadNumber(ref rest, out value))
        {
            return rest.Contains('(') && new SvgCalculator(rest, style, whole, SvgUnitKind.Length).TryRead(SvgUnitKind.Length, out value);
        }
        return rest.IsEmpty || TryApplyUnit(rest, style, whole, ref value);
    }

    /// <summary>Turns a length into the unit of the picture.</summary>
    /// <param name="text">The unit of the length.</param>
    /// <param name="style">The style with the size of the font.</param>
    /// <param name="whole">What 100 % is, or <c>NaN</c> if there can be no percentage.</param>
    /// <param name="value">The length.</param>
    public static bool TryApplyUnit(ReadOnlySpan<char> text, SvgStyle style, double whole, ref double value)
    {
        Span<char> unit = stackalloc char[8];
        var length = text.ToLowerInvariant(unit);
        switch (length < 0 ? default : unit[..length])
        {
            case "px":
                return true;
            case "%":
                value *= whole / 100;
                break;
            case "em":
                value *= style.FontSize;
                break;
            case "rem":
                value *= style.RootFontSize;
                break;
            case "ex":
                value *= style.FontSize / 2; // What CSS allows for a font without this height
                break;
            case "in":
                value *= 96;
                break;
            case "cm":
                value *= 96 / 2.54;
                break;
            case "mm":
                value *= 96 / 25.4;
                break;
            case "q":
                value *= 96 / 101.6;
                break;
            case "pt":
                value *= 96 / 72.0;
                break;
            case "pc":
                value *= 16;
                break;
            case "ch" or "ic" or "cap" or "lh" or "rlh" or "vw" or "vh" or "vi" or "vb" or "vmin" or "vmax":
                style.Omit($"the unit '{text}'");
                return false;
            default:
                return false;
        }
        return double.IsFinite(value);
    }

    /// <summary>Reads a link to another element, and what comes after it.</summary>
    public static bool TryParseLink(string text, out string id, out string rest)
    {
        (id, rest) = ("", "");
        var link = text.AsSpan().TrimStart(Spaces);
        if (!TryReadFunction(ref link, out var name, out var target) || !name.Equals("url", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        target = target.Trim(Spaces);
        target = target is ['"' or '\'', ..] && target[^1] == target[0] && target.Length > 1 ? target[1..^1].Trim(Spaces) : target;
        if (target is not ['#', ..] || target.IndexOfAny('"', '\'') >= 0)
        {
            return false;
        }
        (id, rest) = (target[1..].ToString(), link.Trim(Spaces).ToString());
        return true;
    }

    /// <summary>Reads a name with its values in parentheses at the start of a text, and removes it from there. Other parentheses can be in it.</summary>
    public static bool TryReadFunction(ref ReadOnlySpan<char> text, out ReadOnlySpan<char> name, out ReadOnlySpan<char> values)
    {
        name = values = default;
        var start = text.IndexOf('(');
        if (start <= 0)
        {
            return false;
        }
        name = text[..start].TrimEnd(Spaces);
        foreach (var letter in name)
        {
            if (!char.IsAsciiLetterOrDigit(letter) && letter != '-')
            {
                return false;
            }
        }

        var depth = 0;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] is '"' or '\'')
            {
                i += GetQuotedLength(text[i..]) - 1;
                continue;
            }
            depth += text[i] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth == 0)
            {
                values = text[(start + 1)..i];
                text = text[(i + 1)..];
                return true;
            }
        }
        return false;
    }

    /// <summary>Reads the transform of an attribute, whose numbers have no units.</summary>
    public static bool TryParseTransform(string text, out Matrix3x2F64 matrix)
    {
        matrix = Matrix3x2F64.Identity;
        var rest = text.AsSpan().Trim(Spaces);
        if (rest is "none")
        {
            return true;
        }
        for (; !rest.IsEmpty; rest = rest.TrimStart(Spaces + ","))
        {
            if (!TryReadFunction(ref rest, out var name, out var values))
            {
                return false;
            }
            var numbers = ParseNumbers(values, out var isWhole);
            Matrix3x2F64? step = (name.ToString(), numbers) switch
            {
                ("matrix", [var a, var b, var c, var d, var e, var f]) => new(a, b, c, d, e, f),
                ("translate", [var x]) => Matrix3x2F64.CreateTranslation(x, 0),
                ("translate", [var x, var y]) => Matrix3x2F64.CreateTranslation(x, y),
                ("scale", [var x]) => Matrix3x2F64.CreateScale(x),
                ("scale", [var x, var y]) => Matrix3x2F64.CreateScale(x, y),
                ("rotate", [var angle]) => Matrix3x2F64.CreateRotation(double.DegreesToRadians(angle)),
                ("rotate", [var angle, var x, var y]) => Matrix3x2F64.CreateRotation(double.DegreesToRadians(angle), new(x, y)),
                ("skewX", [var angle]) => Matrix3x2F64.CreateSkew(double.DegreesToRadians(angle), 0),
                ("skewY", [var angle]) => Matrix3x2F64.CreateSkew(0, double.DegreesToRadians(angle)),
                _ => null,
            };
            if (step is null || !isWhole)
            {
                return false;
            }
            matrix = step.Value * matrix;
        }
        return matrix.IsFinite;
    }

    /// <summary>Reads the transform of a style, whose lengths and angles have units.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">The style with the size of the font.</param>
    /// <param name="box">What 100 % is.</param>
    /// <param name="matrix">The transform.</param>
    public static bool TryParseTransform(string text, SvgStyle style, SizeF64 box, out Matrix3x2F64 matrix)
    {
        matrix = Matrix3x2F64.Identity;
        var rest = text.AsSpan().Trim(Spaces);
        if (rest is "none")
        {
            return true;
        }
        var arguments = new List<string>();
        for (; !rest.IsEmpty; rest = rest.TrimStart(Spaces))
        {
            if (!TryReadFunction(ref rest, out var function, out var values))
            {
                return false;
            }
            var name = function.ToString().ToLowerInvariant();
            arguments.Clear();
            for (var next = 0; next >= 0; values = values[(next + 1)..])
            {
                next = IndexOfOutside(values, ',');
                arguments.Add((next < 0 ? values : values[..next]).Trim(Spaces).ToString());
            }
            Matrix3x2F64? step = (name, arguments.Count) switch
            {
                ("translate", 1) or ("translatex", 1) when IsLength(0, box.Width, out var x) => Matrix3x2F64.CreateTranslation(x, 0),
                ("translate", 2) or ("translate3d", 3) when IsLength(0, box.Width, out var x) && IsLength(1, box.Height, out var y) => Matrix3x2F64.CreateTranslation(x, y),
                ("translatey", 1) when IsLength(0, box.Height, out var y) => Matrix3x2F64.CreateTranslation(0, y),
                ("scale", 1) when IsFactor(0, out var x) => Matrix3x2F64.CreateScale(x),
                ("scale", 2) or ("scale3d", 3) when IsFactor(0, out var x) && IsFactor(1, out var y) => Matrix3x2F64.CreateScale(x, y),
                ("scalex", 1) when IsFactor(0, out var x) => Matrix3x2F64.CreateScale(x, 1),
                ("scaley", 1) when IsFactor(0, out var y) => Matrix3x2F64.CreateScale(1, y),
                ("translatez" or "scalez", 1) => Matrix3x2F64.Identity, // Nothing is in front of the picture
                ("rotate" or "rotatez", 1) when IsAngle(0, out var angle) => Matrix3x2F64.CreateRotation(angle),
                ("skew" or "skewx", 1) when IsAngle(0, out var x) => Matrix3x2F64.CreateSkew(x, 0),
                ("skew", 2) when IsAngle(0, out var x) && IsAngle(1, out var y) => new(1, Math.Tan(y), Math.Tan(x), 1, 0, 0),
                ("skewy", 1) when IsAngle(0, out var y) => Matrix3x2F64.CreateSkew(0, y),
                ("matrix", 6) when IsFactor(0, out var a) && IsFactor(1, out var b) && IsFactor(2, out var c) && IsFactor(3, out var d) && IsFactor(4, out var e) && IsFactor(5, out var f) => new(a, b, c, d, e, f),
                _ => null,
            };
            if (step is null)
            {
                if (name is "rotate3d" or "rotatex" or "rotatey" or "matrix3d" or "perspective")
                {
                    style.Omit($"the transform '{function}'");
                }
                return false;
            }
            matrix = step.Value * matrix;
        }
        return matrix.IsFinite;

        // Only 0 needs no unit
        bool IsLength(int index, double whole, out double value) => TryParseLength(arguments[index], style, whole, out value) && (value == 0 || !TryParseNumber(arguments[index], out _));

        bool IsFactor(int index, out double value)
        {
            var isPercentage = arguments[index].EndsWith('%');
            var isNumber = isPercentage ? TryParseNumber(arguments[index].AsSpan(0, arguments[index].Length - 1), out value) : TryParseNumber(arguments[index], style, out value);
            value = isPercentage ? value / 100 : value;
            return isNumber;
        }

        bool IsAngle(int index, out double radians)
        {
            var isAngle = TryParseAngle(arguments[index], allowsNumber: false, out var degrees)
                || (arguments[index].Contains('(') && new SvgCalculator(arguments[index], style, double.NaN, default).TryRead(SvgUnitKind.Angle, out degrees));
            radians = double.DegreesToRadians(degrees);
            return isAngle;
        }
    }

    /// <summary>Reads a color of CSS, with <c>rgb</c>, <c>hsl</c> and <c>currentColor</c>.</summary>
    public static bool TryParseColor(string text, SvgStyle style, out Color color)
    {
        color = default;
        var rest = text.AsSpan().Trim(Spaces);
        if (rest.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
        {
            color = style.CurrentColor;
            return true;
        }
        if (!rest.Contains('('))
        {
            var isKnown = ColorRgba8.TryParse(rest, out var bytes);
            color = bytes;
            return isKnown;
        }
        if (!TryReadFunction(ref rest, out var name, out var values) || !rest.IsEmpty)
        {
            return false;
        }

        var isRgb = name.Equals("rgb", StringComparison.OrdinalIgnoreCase) || name.Equals("rgba", StringComparison.OrdinalIgnoreCase);
        if (!isRgb && !name.Equals("hsl", StringComparison.OrdinalIgnoreCase) && !name.Equals("hsla", StringComparison.OrdinalIgnoreCase))
        {
            style.Omit($"a color as '{name}'");
            return false;
        }
        Span<double> numbers = stackalloc double[4];
        Span<bool> isPercentage = stackalloc bool[4];
        var hasCommas = values.Contains(','); // The older way to write it, in which the parts have to be of one kind
        var slash = values.IndexOf('/');
        if (hasCommas && slash >= 0)
        {
            return false;
        }
        var count = 0;
        foreach (var range in values.SplitAny(",/ \t\r\n\f"))
        {
            var part = values[range];
            if (slash >= 0 && range.Start.Value == slash + 1 && count != 3)
            {
                return false;
            }
            if (part.IsEmpty)
            {
                continue;
            }
            if (count == 4)
            {
                return false;
            }
            isPercentage[count] = part.EndsWith('%');
            if (!(part is "none" && !hasCommas) && !(count == 0 && !isRgb && TryParseAngle(part.ToString(), allowsNumber: true, out numbers[0]))
                && !TryParseNumber(isPercentage[count] ? part[..^1] : part, out numbers[count]))
            {
                return false;
            }
            count++;
        }
        if (count < 3 || (!hasCommas && count == 4 != slash >= 0))
        {
            return false; // Without commas, the alpha comes after a slash
        }

        var alpha = (float)Math.Clamp(count == 3 ? 1 : isPercentage[3] ? numbers[3] / 100 : numbers[3], 0, 1);
        if (isRgb && (!hasCommas || (isPercentage[0] == isPercentage[1] && isPercentage[0] == isPercentage[2])))
        {
            // Browsers round to whole bytes
            color = Color.FromSrgb(ToByte(numbers[0], isPercentage[0]), ToByte(numbers[1], isPercentage[1]), ToByte(numbers[2], isPercentage[2])).WithAlpha(alpha);
            return true;
        }
        if (!isRgb && !isPercentage[0] && (!hasCommas || (isPercentage[1] && isPercentage[2])))
        {
            color = Color.FromHsl(numbers[0] % 360, Math.Clamp(numbers[1] / 100, 0, 1), Math.Clamp(numbers[2] / 100, 0, 1), alpha);
            return true;
        }
        return false;
    }

    /// <summary>Reads an angle in degrees. Without a unit, it has to be allowed.</summary>
    public static bool TryParseAngle(string text, bool allowsNumber, out double degrees)
    {
        var rest = text.AsSpan().Trim(Spaces);
        if (!TryReadNumber(ref rest, out degrees))
        {
            return false;
        }
        if (rest.IsEmpty)
        {
            return allowsNumber || degrees == 0;
        }
        var isAngle = TryGetDegrees(rest, out var unit);
        degrees *= unit;
        return isAngle && double.IsFinite(degrees);
    }

    /// <summary>Gets how many degrees the unit of an angle has.</summary>
    public static bool TryGetDegrees(ReadOnlySpan<char> unit, out double degrees)
    {
        degrees = unit switch { "deg" => 1, "grad" => 0.9, "rad" => 180 / Math.PI, "turn" => 360, _ => 0 };
        return degrees != 0;
    }

    private static byte ToByte(double value, bool isPercentage) => (byte)Math.Clamp(Math.Round(isPercentage ? value * 2.55 : value, MidpointRounding.AwayFromZero), 0, 255);
}
