// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The numbers of a blur, which all renderers share.</summary>
/// <remarks>
/// <para>
/// A blur with a large deviation would read hundreds of pixels for each one. So the picture is halved until a small one is enough, and gets its
/// size back at the end. Each of these steps is a small blur too: the variances of all steps are added, and the blur in the middle gets what is left.
/// </para>
/// <para>
/// In exact mode, a pixel gets 1, 3, 3 and 1 eighths of four in each halved direction: the variance is 3/4. To make it larger, a cubic B-spline with the
/// variance 1/3 of a small pixel reads four of them. With a deviation of at least <see cref="MinDeviation"/> between them, each direction is wrong by
/// less than one step of 255 in any picture, and by less than a fifth of a step beside an edge. Fast mode averages pairs instead (variance 1/4)
/// and enlarges with linear interpolation (variance 1/6).
/// </para>
/// <para>
/// A <see cref="BlurEllipse"/> that lies across the pixels is a blur along the pixels, and one along a slanted line. The second one goes in the direction
/// in which the ellipse is longer. When the ellipse is wide enough, a tap mixes two pixels in each direction. The straight pass leaves out the variance
/// that the slanted one adds across the line.
/// </para>
/// </remarks>
internal static class BlurFormula
{
    /// <summary>The largest deviation in pixels. A larger one is drawn as this one, with which hardly anything can be seen of a picture.</summary>
    public const double MaxDeviation = 1 << 20;

    /// <summary>The most taps of <see cref="GetTaps"/>.</summary>
    public const int MaxTaps = 8;

    /// <summary>The most taps of <see cref="GetSlantedTaps"/>.</summary>
    // Before the next halving, variance is below 4 * (MinDeviation² + VarianceOfSpline + 0.25) / (1 - 0.95²).
    // That gives a reach of at most 37. A very thin ellipse may need a separate tap at every pixel, including the middle.
    public const int MaxSlantedTaps = 38;

    // At least this variance along the line is needed to pair adjacent pixels with one bilinear read.
    private const double MinPairedSlantedVariance = 5.0;

    // The least deviation of the blur between the smaller copies, in their pixels.
    private const double MinDeviation = 1.4;
    private const double MinDeviationFast = 0.85;

    // With less than this, a blur changes nothing.
    private const double MinVariance = 1e-4;

    // The least slope that can be seen: with less, an edge is wrong by less than 0.1 % of its color.
    private const double MinSlope = 1.0 / 128;

    private const double VarianceOfHalving = 0.75;
    private const double VarianceOfHalvingFast = 0.25;
    private const double VarianceOfSpline = 1 / 3.0;
    private const double VarianceOfLinear = 1 / 6.0;

    // A GPU knows a place between two pixels with 8 bits.
    private const double PlacesPerPixel = 256;

    // A negative deviation has no effect. A huge one (or NaN) counts as the largest one.
    internal static double LimitDeviation(double deviation) => deviation <= MaxDeviation ? Math.Max(0, deviation) : MaxDeviation;

    /// <summary>
    /// Gets how many pixels beside a pixel a blur can read on each side, with all its steps. This is more than can be seen of it: up to 7 deviations.
    /// </summary>
    /// <param name="deviation">The standard deviation in pixels. More than <see cref="MaxDeviation"/> counts as this one.</param>
    /// <param name="isFast">Whether the fast blur mode is used.</param>
    public static int GetReach(double deviation, bool isFast = false)
    {
        deviation = LimitDeviation(deviation);
        var variance = deviation * deviation;
        var halvings = GetHalvings(variance, isFast);
        return GetReachWithCopies(Math.Max(GetReachOfTaps(GetRest(variance, halvings, 0, isFast)), GetReachOfTaps(GetRest(variance, halvings, halvings, isFast))), halvings, isFast);
    }

    /// <summary>Gets the same for an ellipse: to the left and to the right, and up and down.</summary>
    /// <param name="ellipse">The whole blur.</param>
    /// <param name="isFast">Whether the fast blur mode is used.</param>
    public static Size32 GetReach(in BlurEllipse ellipse, bool isFast = false)
    {
        if (ellipse.Correlation == 0)
        {
            return new(GetReach(ellipse.X, isFast), GetReach(ellipse.Y, isFast));
        }
        var ((halvingsX, halvingsY), width, height) = (GetHalvings(ellipse, isFast), 0, 0);
        for (var first = 0; first <= Math.Max(halvingsX, halvingsY); first++)
        {
            var (rows, columns) = GetPasses(ellipse, halvingsX, halvingsY, first, isFast);
            var (reachOfRows, reachOfColumns) = (rows.GetReach(isRow: true), columns.GetReach(isRow: false));
            (width, height) = (Math.Max(width, reachOfRows.Width + reachOfColumns.Width), Math.Max(height, reachOfRows.Height + reachOfColumns.Height));
        }
        return new(GetReachWithCopies(width, halvingsX, isFast), GetReachWithCopies(height, halvingsY, isFast));
    }

