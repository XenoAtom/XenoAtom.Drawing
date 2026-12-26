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
/// To halve it, a pixel gets 1, 3, 3 and 1 eighths of four in each direction: the variance is 3/4. To make it larger, a cubic B-spline with the
/// variance 1/3 of a small pixel reads four of them. With a deviation of at least <see cref="MinDeviation"/> between them, each direction is wrong by
/// less than one step of 255 in any picture, and by less than a fifth of a step beside an edge.
/// </para>
/// </remarks>
internal static class BlurFormula
{
    /// <summary>The largest deviation in pixels. A larger one is drawn as this one, with which hardly anything can be seen of a picture.</summary>
    public const double MaxDeviation = 1 << 20;

    /// <summary>The most taps of <see cref="GetTaps"/>.</summary>
    public const int MaxTaps = 8;

    // The least deviation of the blur between the smaller copies, in their pixels.
    private const double MinDeviation = 1.4;

    // With less than this, a blur changes nothing.
    private const double MinVariance = 1e-4;

    private const double VarianceOfHalving = 0.75;
    private const double VarianceOfSpline = 1 / 3.0;

    // A GPU knows a place between two pixels with 8 bits.
    private const double PlacesPerPixel = 256;

    /// <summary>
    /// Gets how far a blur moves the light in pixels. If a matrix turns the picture and scales it differently in two directions, the blur of the picture
    /// is an ellipse that is turned too. This one is as wide and as high.
    /// </summary>
    /// <param name="deviation">The standard deviation in the space of the picture.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    public static SizeF64 GetDeviations(double deviation, in Matrix3x2F64 matrix)
        => new(double.Hypot(deviation * matrix.M11, deviation * matrix.M21), double.Hypot(deviation * matrix.M12, deviation * matrix.M22));

    /// <summary>
    /// Gets how many pixels beside a pixel a blur can read on each side, with all its steps. This is more than can be seen of it: up to 7 deviations.
    /// </summary>
    /// <param name="deviation">The standard deviation in pixels. More than <see cref="MaxDeviation"/> counts as this one.</param>
    public static int GetReach(double deviation)
    {
        var variance = deviation <= MaxDeviation ? deviation * deviation : MaxDeviation * MaxDeviation;
        var halvings = GetHalvings(variance);
        var reach = Math.Max(GetReachOfTaps(GetRest(variance, halvings, 0)), GetReachOfTaps(GetRest(variance, halvings, halvings)));

        // The spline reads two and a half pixels of the smallest copy, and each halving one more of the copy before it.
        return halvings == 0 ? reach : (reach << halvings) + (7 << (halvings - 1)) - 2;
    }

    /// <summary>Gets how often a picture is halved: as many times as leave enough for the blur between the copies.</summary>
    /// <param name="variance">The variance of the whole blur in pixels.</param>
    public static int GetHalvings(double variance)
    {
        const double minRest = MinDeviation * MinDeviation + VarianceOfSpline;
        var count = 0;
        while (GetVarianceOfCopies(count + 1, 0) + minRest * Math.ScaleB(1, 2 * (count + 1)) <= variance)
        {
            count++;
        }
        return count;
    }

    /// <summary>Gets the variance that the blur between the copies has to add, in pixels of the smallest one.</summary>
    /// <param name="variance">The variance of the whole blur in pixels.</param>
    /// <param name="halvings">The result of <see cref="GetHalvings"/>.</param>
    /// <param name="first">How many of these halvings the picture has already, because it is drawn with the coverage of larger pixels.</param>
    public static double GetRest(double variance, int halvings, int first)
        => Math.ScaleB(variance - GetVarianceOfCopies(halvings, first), -2 * halvings) - (halvings > 0 ? VarianceOfSpline : 0);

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
        // The weights are points of a curve. For a small blur, their variance is not the one of the curve, so this finds the curve that gives it.
        var reach = GetReachOfTaps(variance);
        Span<double> weights = stackalloc double[2 * MaxTaps];
        weights.Clear();
        var (low, high) = (0.05, 4 * Math.Sqrt(variance) + 1);
        for (var i = 0; i < 40; i++)
        {
            var middle = (low + high) * 0.5;
            if (SetWeights(middle, weights[..(reach + 1)]) < variance)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        // The GPU mixes two pixels that are side by side with one read.
        var count = (reach + 1) / 2;
        for (var i = 0; i < count; i++)
        {
            var (near, far) = (weights[2 * i], weights[2 * i + 1]);
            taps[i] = ((float)(2 * i + Math.Round(far / (near + far) * PlacesPerPixel) / PlacesPerPixel), (float)(near + far));
        }
        return count;

        // Only one side of the curve. Both sides share the weight in the middle.
        static double SetWeights(double deviation, Span<double> weights)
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
    private static double GetVarianceOfCopies(int halvings, int first)
    {
        double all = Math.ScaleB(1, 2 * halvings), before = Math.ScaleB(1, 2 * Math.Min(first, halvings));
        return VarianceOfHalving * (all - before) / 3 + (before - 1) / 12;
    }
}
