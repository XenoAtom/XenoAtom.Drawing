using System.Globalization;
using System.Text.RegularExpressions;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>Reads a value of an attribute. The text of the style gives the units.</summary>
internal delegate bool SvgParser<T>(string text, SvgStyle style, out T value);

/// <summary>Reads the values of attributes: numbers, lengths, transforms and colors.</summary>
internal static partial class SvgText
{
    [GeneratedRegex(@"\G[\s,]*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)")]
    private static partial Regex NumberInList { get; }

    [GeneratedRegex(@"^\s*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)([a-zA-Z]*|%)\s*$")]
    private static partial Regex NumberWithUnit { get; }

    [GeneratedRegex(@"\G[\s,]*([a-zA-Z]+)\s*\(([^)]*)\)")]
    private static partial Regex Function { get; }

    [GeneratedRegex(@"^\s*url\(\s*[""']?\s*#([^""')]*?)\s*[""']?\s*\)\s*(.*?)\s*$")]
    private static partial Regex Link { get; }

    /// <summary>Reads the numbers before the first thing that is none.</summary>
    /// <param name="text">The text.</param>
    /// <param name="isWhole">Whether there is nothing else in the text.</param>
    public static double[] ParseNumbers(string text, out bool isWhole)
    {
        var numbers = new List<double>();
        var end = 0;
        for (var match = NumberInList.Match(text); match.Success; match = match.NextMatch())
        {
            numbers.Add(double.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
            end = match.Index + match.Length;
        }
        isWhole = string.IsNullOrWhiteSpace(text[end..]);
        return [.. numbers];
    }

    public static bool TryParseNumber(string text, SvgStyle style, out double value)
    {
        var match = NumberWithUnit.Match(text);
        value = match.Success ? double.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : 0;
        return match.Success && match.Groups[2].Length == 0;
    }

    /// <summary>Reads an opacity or an offset: a number from 0 to 1, or its percentage.</summary>
    public static bool TryParseShare(string text, SvgStyle style, out double value)
    {
        var isPercentage = text.TrimEnd().EndsWith('%');
        var isNumber = TryParseNumber(isPercentage ? text.TrimEnd()[..^1] : text, style, out value);
        value = Math.Clamp(isPercentage ? value / 100 : value, 0, 1);
        return isNumber;
    }

    /// <summary>Reads a length in the unit of the picture.</summary>
    /// <param name="text">The text.</param>
    /// <param name="fontSize">The size of the font.</param>
    /// <param name="whole">What 100 % is.</param>
    /// <param name="value">The length.</param>
    public static bool TryParseLength(string text, double fontSize, double whole, out double value)
    {
        value = 0;
        var match = NumberWithUnit.Match(text);
        if (!match.Success)
        {
            return false;
        }

        var unit = match.Groups[2].Value.ToLowerInvariant() switch
        {
            "" or "px" => 1,
            "%" => whole / 100,
            "em" => fontSize,
            "ex" => fontSize / 2, // What CSS allows for a font without this height
            "in" => 96,
            "cm" => 96 / 2.54,
            "mm" => 96 / 25.4,
            "pt" => 96 / 72.0,
            "pc" => 16,
            "q" or "rem" or "ch" or "ic" or "cap" or "lh" or "rlh" or "vw" or "vh" or "vi" or "vb" or "vmin" or "vmax" => throw new SvgNotSupportedException("units that resvg does not know"),
            _ => double.NaN,
        };
        value = double.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) * unit;
        return double.IsFinite(value);
    }

    /// <summary>Reads a link to another element, and what comes after it.</summary>
    public static bool TryParseLink(string text, out string id, out string rest)
    {
        var match = Link.Match(text);
        (id, rest) = (match.Groups[1].Value, match.Groups[2].Value);
        return match.Success;
    }

    public static bool TryParseTransform(string text, SvgStyle style, out Matrix3x2F64 matrix)
    {
        matrix = Matrix3x2F64.Identity;
        var end = 0;
        if (text.Trim() == "none")
        {
            return true;
        }
        for (var match = Function.Match(text); match.Success; match = match.NextMatch())
        {
            var numbers = ParseNumbers(match.Groups[2].Value, out var isWhole);
            Matrix3x2F64? step = (match.Groups[1].Value, numbers) switch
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
                return match.Groups[2].Value.Any(char.IsAsciiLetter) ? throw new SvgNotSupportedException("a transform with units") : false;
            }
            matrix = step.Value * matrix;
            end = match.Index + match.Length;
        }
        return string.IsNullOrWhiteSpace(text[end..]);
    }

    /// <summary>Reads a color of CSS, with <c>rgb</c>, <c>hsl</c> and <c>currentColor</c>.</summary>
    public static bool TryParseColor(string text, SvgStyle style, out Color color)
    {
        text = text.Trim();
        if (text.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
        {
            color = style.CurrentColor;
            return true;
        }
        if (text[..Math.Max(0, text.IndexOf('('))].ToLowerInvariant() is "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color" or "color-mix" or "light-dark" or "var")
        {
            throw new SvgNotSupportedException("a function for colors");
        }
        var match = Function.Match(text);
        if (!match.Success || match.Length != text.Length)
        {
            var isKnown = ColorRgba8.TryParse(text, out var bytes);
            color = bytes;
            return isKnown;
        }

        color = default;
        var parts = match.Groups[2].Value.Split([',', '/', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var isPercentage = Array.ConvertAll(parts, part => part.EndsWith('%'));
        var numbers = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!TryParseNumber(parts[i].TrimEnd('%'), style, out numbers[i]))
            {
                return false;
            }
        }
        if (parts.Length is not (3 or 4))
        {
            return false;
        }

        var alpha = (float)Math.Clamp(parts.Length == 3 ? 1 : isPercentage[3] ? numbers[3] / 100 : numbers[3], 0, 1);
        switch (match.Groups[1].Value.ToLowerInvariant())
        {
            case "rgb" or "rgba" when isPercentage[0] == isPercentage[1] && isPercentage[0] == isPercentage[2]:
                // Browsers round to whole bytes
                var scale = isPercentage[0] ? 2.55 : 1;
                color = Color.FromSrgb(ToByte(numbers[0] * scale), ToByte(numbers[1] * scale), ToByte(numbers[2] * scale)).WithAlpha(alpha);
                return true;
            case "hsl" or "hsla" when isPercentage[1] && isPercentage[2]:
                color = Color.FromHsl((float)numbers[0], (float)Math.Clamp(numbers[1] / 100, 0, 1), (float)Math.Clamp(numbers[2] / 100, 0, 1), alpha);
                return true;
            default:
                return false;
        }
    }

    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}
