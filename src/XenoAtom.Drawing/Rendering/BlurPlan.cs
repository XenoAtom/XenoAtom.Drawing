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

    /// <summary>A copy that reads only whole pixels.</summary>
    Copy,

    /// <summary>A copy with half of the pixels in a direction, or in both.</summary>
    Halve,

    /// <summary>The blur of each row.</summary>
    BlurRows,

    /// <summary>The blur of each column.</summary>
    BlurColumns,

    /// <summary>Only in a <see cref="FilterPlan"/>: a program changes each pixel for itself, or mixes the ones of two pictures.</summary>
    Points,

    /// <summary>Only in a <see cref="FilterPlan"/>: what a <see cref="PictureFilter"/> draws. The renderer draws it before all passes that read others.</summary>
    Picture,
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

    /// <summary>Whether this step uses fast box halving and bilinear upsampling (<see cref="BlurQuality.Fast"/>).</summary>
    public bool IsFast;

    /// <summary>For a blur, how it mixes these pixels.</summary>
    public BlurPass Blur;

    /// <summary>For a blur, how many pixels it reads on each side.</summary>
    public readonly Size32 Reach => Blur.GetReach(Kind == FilterStepKind.BlurRows);
}

/// <summary>What can be visible of a picture in a complete frame. It is the same for each part of the frame.</summary>
/// <param name="Size">The most pixels that are drawn at once, whatever clip there is.</param>
/// <param name="Pixels">Where they can be. This is more if a target is drawn in parts.</param>
internal readonly record struct FilterView(Size32 Size, Rect32 Pixels)
{
    // Farther than a target can be, and two of them still have a sum.
    private const int MaxPlace = 1 << 29;

    /// <summary>Gets the view of a target that is drawn at once.</summary>
    /// <param name="size">The size of the target.</param>
    public static implicit operator FilterView(Size32 size) => new(size, new(0, 0, size.Width, size.Height));

    /// <summary>Gets the same view in the pixels from which its own ones were halved.</summary>
    /// <param name="halvings">How often the columns and the rows were halved.</param>
    public FilterView WithoutHalvings((int X, int Y) halvings)
    {
        return halvings == default ? this : new(
            new(Get(Size.Width, halvings.X), Get(Size.Height, halvings.Y)),
            new(Get(Pixels.Left, halvings.X), Get(Pixels.Top, halvings.Y), Get(Pixels.Right, halvings.X), Get(Pixels.Bottom, halvings.Y)));

        static int Get(int value, int halvings) => (int)Math.Clamp((long)value << halvings, -MaxPlace, MaxPlace);
    }
}

/// <summary>How large the pictures of a filter can be.</summary>
/// <param name="View">What can be visible of the finished layer.</param>
/// <param name="MaxPixels">How many pixels the content should have at most.</param>
/// <param name="MaxLength">The largest width and height of a texture.</param>
internal readonly record struct FilterLimits(FilterView View, long MaxPixels, int MaxLength)
{
    /// <summary>Gets how many pixels a single picture can have, also for steps that need more than the content.</summary>
    public long MaxPixelsOfOne { get; init; } = long.MaxValue;
}

/// <summary>Finds the steps of a blur: the pixels of the pictures that <see cref="BlurFormula"/> needs. It knows no object of the GPU.</summary>
internal static class BlurPlan
{
    /// <summary>How many transparent pixels are around each picture, so that a step can read beyond it.</summary>
    public const int Border = 1;

