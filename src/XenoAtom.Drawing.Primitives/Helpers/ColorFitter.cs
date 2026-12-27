// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Helpers;

/// <summary>
/// Finds the strongest color that a space can show: the binary search of CSS Color 4 with a local clip, in the draft of 22 December 2026
/// (https://drafts.csswg.org/css-color-4/#css-gamut-mapping).
/// </summary>
internal static class ColorFitter
{
    // The smallest difference in Oklab that somebody can see, and how exact the search is
    private const double SmallestDifference = 0.02, Epsilon = 0.0001;

    /// <summary>Fits a color that is finite into the red, green and blue of a space.</summary>
    public static Color Fit(Color color, ColorSpace space)
    {
        if (space is ColorSpace.Oklab or ColorSpace.Oklch or ColorSpace.Lab or ColorSpace.Lch || IsInside(ColorSpaces.ToLightOf(space, color.R, color.G, color.B)))
        {
            return color;
        }
        var (lightness, a, b) = ColorSpaces.ToOklab(color.R, color.G, color.B);
        if (lightness is >= 1 or <= 0)
        {
            var light = lightness >= 1 ? 1 : 0;
            return Color.FromLinear(light, light, light, color.A);
        }

        // The hue and the lightness stay, so the chroma is a factor of a and b.
        var clipped = Clip(1, out var difference);
        if (difference >= SmallestDifference)
        {
            var (min, max, isMinInside) = (0.0, 1.0, true);
            var epsilon = Epsilon / Math.Sqrt(a * a + b * b);
            while (max - min > epsilon)
            {
                var middle = (min + max) / 2;
                if (isMinInside && IsInside(GetLight(middle)))
                {
                    min = middle;
                    continue;
                }
                clipped = Clip(middle, out difference);
                if (difference >= SmallestDifference)
                {
                    max = middle;
                }
                else if (SmallestDifference - difference < Epsilon)
                {
                    break;
                }
                else
                {
                    (min, isMinInside) = (middle, false);
                }
            }
        }
        return Color.FromLinear(clipped.R, clipped.G, clipped.B, color.A);

        (double R, double G, double B) GetLight(double share)
        {
            var light = ColorSpaces.FromOklab(lightness, a * share, b * share);
            return ColorSpaces.ToLightOf(space, light.R, light.G, light.B);
        }

        // Cuts off what does not fit, and gets how far this is from the color.
        (double R, double G, double B) Clip(double share, out double difference)
        {
            var light = GetLight(share);
            light = ColorSpaces.FromLightOf(space, Math.Clamp(light.R, 0, 1), Math.Clamp(light.G, 0, 1), Math.Clamp(light.B, 0, 1));
            var (l, x, y) = ColorSpaces.ToOklab(light.R, light.G, light.B);
            (l, x, y) = (l - lightness, x - a * share, y - b * share);
            difference = Math.Sqrt(l * l + x * x + y * y);
            return light;
        }
    }

    private static bool IsInside((double R, double G, double B) light) => light.R is >= 0 and <= 1 && light.G is >= 0 and <= 1 && light.B is >= 0 and <= 1;
}
