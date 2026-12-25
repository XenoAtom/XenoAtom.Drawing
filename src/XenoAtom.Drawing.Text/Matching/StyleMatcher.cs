// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Finds the font of a family that comes next to a style, with the rules of CSS Fonts 4, section 5.2: first the width, then the slant, then the weight.</summary>
internal static class StyleMatcher
{
    /// <summary>Added to the distance of what is only taken when nothing is on the better side.</summary>
    private const double OtherSide = 65_536;

    public static FontEntry? Find(ReadOnlySpan<FontEntry> fonts, FontStyle style)
    {
        FontEntry? best = null;
        var bestDistance = (Width: double.MaxValue, Slant: 0, Angle: 0.0, Weight: 0.0);
        foreach (var font in fonts)
        {
            var distance = GetDistance(font, style);
            if (best is null || distance.CompareTo(bestDistance) < 0)
            {
                best = font;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>Gets how far a font is from a style. The first number that differs decides.</summary>
    public static (double Width, int Slant, double Angle, double Weight) GetDistance(FontEntry font, FontStyle style) => (
        GetWidthDistance(font.MinimumWidth, font.MaximumWidth, style.Width),
        GetSlantDistance(font, style.Slant),
        GetAngleDistance(font, style.Slant),
        GetWeightDistance(font.MinimumWeight, font.MaximumWeight, (double)style.Weight));

    private static double GetWidthDistance(double minimum, double maximum, double width)
    {
        width = Math.Min(width, 32_768); // Above the largest 16.16 axis value. Huge numbers would make all distances equal.
        if (minimum <= width && width <= maximum)
        {
            return 0;
        }

        // A narrow or normal width takes a narrower font before a wider one, a wide one the other way.
        var isNarrower = maximum < width;
        var distance = isNarrower ? width - maximum : minimum - width;
        return isNarrower == width <= 100 ? distance : OtherSide + distance;
    }

    private static int GetSlantDistance(FontEntry font, FontSlant slant) => slant switch
    {
        // None of the requested styles leans the other way. Try even upright before a negative angle.
        _ when font.MaximumAngle < 0 && !font.HasUpright && !font.HasItalic => 3,
        FontSlant.Italic => font.HasItalic ? 0 : font.HasOblique ? 1 : 2,
        FontSlant.Oblique => font.HasOblique ? 0 : font.HasItalic ? 1 : 2,
        _ => font.HasUpright ? 0 : font.HasOblique ? 1 : 2,
    };

    private static double GetAngleDistance(FontEntry font, FontSlant slant)
    {
        if (!font.HasOblique || (slant == FontSlant.Italic && font.HasItalic) || (slant == FontSlant.Upright && font.HasUpright))
        {
            return 0;
        }

        // At 11 degrees and above CSS tries steeper angles before shallower ones.
        var target = font.GetAngle(slant);
        var distance = Math.Clamp(target, font.MinimumAngle, font.MaximumAngle) - target;
        return distance >= 0 ? distance : OtherSide - distance;
    }

    private static double GetWeightDistance(double minimum, double maximum, double weight)
    {
        if (minimum <= weight && weight <= maximum)
        {
            return 0;
        }

        var isLighter = maximum < weight;
        var distance = isLighter ? weight - maximum : minimum - weight;
        if (weight is >= 400 and <= 500)
        {
            // First up to 500, then the lighter ones, then those above 500.
            return !isLighter && minimum <= 500 ? distance : isLighter ? OtherSide + distance : 2 * OtherSide + distance;
        }
        return isLighter == weight < 400 ? distance : OtherSide + distance;
    }
}
