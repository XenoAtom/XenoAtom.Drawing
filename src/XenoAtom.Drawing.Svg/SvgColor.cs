// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Svg;

/// <summary>Reads the colors of CSS that are functions, such as <c>rgb</c>, <c>oklch</c> and <c>color</c>.</summary>
internal static class SvgColor
{
    /// <summary>Reads what is in the parentheses.</summary>
    /// <param name="name">The name of the function.</param>
    /// <param name="values">Its values.</param>
    /// <param name="style">The style with the size of the font.</param>
    /// <param name="color">The color. It can be one that sRGB does not have.</param>
    public static bool TryParse(string name, ReadOnlySpan<char> values, SvgStyle style, out Color color)
    {
        color = default;
        name = name.ToLowerInvariant();
        var (space, isXyz, isXyz50) = (ColorSpace.EncodedSrgb, false, false);
        switch (name)
        {
            case "rgb" or "rgba" or "hsl" or "hsla" or "hwb" or "lab" or "lch" or "oklab" or "oklch" or "color":
                break;
            default:
                style.Omit($"a color as '{name}'");
                return false;
        }
        values = values.Trim(SvgText.Spaces);
        if (values.StartsWith("from ", StringComparison.OrdinalIgnoreCase))
        {
            style.Omit("a color that is made from another one");
            return false;
        }
        if (name == "color")
        {
            var end = values.IndexOfAny(SvgText.Spaces);
            var nameOfSpace = end < 0 ? "" : values[..end].ToString().ToLowerInvariant();
            values = values[Math.Max(0, end)..];
            (isXyz, isXyz50) = (nameOfSpace is "xyz" or "xyz-d65" or "xyz-d50", nameOfSpace == "xyz-d50");
            ColorSpace? known = nameOfSpace switch
            {
                "srgb" => ColorSpace.EncodedSrgb,
                "srgb-linear" => ColorSpace.Linear,
                "display-p3" => ColorSpace.DisplayP3,
                "a98-rgb" => ColorSpace.A98Rgb,
                "prophoto-rgb" => ColorSpace.ProPhotoRgb,
                "rec2020" => ColorSpace.Rec2020,
                _ => isXyz ? ColorSpace.Linear : null,
            };
            if (known is null)
            {
                return false;
            }
            space = known.Value;
        }

        // The older way to write it has commas. In it, the parts have to be of one kind
        var hasCommas = SvgText.IndexOfOutside(values, ',') >= 0;
        var slash = SvgText.IndexOfOutside(values, '/');
        var parts = SvgText.SplitList((slash < 0 ? values : values[..slash]).ToString());
        var alphas = slash < 0 ? parts[Math.Min(3, parts.Length)..] : SvgText.SplitList(values[(slash + 1)..].ToString());
        if (hasCommas ? slash >= 0 || name is not ("rgb" or "rgba" or "hsl" or "hsla") || parts.Length is not (3 or 4) : parts.Length != 3 || alphas.Length != (slash < 0 ? 0 : 1))
        {
            return false;
        }

        var hue = name switch { "hsl" or "hsla" or "hwb" => 0, "lch" or "oklch" => 2, _ => -1 };
        Span<double> numbers = stackalloc double[3];
        Span<bool> isPercentage = stackalloc bool[3];
        for (var i = 0; i < 3; i++)
        {
            if (!TryParsePart(parts[i], isHue: i == hue, !hasCommas, style, out numbers[i], out isPercentage[i]))
            {
                return false;
            }
        }
        var alpha = 1.0;
        if (alphas.Length > 0)
        {
            if (!TryParsePart(alphas[0], isHue: false, !hasCommas, style, out alpha, out var isShare))
            {
                return false;
            }
            alpha = Math.Clamp(isShare ? alpha / 100 : alpha, 0, 1);
        }

        double Get(ReadOnlySpan<double> all, ReadOnlySpan<bool> shares, int index, double whole) => shares[index] ? all[index] / 100 * whole : all[index];
        switch (name)
        {
            case "rgb" or "rgba":
                if (hasCommas && (isPercentage[0] != isPercentage[1] || isPercentage[0] != isPercentage[2]))
                {
                    return false;
                }

                // Browsers round to whole bytes
                color = Color.FromSrgb(ToByte(Get(numbers, isPercentage, 0, 255)), ToByte(Get(numbers, isPercentage, 1, 255)), ToByte(Get(numbers, isPercentage, 2, 255))).WithAlpha(alpha);
                return true;
            case "hsl" or "hsla":
                if (hasCommas && !(isPercentage[1] && isPercentage[2]))
                {
                    return false;
                }
                color = Color.FromHsl(numbers[0] % 360, Math.Clamp(numbers[1] / 100, 0, 1), Math.Clamp(numbers[2] / 100, 0, 1), alpha);
                return true;
            case "hwb":
                color = Create(ColorSpace.Hwb, numbers[0] % 360, Math.Max(0, numbers[1] / 100), Math.Max(0, numbers[2] / 100), alpha);
                break;
            case "lab":
                color = Create(ColorSpace.Lab, Math.Clamp(numbers[0], 0, 100), Get(numbers, isPercentage, 1, 125), Get(numbers, isPercentage, 2, 125), alpha);
                break;
            case "lch":
                color = Create(ColorSpace.Lch, Math.Clamp(numbers[0], 0, 100), Math.Max(0, Get(numbers, isPercentage, 1, 150)), numbers[2] % 360, alpha);
                break;
            case "oklab":
                color = Create(ColorSpace.Oklab, Math.Clamp(Get(numbers, isPercentage, 0, 1), 0, 1), Get(numbers, isPercentage, 1, 0.4), Get(numbers, isPercentage, 2, 0.4), alpha);
                break;
            case "oklch":
                color = Create(ColorSpace.Oklch, Math.Clamp(Get(numbers, isPercentage, 0, 1), 0, 1), Math.Max(0, Get(numbers, isPercentage, 1, 0.4)), numbers[2] % 360, alpha);
                break;
            default:
                var (x, y, z) = (Get(numbers, isPercentage, 0, 1), Get(numbers, isPercentage, 1, 1), Get(numbers, isPercentage, 2, 1));
                (x, y, z) = isXyz50 ? ToWhiteOfD65(x, y, z) : (x, y, z);
                (x, y, z) = isXyz ? ToLinearSrgb(x, y, z) : (x, y, z);
                color = Create(space, x, y, z, alpha);
                break;
        }
        var light = color.ToLinear();
        return float.IsFinite(light.X) && float.IsFinite(light.Y) && float.IsFinite(light.Z);
    }