    // Exact: the spline reads two and a half pixels of the smallest copy, and each halving one more of the copy before it.
    // Fast: bilinear upsampling reads one small pixel beyond center, and each 2x2 box halving stays within [2*left, 2*right].
    private static int GetReachWithCopies(int reach, int halvings, bool isFast)
        => halvings == 0 ? reach : isFast ? (reach << halvings) + (3 << (halvings - 1)) - 1 : (reach << halvings) + (7 << (halvings - 1)) - 2;

    /// <summary>
    /// Gets how often the columns and the rows of a picture are halved. The copies are square, so across an ellipse there must be enough of the blur too.
    /// </summary>
    /// <param name="ellipse">The whole blur.</param>
    /// <param name="isFast">Whether the fast blur mode is used.</param>
    public static (int X, int Y) GetHalvings(in BlurEllipse ellipse, bool isFast = false)
    {
        var share = 1 - ellipse.Correlation * ellipse.Correlation;
        return (GetHalvings(ellipse.X * ellipse.X * share, isFast), GetHalvings(ellipse.Y * ellipse.Y * share, isFast));
    }

    /// <summary>Gets whether it can be seen that an ellipse lies across the pixels. If not, it has to be one without a correlation.</summary>
    /// <param name="ellipse">The whole blur.</param>
    public static bool IsSlanted(in BlurEllipse ellipse)
    {
        var (halvingsX, halvingsY) = GetHalvings(ellipse);
        var (covariance, isRow) = GetCovariance(ellipse, halvingsX, halvingsY);
        var variance = isRow ? GetRest(ellipse.X * ellipse.X, halvingsX, 0) : GetRest(ellipse.Y * ellipse.Y, halvingsY, 0);
        return variance > MinVariance && Math.Abs(covariance) > MinSlope * variance;
    }

    /// <summary>Gets the two blurs between the copies.</summary>
    /// <param name="ellipse">The whole blur.</param>
    /// <param name="halvingsX">The result of <see cref="GetHalvings(in BlurEllipse, bool)"/>.</param>
    /// <param name="halvingsY"><inheritdoc cref="GetPasses" path="/param[@name='halvingsX']"/></param>
    /// <param name="first">How many of these halvings the picture has already, because it is drawn with the coverage of larger pixels.</param>
    /// <param name="isFast">Whether the fast blur mode is used.</param>
    public static (BlurPass Rows, BlurPass Columns) GetPasses(in BlurEllipse ellipse, int halvingsX, int halvingsY, int first, bool isFast = false)
    {
        var (restX, restY) = (GetRest(ellipse.X * ellipse.X, halvingsX, first, isFast), GetRest(ellipse.Y * ellipse.Y, halvingsY, first, isFast));
        if (ellipse.Correlation == 0)
        {
            return (new(restX, 0), new(restY, 0));
        }
        var (covariance, isRow) = GetCovariance(ellipse, halvingsX, halvingsY);
        var (along, across) = isRow ? (restX, restY) : (restY, restX);
        // A pair gives two neighboring pixels the same offset across the line. Without enough blur across it to hide
        // that step, a thin line jumps in brightness when the taps first pair.
        var minAcross = isFast ? MinDeviationFast : MinDeviation;
        var pairsTaps = along >= MinPairedSlantedVariance && across - covariance * covariance / along >= minAcross * minAcross;
        var slope = pairsTaps ? GetPairedSlope(along, covariance) : covariance / along;
        var slanted = new BlurPass(along, slope) { PairsTaps = pairsTaps };
        var varianceAcross = GetTotalVarianceAcross(slanted);
        var straight = new BlurPass(Math.Max(across - varianceAcross, 0), 0);
        return isRow ? (slanted, straight) : (straight, slanted);
    }

    // In the pixels of the smallest copy, and whether the ellipse is longer from left to right there.
    private static (double Covariance, bool IsRow) GetCovariance(in BlurEllipse ellipse, int halvingsX, int halvingsY)
    {
        var (deviationX, deviationY) = (Math.ScaleB(ellipse.X, -halvingsX), Math.ScaleB(ellipse.Y, -halvingsY));
        return (ellipse.Correlation * deviationX * deviationY, deviationX >= deviationY);
    }

