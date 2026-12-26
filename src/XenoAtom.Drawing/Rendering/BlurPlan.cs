// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What a step of a filter does with the picture of the step before it.</summary>
internal enum FilterStepKind
{
    /// <summary>The first step: it is what the layer has in it, or what is below a backdrop.</summary>
    Content,

    /// <summary>A copy, for a backdrop without a blur.</summary>
    Copy,

    /// <summary>A copy with half of the pixels in a direction, or in both.</summary>
    Halve,

    /// <summary>The blur of each row.</summary>
    BlurRows,

    /// <summary>The blur of each column.</summary>
    BlurColumns,
}

/// <summary>A picture on the way to a finished filter.</summary>
internal struct FilterStep
{
    public FilterStepKind Kind;

    /// <summary>How often the columns and the rows are halved. Pixel <c>i</c> covers <c>2^n</c> pixels of the target, from <c>i * 2^n</c> on.</summary>
    public int HalvingsX;
    public int HalvingsY;

    /// <summary>The pixels that later steps read, and that can have a color.</summary>
    public Rect32 Pixels;

    /// <summary>
    /// For the content in a frame that only draws an area: its pixels in a complete frame. They decide how a shape is built. Otherwise, it is empty.
    /// </summary>
    public Rect32 AllPixels;

    /// <summary>Whether the pixels at the edge go on beyond it. Otherwise, what is there is transparent.</summary>
    public bool RepeatsEdge;

    /// <summary>For a blur, its variance in these pixels.</summary>
    public double Variance;
}

/// <summary>How large the pictures of a filter can be.</summary>
/// <param name="View">The most pixels that can be visible, whatever clip there is.</param>
/// <param name="MaxPixels">How many pixels the content should have at most.</param>
/// <param name="MaxLength">The largest width and height of a texture.</param>
internal readonly record struct FilterLimits(Size32 View, long MaxPixels, int MaxLength);

/// <summary>Finds the steps of a blur: the pixels of the pictures that <see cref="BlurFormula"/> needs. It knows no object of the GPU.</summary>
internal static class BlurPlan
{
    /// <summary>How many transparent pixels are around each picture, so that a step can read beyond it.</summary>
    public const int Border = 1;

    /// <summary>Adds the steps of a blur, from the last one to the content.</summary>
    /// <param name="content">What the content can cover, in pixels of the target.</param>
    /// <param name="hasMargin">Whether one more pixel on each side of the content is needed, for a backdrop that has to see that nothing is there.</param>
    /// <param name="visible">The pixels of the target that are needed. There is at least one.</param>
    /// <param name="deviation">The standard deviations from left to right and from top to bottom, in pixels. With 0, there is no blur.</param>
    /// <param name="limits">How large the pictures can be.</param>
    /// <param name="steps">The steps are added here.</param>
    /// <returns>Whether something can be seen. Otherwise there are no steps.</returns>
    public static bool TryAddSteps(RectF64 content, bool hasMargin, Rect32 visible, SizeF64 deviation, in FilterLimits limits, ref UnsafeList<FilterStep> steps)
    {
        deviation = Limit(deviation);
        var (varianceX, varianceY) = (deviation.Width * deviation.Width, deviation.Height * deviation.Height);
        var (halvingsX, halvingsY) = (BlurFormula.GetHalvings(varianceX), BlurFormula.GetHalvings(varianceY));
        var count = steps.Count;
        AddSteps(visible, varianceX, varianceY, halvingsX, halvingsY, GetFirst(content.Size, deviation, halvingsX, halvingsY, limits), Math.Max(halvingsX, halvingsY), ref steps);
        var added = steps.AsSpan()[count..];
        if (!TryLimit(content, hasMargin, added))
        {
            steps.UnsafeSetCount(count);
            return false;
        }

        // Without a blur, each pixel only reads itself. So there is no border, for which a target as large as a texture can be has no room.
        if (added.Length == 1 && added[0].Pixels == visible)
        {
            added[0].RepeatsEdge = true;
            return true;
        }

        // The target can be as large as a texture can be. Then the last pixels beside it are missing.
        var maxLength = limits.MaxLength - 2 * Border;
        foreach (ref var step in added)
        {
            step.Pixels = Rect32.Intersect(step.Pixels, Rect32.FromSize(step.Pixels.Left, step.Pixels.Top, maxLength, maxLength));
        }
        return true;
    }