    /// <summary>Adds the steps of a blur, from the last one to the content.</summary>
    /// <param name="bounds">The bounds of the content.</param>
    /// <param name="clipReach">How far its clips reach beyond them, in pixels of the content that is drawn.</param>
    /// <param name="matrix">Moves the content to pixels of the target.</param>
    /// <param name="effects">What is in the content. A backdrop needs one more pixel on each side of it, to see that nothing is there.</param>
    /// <param name="visible">The pixels of the target that are needed. There is at least one.</param>
    /// <param name="ellipse">How far the light moves. With deviations of 0, there is no blur.</param>
    /// <param name="limits">How large the pictures can be.</param>
    /// <param name="steps">The steps are added here.</param>
    /// <param name="isFast">Whether <see cref="BlurQuality.Fast"/> is used.</param>
    /// <returns>Whether something can be seen. Otherwise there are no steps.</returns>
    public static bool TryAddSteps(
        RectF64 bounds, ClipReach clipReach, in Matrix3x2F64 matrix, PictureEffects effects, Rect32 visible, in BlurEllipse ellipse, in FilterLimits limits, ref UnsafeList<FilterStep> steps, bool isFast = false)
    {
        var ((halvingsX, halvingsY), count) = (BlurFormula.GetHalvings(ellipse, isFast), steps.Count);
        var content = GetContent(bounds, clipReach, matrix, BlurFormula.GetReach(ellipse, isFast), halvingsX, halvingsY, limits, out var first);
        AddSteps(visible, ellipse, halvingsX, halvingsY, first, Math.Max(halvingsX, halvingsY), isFast, ref steps);
        var added = steps.AsSpan()[count..];
        if (!TryLimit(content, effects, added))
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

    /// <summary>Gets what can be visible of the content in a complete frame, with its halvings.</summary>
    /// <param name="view">What can be visible of the finished layer.</param>
    /// <param name="reach">How far the blur reads.</param>
    /// <param name="content">The step of the content.</param>
    public static FilterView GetContentView(FilterView view, Size32 reach, in FilterStep content)
    {
        var (size, pixels) = (view.Size, (RectF64)view.Pixels);
        pixels = pixels.Inflate(new InsetsF64(reach.Width, reach.Height));
        return new(
            new(Halve(size.Width + 2 * reach.Width, content.HalvingsX), Halve(size.Height + 2 * reach.Height, content.HalvingsY)),
            new RectF64(
                Math.ScaleB(pixels.Left, -content.HalvingsX), Math.ScaleB(pixels.Top, -content.HalvingsY),
                Math.ScaleB(pixels.Right, -content.HalvingsX), Math.ScaleB(pixels.Bottom, -content.HalvingsY)).RoundOut());

        static int Halve(int length, int halvings) => ((length - 1) >> halvings) + 1;
    }

    /// <summary>Adds the steps of a backdrop, from the last one to the pixels that it reads. There is always one between them and the target.</summary>
    /// <param name="visible">The pixels that it changes. There is at least one.</param>
    /// <param name="ellipse">How far the light moves. With deviations of 0, there is no blur.</param>
    /// <param name="area">All pixels that were drawn. Beyond them, the ones at the edge are repeated.</param>
    /// <param name="steps">The steps are added here. The last one is a part of the area.</param>
    /// <param name="isFast">Whether <see cref="BlurQuality.Fast"/> is used.</param>
    /// <param name="maxLength">The longest side of a temporary texture.</param>
    public static void AddStepsOfBackdrop(Rect32 visible, in BlurEllipse ellipse, Rect32 area, ref UnsafeList<FilterStep> steps, bool isFast = false, int maxLength = int.MaxValue)
    {
        var ((halvingsX, halvingsY), count) = (BlurFormula.GetHalvings(ellipse, isFast), steps.Count);
        AddSteps(visible, ellipse, halvingsX, halvingsY, 0, Math.Max(halvingsX, halvingsY), isFast, ref steps);
        if (steps.Count == count + 1)
        {
            var last = steps.Count - 1;
            steps.Add(steps[last]); // No draw can read the target into which it draws
            steps[last].Kind = FilterStepKind.Copy;
        }
        var pad = isFast ? 1 : 2;
        foreach (ref var step in steps.AsSpan()[count..])
        {
            // Beyond the area, a smaller copy only has repeated pixels, so it can end after the filter margin.
            var (left, right) = GetPixels(area.Left, area.Right, step.HalvingsX, pad);
            var (top, bottom) = GetPixels(area.Top, area.Bottom, step.HalvingsY, pad);
            // With a slant, both passes mix pixels in the same direction. Clamp the original, not the result
            // of the first pass: it can still change outside the area, as far as its taps reach.
            if (step.Kind == FilterStepKind.BlurRows && ellipse.Correlation != 0)
            {
                var reach = step.Reach;
                var x = Math.Min(reach.Width, Math.Max(0, maxLength - (right - left)) / 2);
                var y = Math.Min(reach.Height, Math.Max(0, maxLength - (bottom - top)) / 2);
                (left, top, right, bottom) = (left - x, top - y, right + x, bottom + y);
            }
            step.Pixels = Rect32.Intersect(step.Pixels, new(left, top, right, bottom));
            step.RepeatsEdge = true;
        }

        static (int First, int End) GetPixels(int first, int end, int halvings, int pad)
            => halvings == 0 ? (first, end) : ((first >> halvings) - pad, ((end - 1) >> halvings) + pad + 1);
    }

    // Gets what the content can cover, in its own pixels, and how often these are halved before it is drawn, because it would have too many: a huge blur also
    // needs what is far away. This must not depend on what is visible now, or a part of a frame would get other colors than the whole one. A smaller content
    // would also save time, but edges that are between two pixels of the target would be inside of a larger one: rows of a table would show what is below them
    // (FineParts in the tests).
    private static RectF64 GetContent(RectF64 bounds, ClipReach clipReach, in Matrix3x2F64 matrix, Size32 reach, int halvingsX, int halvingsY, in FilterLimits limits, out int first)
    {
        for (first = 0; ; first++)
        {
            var (x, y) = (Math.Min(first, halvingsX), Math.Min(first, halvingsY));
            var content = clipReach.GetPixels(bounds, first == 0 ? matrix : matrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -x), Math.ScaleB(1, -y)));

            // On each side, it can cover a part of a pixel, and one more is the margin.
            const int sides = 4;
            var columns = Math.Min(content.Width, Math.ScaleB(limits.View.Size.Width + 2.0 * reach.Width, -x)) + sides;
            var rows = Math.Min(content.Height, Math.ScaleB(limits.View.Size.Height + 2.0 * reach.Height, -y)) + sides;
            if (first == Math.Max(halvingsX, halvingsY) || (columns * rows <= limits.MaxPixels && Math.Max(columns, rows) <= limits.MaxLength - 2 * Border))
            {
                return content;
            }
        }
    }

    // From the target back to the content: each step has all pixels that the one after it reads.
    private static void AddSteps(Rect32 visible, in BlurEllipse ellipse, int halvingsX, int halvingsY, int first, int last, bool isFast, ref UnsafeList<FilterStep> steps)
    {
        var (rows, columns) = BlurFormula.GetPasses(ellipse, halvingsX, halvingsY, first, isFast);
        var (x0, x1) = GetPixelsOfUpsample(visible.Left, visible.Right, halvingsX, isFast);
        var (y0, y1) = GetPixelsOfUpsample(visible.Top, visible.Bottom, halvingsY, isFast);
        var (left, top, right, bottom) = ((int)x0, (int)y0, (int)x1, (int)y1);
        AddBlur(ref steps, FilterStepKind.BlurColumns, columns);
        AddBlur(ref steps, FilterStepKind.BlurRows, rows);
        var pad = isFast ? 0 : 1;
        for (var copy = last; copy > first; copy--)
        {
            Add(ref steps, FilterStepKind.Halve, copy, default);
            (left, right) = copy <= halvingsX ? (2 * left - pad, 2 * right + pad) : (left, right);
            (top, bottom) = copy <= halvingsY ? (2 * top - pad, 2 * bottom + pad) : (top, bottom);
        }
        Add(ref steps, FilterStepKind.Content, first, default);

        void AddBlur(ref UnsafeList<FilterStep> steps, FilterStepKind kind, BlurPass blur)
        {
            var reach = blur.GetReach(kind == FilterStepKind.BlurRows);
            if (reach != Size32.Zero)
            {
                Add(ref steps, kind, last, blur);
                (left, top, right, bottom) = (left - reach.Width, top - reach.Height, right + reach.Width, bottom + reach.Height);
            }
        }

        void Add(ref UnsafeList<FilterStep> steps, FilterStepKind kind, int copy, BlurPass blur)
            => steps.Add(new() { Kind = kind, HalvingsX = Math.Min(copy, halvingsX), HalvingsY = Math.Min(copy, halvingsY), Pixels = new(left, top, right, bottom), IsFast = isFast, Blur = blur });
    }

    // A linear read takes two neighbors. The spline needs one more on either side.
    internal static (long First, long End) GetPixelsOfUpsample(int first, int end, int halvings, bool isFast, double shift = 0)
    {
        if (halvings == 0)
        {
            return ((long)Math.Floor(first - shift), (long)Math.Ceiling(end - shift));
        }
        var pad = isFast ? 0 : 1;
        return ((long)Math.Floor(Math.ScaleB(first + 0.5 - shift, -halvings) - 0.5) - pad,
            (long)Math.Floor(Math.ScaleB(end - 0.5 - shift, -halvings) - 0.5) + 2 + pad);
    }

    // From the content on, which has its own pixels: outside of what a step can give a color, nothing needs to be drawn. The steps are still in the order of the
    // last to the first.
    private static bool TryLimit(RectF64 content, PictureEffects effects, Span<FilterStep> steps)
    {
        ref var first = ref steps[^1];
        content = RectF64.Intersect(effects.GetPixels(content), first.Pixels);
        if (content.IsEmpty)
        {
            return false;
        }
        var pixels = content.RoundOut();
        pixels = first.Pixels = (effects & PictureEffects.HasBackdrop) != 0 ? Rect32.Intersect(pixels.Inflate(1), first.Pixels) : pixels;
        for (var i = steps.Length - 2; i >= 0; i--)
        {
            ref var step = ref steps[i];
            ref readonly var before = ref steps[i + 1];
            var reach = step.Reach;
            pixels = step.Kind == FilterStepKind.Halve
                ? Halve(pixels, step.HalvingsX > before.HalvingsX, step.HalvingsY > before.HalvingsY, step.IsFast)
                : new(pixels.Left - reach.Width, pixels.Top - reach.Height, pixels.Right + reach.Width, pixels.Bottom + reach.Height);
            pixels = Rect32.Intersect(pixels, step.Pixels);
            if (pixels.IsEmpty)
            {
                return false;
            }
            step.Pixels = pixels;
        }
        return true;
    }

    /// <summary>Gets the pixels of a copy with half of the pixels that can have a color.</summary>
    /// <param name="pixels">The pixels of the picture. There is at least one.</param>
    /// <param name="isHalvedX">Whether the copy has half of the columns.</param>
    /// <param name="isHalvedY">Whether it has half of the rows.</param>
    /// <param name="isFast">Whether 2×2 box halving is used instead of the 4-pixel binomial kernel.</param>
    public static Rect32 Halve(Rect32 pixels, bool isHalvedX, bool isHalvedY, bool isFast = false) => isFast
        ? new(isHalvedX ? pixels.Left >> 1 : pixels.Left, isHalvedY ? pixels.Top >> 1 : pixels.Top,
            isHalvedX ? (pixels.Right + 1) >> 1 : pixels.Right, isHalvedY ? (pixels.Bottom + 1) >> 1 : pixels.Bottom)
        : new(isHalvedX ? (pixels.Left - 1) >> 1 : pixels.Left, isHalvedY ? (pixels.Top - 1) >> 1 : pixels.Top,
            isHalvedX ? (pixels.Right >> 1) + 1 : pixels.Right, isHalvedY ? (pixels.Bottom >> 1) + 1 : pixels.Bottom);
}