    // Only the mean offsets of a pair contribute to covariance. Compensate before rounding the offsets across the line.
    private static double GetPairedSlope(double variance, double covariance)
    {
        Span<double> weights = stackalloc double[MaxSlantedTaps];
        var reach = GetReachOfTaps(variance);
        weights = weights[..(reach + 1)];
        SetWeights(variance, weights);
        var count = (reach + 1) / 2;
        var sumAlongSquared = 0.0;
        for (var i = 0; i < count; i++)
        {
            var (near, far) = (weights[2 * i], weights[2 * i + 1]);
            var weight = near + far;
            var offset = 2 * i + RoundPlace(far / weight);
            sumAlongSquared += 2 * weight * offset * offset;
        }
        return covariance / sumAlongSquared;
    }

    // Total variance contributed in the across direction by the slanted pass (both from the slanted offsets and from sub-pixel bilinear mixing).
    private static double GetTotalVarianceAcross(BlurPass pass)
    {
        Span<(float Along, float Across, float Weight)> taps = stackalloc (float, float, float)[MaxSlantedTaps];
        var count = GetSlantedTaps(pass, taps);
        var total = 0.0;
        for (var i = 0; i < count; i++)
        {
            double across = taps[i].Across;
            var share = across - Math.Floor(across);
            total += 2 * (double)taps[i].Weight * (across * across + share * (1 - share));
        }
        return total;
    }

    // To a place that a GPU knows.
    private static double RoundPlace(double place) => Math.Round(place * PlacesPerPixel) / PlacesPerPixel;

    /// <summary>Gets how often a picture is halved: as many times as leave enough for the blur between the copies.</summary>
    /// <param name="variance">The variance of the whole blur in pixels.</param>
    /// <param name="isFast">Whether the fast blur mode is used.</param>
    public static int GetHalvings(double variance, bool isFast = false)
    {
        var minRest = isFast ? MinDeviationFast * MinDeviationFast + VarianceOfLinear : MinDeviation * MinDeviation + VarianceOfSpline;
        variance = Math.Min(variance, MaxDeviation * MaxDeviation);
        var count = 0;
        while (GetVarianceOfCopies(count + 1, 0, isFast) + minRest * Math.ScaleB(1, 2 * (count + 1)) <= variance)
        {
            count++;
        }
        return count;
    }

    /// <summary>Gets the variance that the blur between the copies has to add, in pixels of the smallest one.</summary>
    /// <param name="variance">The variance of the whole blur in pixels.</param>
    /// <param name="halvings">The result of <see cref="GetHalvings(double, bool)"/>.</param>
    /// <param name="first">How many of these halvings the picture has already, because it is drawn with the coverage of larger pixels.</param>
    /// <param name="isFast">Whether the fast blur mode is used.</param>
    public static double GetRest(double variance, int halvings, int first, bool isFast = false)
        => Math.ScaleB(variance - GetVarianceOfCopies(halvings, first, isFast), -2 * halvings) - (halvings > 0 ? isFast ? VarianceOfLinear : VarianceOfSpline : 0);

    /// <summary>
    /// Gets how many pixels on each side the taps of a blur read: with an odd number, each tap has two pixels. With 0, there is nothing to do.
    /// </summary>
    /// <remarks>
    /// A tap with one pixel would read a little of the next one too, because the shader adds a small part of a pixel to each place. A part of a frame
    /// does not have the next one.
    /// </remarks>
    /// <param name="variance">Its variance in pixels.</param>
    public static int GetReachOfTaps(double variance) => variance > MinVariance ? (int)Math.Ceiling(Math.Sqrt(variance) * PictureLayerFilter.ReachOfBlur) | 1 : 0;

    /// <summary>Gets where a blur reads the picture, and how much of it. Each tap is for two places: at an offset, and as far to the other side.</summary>
    /// <param name="variance">The variance in pixels.</param>
    /// <param name="taps">
    /// The offset and the weight of each one. All weights are 0.5 together. It has <see cref="MaxTaps"/> items. An offset between two pixels means both of
    /// them, and is a place that a GPU knows exactly.
    /// </param>
    /// <returns>The number of taps.</returns>
    public static int GetTaps(double variance, Span<(float Offset, float Weight)> taps)
    {
        Span<double> weights = stackalloc double[2 * MaxTaps];
        weights.Clear();
        SetWeights(variance, weights[..(GetReachOfTaps(variance) + 1)]);

        // The GPU mixes two pixels that are side by side with one read.
        var count = (GetReachOfTaps(variance) + 1) / 2;
        for (var i = 0; i < count; i++)
        {
            var (near, far) = (weights[2 * i], weights[2 * i + 1]);
            taps[i] = ((float)(2 * i + RoundPlace(far / (near + far))), (float)(near + far));
        }
        return count;
    }

