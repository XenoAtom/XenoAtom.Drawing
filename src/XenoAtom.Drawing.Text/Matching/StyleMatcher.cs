// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Matching;

/// <summary>Finds the font of a family that comes next to a style, with the rules of CSS Fonts 4, section 5.2: first the width, then the slant, then the weight.</summary>
internal static class StyleMatcher
{
    /// <summary>Added to the distance of what is only taken when nothing is on the better side.</summary>
    private const double OtherSide = 65_536;

    /// <summary>From this angle on, CSS looks for a steeper font before one that is not so steep. It is also the angle in the place of a missing italic.</summary>
    private const double SteepAngle = 11;

    /// <summary>Finds the best font of a family.</summary>
    /// <returns>Its index, the first of several that are equal, or -1 if there is no font.</returns>
    public static int Find<T>(ReadOnlySpan<T> fonts, Func<T, FontStyleRange> getRange, FontStyle style)
    {
        var best = -1;
        var bestDistance = (Width: double.MaxValue, SlantStep: 0, Slant: 0.0, Weight: 0.0);
        for (var i = 0; i < fonts.Length; i++)
        {
            var distance = GetDistance(getRange(fonts[i]), style);
            if (best < 0 || distance.CompareTo(bestDistance) < 0)
            {
                best = i;
                bestDistance = distance;
            }
        }
        return best;
    }

    public static FontEntry? Find(ReadOnlySpan<FontEntry> fonts, FontStyle style) =>
        Find(fonts, static font => font.StyleRange, style) is >= 0 and var best ? fonts[best] : null;

    /// <summary>Gets how far a font is from a style. The first number that differs decides.</summary>
    public static (double Width, int SlantStep, double Slant, double Weight) GetDistance(in FontStyleRange font, FontStyle style)
    {
        var slant = FindSlant(font, style);
        return (
            GetWidthDistance(font.From.Width, font.To.Width, style.Width),
            slant.Step,
            slant.Distance,
            GetWeightDistance((double)font.From.Weight, (double)font.To.Weight, (double)style.Weight));
    }

    /// <summary>Finds the letters of a font that come next to the slant of a style.</summary>
    /// <returns>
    /// The step of CSS that finds them, how far they are inside of this step, and whether they are the italic ones. If not, the angle by which they
    /// lean.
    /// </returns>
    public static (int Step, double Distance, bool IsItalic, double Angle) FindSlant(in FontStyleRange font, FontStyle style)
    {
        var (minimum, maximum) = (font.From.ObliqueDegrees, font.To.ObliqueDegrees);
        switch (style.Slant)
        {
            case FontSlant.Italic when font.HasItalic:
                return (0, 0, true, 0);

            case FontSlant.Italic:
                return maximum > 0 ? FindAngle(1, minimum, maximum, SteepAngle) : (2, -maximum, false, maximum);

            // The rules for letters that lean to the left are the ones for the right, seen in a mirror. Italic letters lean to the right, so they
            // are the last ones then.
            case FontSlant.Oblique when style.ObliqueDegrees < 0:
                if (!font.HasAngles)
                {
                    return (2, 0, true, 0);
                }
                var mirrored = minimum < 0 ? FindAngle(0, -maximum, -minimum, -style.ObliqueDegrees) : (Step: 1, Distance: minimum, IsItalic: false, Angle: -minimum);
                return mirrored with { Angle = -mirrored.Angle };

            case FontSlant.Oblique:
                return font.HasAngles && (maximum > 0 || maximum == style.ObliqueDegrees) ? FindAngle(0, minimum, maximum, style.ObliqueDegrees)
                    : font.HasItalic ? (1, 0, true, 0)
                    : (2, -maximum, false, maximum);

            default:
                return font.HasAngles && maximum >= 0 ? (0, Math.Max(minimum, 0), false, Math.Max(minimum, 0))
                    : font.HasItalic ? (1, 0, true, 0)
                    : (2, -maximum, false, maximum);
        }
    }

    /// <summary>Finds the angle that comes next to another one, both above 0: from 11 degrees on, first a steeper one, and below, first one that is not so steep.</summary>
    private static (int Step, double Distance, bool IsItalic, double Angle) FindAngle(int step, double minimum, double maximum, double wanted)
    {
        var angle = Math.Clamp(wanted, minimum, maximum);
        var distance = Math.Abs(angle - wanted);
        var isBetterSide = angle == wanted || (angle > wanted) == (wanted >= SteepAngle);
        return (step, isBetterSide ? distance : OtherSide + distance, false, angle);
    }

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