    // With more, hardly anything can be seen of a picture. But a matrix after the blur can still give a color to it.
    private static SizeF64 Limit(SizeF64 deviation)
        => new(deviation.Width <= BlurFormula.MaxDeviation ? deviation.Width : BlurFormula.MaxDeviation, deviation.Height <= BlurFormula.MaxDeviation ? deviation.Height : BlurFormula.MaxDeviation);

    /// <summary>Adds the steps of a backdrop, from the last one to the pixels that it reads. There is always one between them and the target.</summary>
    /// <param name="visible">The pixels that it changes. There is at least one.</param>
    /// <param name="deviation">The standard deviations from left to right and from top to bottom, in pixels. With 0, there is no blur.</param>
    /// <param name="area">All pixels that were drawn. Beyond them, the ones at the edge are repeated.</param>
    /// <param name="steps">The steps are added here. The last one is a part of the area.</param>
    public static void AddStepsOfBackdrop(Rect32 visible, SizeF64 deviation, Rect32 area, ref UnsafeList<FilterStep> steps)
    {
        deviation = Limit(deviation);
        var (varianceX, varianceY) = (deviation.Width * deviation.Width, deviation.Height * deviation.Height);
        var (halvingsX, halvingsY) = (BlurFormula.GetHalvings(varianceX), BlurFormula.GetHalvings(varianceY));
        var count = steps.Count;
        AddSteps(visible, varianceX, varianceY, halvingsX, halvingsY, 0, Math.Max(halvingsX, halvingsY), ref steps);
        if (steps.Count == count + 1)
        {
            steps.Add(steps[count]); // No draw can read the target into which it draws
            steps[count].Kind = FilterStepKind.Copy;
        }
        foreach (ref var step in steps.AsSpan()[count..])
        {
            // Two pixels beyond the area, a smaller copy only has repeated ones, so there it can end too.
            var (left, right) = GetPixels(area.Left, area.Right, step.HalvingsX);
            var (top, bottom) = GetPixels(area.Top, area.Bottom, step.HalvingsY);
            step.Pixels = Rect32.Intersect(step.Pixels, new(left, top, right, bottom));
            step.RepeatsEdge = true;
        }

        static (int First, int End) GetPixels(int first, int end, int halvings)
            => halvings == 0 ? (first, end) : ((first >> halvings) - 2, ((end - 1) >> halvings) + 3);
    }

    // How often the content is halved before it is drawn, because it would have too many pixels: a huge blur also needs what is far away. This must not
    // depend on what is visible now, or a part of a frame would get other colors than the whole one. A smaller content would also save time, but edges
    // that are between two pixels of the target would be inside of a larger one: rows of a table would show what is below them (FineParts in the tests).
    private static int GetFirst(SizeF64 content, SizeF64 deviation, int halvingsX, int halvingsY, in FilterLimits limits)
    {
        var width = Math.Min(content.Width, limits.View.Width + 2.0 * BlurFormula.GetReach(deviation.Width));
        var height = Math.Min(content.Height, limits.View.Height + 2.0 * BlurFormula.GetReach(deviation.Height));
        var (first, last) = (0, Math.Max(halvingsX, halvingsY));
        while (first < last)
        {
            // On each side, it can cover a part of a pixel, and one more is the margin.
            const int sides = 4;
            double columns = Math.ScaleB(width, -Math.Min(first, halvingsX)) + sides, rows = Math.ScaleB(height, -Math.Min(first, halvingsY)) + sides;
            if (columns * rows <= limits.MaxPixels && Math.Max(columns, rows) <= limits.MaxLength - 2 * Border)
            {
                break;
            }
            first++;
        }
        return first;
    }