    private static Color Create(ColorSpace space, double first, double second, double third, double alpha)
    {
        var (r, g, b) = ColorSpaces.ToLinear(space, first, second, third);
        return Color.FromLinear(r, g, b, alpha);
    }

    /// <summary>Reads a number, a percentage, a hue or <c>none</c>.</summary>
    private static bool TryParsePart(string text, bool isHue, bool canBeNone, SvgStyle style, out double value, out bool isPercentage)
    {
        isPercentage = text.EndsWith('%');
        value = 0;
        if (canBeNone && text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (text.Contains('('))
        {
            if (new SvgCalculator(text, style, double.NaN, default).TryRead(isHue ? SvgUnitKind.Angle : SvgUnitKind.Number, out value))
            {
                return true;
            }

            // What counts is the kind of the result
            isPercentage = !isHue && new SvgCalculator(text, style, 100, SvgUnitKind.Length).TryRead(SvgUnitKind.Length, out value);
            return isPercentage || new SvgCalculator(text, style, double.NaN, default).TryRead(SvgUnitKind.Number, out value);
        }
        if (isHue)
        {
            return SvgText.TryParseAngle(text, allowsNumber: true, out value);
        }
        return SvgText.TryParseNumber(isPercentage ? text.AsSpan(0, text.Length - 1) : text, out value);
    }

    // The matrices of CSS Color 4
    private static (double R, double G, double B) ToLinearSrgb(double x, double y, double z) =>
    (
        12831 / 3959.0 * x - 329 / 214.0 * y - 1974 / 3959.0 * z,
        -851781 / 878810.0 * x + 1648619 / 878810.0 * y + 36519 / 878810.0 * z,
        705 / 12673.0 * x - 2585 / 12673.0 * y + 705 / 667.0 * z
    );

    private static (double X, double Y, double Z) ToWhiteOfD65(double x, double y, double z) =>
    (
        0.955473421488075 * x - 0.02309845494876471 * y + 0.06325924320057072 * z,
        -0.0283697093338637 * x + 1.0099953980813041 * y + 0.021041441191917323 * z,
        0.012314014864481998 * x - 0.020507649298898964 * y + 1.330365926242124 * z
    );

    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}