    /// <summary>Gets the same for a blur along a slanted line. Larger blurs pair two adjacent pixels along the primary axis into one bilinear tap.</summary>
    /// <param name="pass">The blur, with a slope.</param>
    /// <param name="taps">The offset along the pixels, the one across them (both places that a GPU knows exactly), and the weight. It has <see cref="MaxSlantedTaps"/> items.</param>
    /// <returns>The number of taps.</returns>
    public static int GetSlantedTaps(BlurPass pass, Span<(float Along, float Across, float Weight)> taps)
    {
        Span<double> weights = stackalloc double[MaxSlantedTaps];
        var reach = GetReachOfTaps(pass.Variance);
        weights = weights[..(reach + 1)];
        SetWeights(pass.Variance, weights);
        if (pass.PairsTaps)
        {
            var count = (reach + 1) / 2;
            for (var i = 0; i < count; i++)
            {
                var (near, far) = (weights[2 * i], weights[2 * i + 1]);
                var weight = near + far;
                var along = 2 * i + RoundPlace(far / weight);
                taps[i] = ((float)along, (float)RoundPlace(pass.Slope * along), (float)weight);
            }
            return count;
        }
        for (var i = 0; i < weights.Length; i++)
        {
            taps[i] = (i, (float)RoundPlace(pass.Slope * i), (float)weights[i]);
        }
        return weights.Length;
    }

    // The weights are points of a curve. For a small blur, their variance is not the one of the curve, so this finds the curve that gives it.
    private static void SetWeights(double variance, Span<double> weights)
    {
        var (low, high) = (0.05, 4 * Math.Sqrt(variance) + 1);
        for (var i = 0; i < 40; i++)
        {
            var middle = (low + high) * 0.5;
            if (SetPoints(middle, weights) < variance)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        // Only one side of the curve. Both sides share the weight in the middle.
        static double SetPoints(double deviation, Span<double> weights)
        {
            var (sum, variance) = (0.0, 0.0);
            for (var i = 0; i < weights.Length; i++)
            {
                weights[i] = (i == 0 ? 0.5 : 1) * Math.Exp(-0.5 * i * i / (deviation * deviation));
                sum += 2 * weights[i];
                variance += 2 * weights[i] * i * i;
            }
            foreach (ref var weight in weights)
            {
                weight /= sum;
            }
            return variance / sum;
        }
    }

    // What the halvings add to the variance, in pixels of the target.
    private static double GetVarianceOfCopies(int halvings, int first, bool isFast)
    {
        double all = Math.ScaleB(1, 2 * halvings), before = Math.ScaleB(1, 2 * Math.Min(first, halvings));
        return (isFast ? VarianceOfHalvingFast : VarianceOfHalving) * (all - before) / 3 + (before - 1) / 12;
    }
}

/// <summary>A blur of all rows or of all columns, between the copies of a picture.</summary>
/// <param name="Variance">Its variance in the pixels of these copies.</param>
/// <param name="Slope">
/// With 0, it goes along the row or the column. Otherwise, along a slanted line: how many rows it goes down for each pixel to the right, or how many columns
/// to the right for each pixel down.
/// </param>
internal readonly record struct BlurPass(double Variance, double Slope)
{
    /// <summary>Whether a slanted tap mixes two adjacent pixels along the line as well as across it.</summary>
    public bool PairsTaps { get; init; }

    /// <summary>Gets how many pixels it reads on each side, to the left and to the right, and up and down.</summary>
    /// <param name="isRow">Whether it is the blur of the rows.</param>
    public Size32 GetReach(bool isRow)
    {
        var (along, across) = (BlurFormula.GetReachOfTaps(Variance), 0);
        if (Slope != 0)
        {
            // Each tap reads between two pixels, and a little of one more, because the shader adds a small part of a pixel to each place.
            (along, across) = (along + 1, (int)Math.Ceiling(Math.Abs(Slope) * along) + 1);
        }
        return isRow ? new(along, across) : new(across, along);
    }
}