    // From the target back to the content: each step has all pixels that the one after it reads.
    private static void AddSteps(Rect32 visible, double varianceX, double varianceY, int halvingsX, int halvingsY, int first, int last, ref UnsafeList<FilterStep> steps)
    {
        var (restX, restY) = (BlurFormula.GetRest(varianceX, halvingsX, first), BlurFormula.GetRest(varianceY, halvingsY, first));
        var (reachX, reachY) = (BlurFormula.GetReachOfTaps(restX), BlurFormula.GetReachOfTaps(restY));
        var (left, right) = GetPixelsOfSpline(visible.Left, visible.Right, halvingsX);
        var (top, bottom) = GetPixelsOfSpline(visible.Top, visible.Bottom, halvingsY);
        if (reachY > 0)
        {
            Add(ref steps, FilterStepKind.BlurColumns, last, restY);
            (top, bottom) = (top - reachY, bottom + reachY);
        }
        if (reachX > 0)
        {
            Add(ref steps, FilterStepKind.BlurRows, last, restX);
            (left, right) = (left - reachX, right + reachX);
        }
        for (var copy = last; copy > first; copy--)
        {
            Add(ref steps, FilterStepKind.Halve, copy, 0);
            (left, right) = copy <= halvingsX ? (2 * left - 1, 2 * right + 1) : (left, right);
            (top, bottom) = copy <= halvingsY ? (2 * top - 1, 2 * bottom + 1) : (top, bottom);
        }
        Add(ref steps, FilterStepKind.Content, first, 0);

        void Add(ref UnsafeList<FilterStep> steps, FilterStepKind kind, int copy, double variance)
            => steps.Add(new() { Kind = kind, HalvingsX = Math.Min(copy, halvingsX), HalvingsY = Math.Min(copy, halvingsY), Pixels = new(left, top, right, bottom), Variance = variance });

        // Without a halving, the shader reads each pixel as it is.
        static (int First, int End) GetPixelsOfSpline(int first, int end, int halvings) => halvings == 0 ? (first, end)
            : ((int)Math.Floor(Math.ScaleB(first + 0.5, -halvings) - 0.5) - 1, (int)Math.Floor(Math.ScaleB(end - 0.5, -halvings) - 0.5) + 3);
    }

    // From the content on: outside of what a step can give a color, nothing needs to be drawn. The steps are still in the order of the last to the first.
    private static bool TryLimit(RectF64 content, bool hasMargin, Span<FilterStep> steps)
    {
        ref var first = ref steps[^1];
        content = new(Math.ScaleB(content.Left, -first.HalvingsX), Math.ScaleB(content.Top, -first.HalvingsY), Math.ScaleB(content.Right, -first.HalvingsX), Math.ScaleB(content.Bottom, -first.HalvingsY));
        content = RectF64.Intersect(content, first.Pixels);
        if (content.IsEmpty)
        {
            return false;
        }
        var pixels = content.RoundOut();
        pixels = first.Pixels = hasMargin ? Rect32.Intersect(pixels.Inflate(1), first.Pixels) : pixels;
        for (var i = steps.Length - 2; i >= 0; i--)
        {
            ref var step = ref steps[i];
            ref readonly var before = ref steps[i + 1];
            var reach = BlurFormula.GetReachOfTaps(step.Variance);
            pixels = step.Kind switch
            {
                FilterStepKind.BlurRows => new(pixels.Left - reach, pixels.Top, pixels.Right + reach, pixels.Bottom),
                FilterStepKind.BlurColumns => new(pixels.Left, pixels.Top - reach, pixels.Right, pixels.Bottom + reach),
                _ => Halve(pixels, step.HalvingsX > before.HalvingsX, step.HalvingsY > before.HalvingsY),
            };
            pixels = Rect32.Intersect(pixels, step.Pixels);
            if (pixels.IsEmpty)
            {
                return false;
            }
            step.Pixels = pixels;
        }
        return true;

        // A pixel reads the two that it covers, and one more at each side.
        static Rect32 Halve(Rect32 pixels, bool isHalvedX, bool isHalvedY) => new(
            isHalvedX ? (pixels.Left - 1) >> 1 : pixels.Left, isHalvedY ? (pixels.Top - 1) >> 1 : pixels.Top,
            isHalvedX ? (pixels.Right >> 1) + 1 : pixels.Right, isHalvedY ? (pixels.Bottom >> 1) + 1 : pixels.Bottom);
    }
}
