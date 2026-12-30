// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

// The filters of layers. Their taps, matrices and colors are among the stops.
internal sealed partial class PaintTable
{
    // Two taps to halve a picture, those of two blurs, and five rows of a matrix with a color.
    private const int MaxStopsPerFilter = 2 + BlurFormula.MaxTaps + BlurFormula.MaxSlantedTaps + 6;

    // A product with the numbers of a layer stays finite in the shader.
    private const float MaxFactor = 1e20f;

    // The first stop and the number of taps for the variance of a blur. Many layers can have the same one.
    private UnsafeDictionary<(BlurPass Blur, bool IsSlantedRow), (int First, int Count)> _firstTaps = new();

    /// <summary>Gets whether there is a place for a filter with some steps.</summary>
    public bool HasPlaceForFilter(int steps) => HasPlaceForFilter(steps, blurs: 1, itemCount: 0);

    /// <summary>Gets whether there is a place for a filter with some blurs and programs.</summary>
    /// <param name="steps">The number of its paints.</param>
    /// <param name="blurs">The number of its blurs.</param>
    /// <param name="itemCount">The number of items in its programs.</param>
    public bool HasPlaceForFilter(int steps, int blurs, int itemCount)
        => !_hasNoPlace && _paints.Count <= _maxCount - steps && Stops.Count <= _maxStops - (long)MaxStopsPerFilter * Math.Max(blurs, 1) - itemCount;

    /// <summary>Adds a filter without its texture.</summary>
    /// <returns>Its index.</returns>
    public int Add(in GpuFilter filter) => Add(Unsafe.BitCast<GpuFilter, GpuPaint>(filter));

    /// <summary>Adds the last step of a filter, which has the colors of the target.</summary>
    /// <param name="filter">The filter without its stops.</param>
    /// <param name="matrix">What changes the colors, or null.</param>
    /// <param name="isLuminanceMask">Whether the alpha is multiplied by the brightness after that.</param>
    /// <param name="color">What the target gets where the layer is opaque, or null for the colors of the layer.</param>
    /// <param name="conversion">The steps from the numbers of the layer to the ones of the target.</param>
    /// <returns>Its index.</returns>
    public int AddLastStep(GpuFilter filter, ColorMatrix? matrix, bool isLuminanceMask, Vector4? color, GpuFilterColors conversion)
    {
        filter.FirstStop = (uint)Stops.Count;
        if (matrix is { } rows)
        {
            filter.Count |= (uint)GpuFilterColors.Matrix;
            AddRow(rows.Red);
            AddRow(rows.Green);
            AddRow(rows.Blue);
            AddRow(rows.Alpha);
            AddRow(rows.Constants);
        }
        filter.Count |= (uint)(isLuminanceMask ? GpuFilterColors.LuminanceMask : GpuFilterColors.None) | (uint)conversion;
        if (color is { } value)
        {
            filter.Count |= (uint)GpuFilterColors.OneColor;
            Stops.Add(new(value, 0));
        }
        return Add(filter);

        void AddRow(Vector4 row) => Stops.Add(new(Vector4.Clamp(row, new(-MaxFactor), new(MaxFactor)), 0));
    }

    /// <summary>Adds the program of a pass of a <see cref="FilterPlan"/>.</summary>
    /// <param name="program">Its items.</param>
    /// <returns>The first stop.</returns>
    public int AddProgram(ReadOnlySpan<GpuGradientStop> program)
    {
        var first = Stops.Count;
        foreach (ref readonly var item in program)
        {
            Stops.Add(item);
        }
        return first;
    }

    /// <summary>Adds the taps of a blur, or finds the same ones.</summary>
    /// <param name="step">The blur of the rows or of the columns.</param>
    /// <returns>The first stop, and the number of taps.</returns>
    public (int First, int Count) AddTaps(in FilterStep step)
    {
        // Without a slope, the rows and the columns have the same taps.
        var isSlantedRow = step.Blur.Slope != 0 && step.Kind == FilterStepKind.BlurRows;
        if (_firstTaps.TryGetValue((step.Blur, isSlantedRow), out var result))
        {
            return result;
        }
        result = (Stops.Count, step.Blur.Slope == 0 ? AddStraightTaps(step.Blur.Variance) : AddSlantedTaps(step.Blur, isSlantedRow));
        _firstTaps.Add((step.Blur, isSlantedRow), result);
        return result;
    }

    private int AddStraightTaps(double variance)
    {
        Span<(float Offset, float Weight)> taps = stackalloc (float, float)[BlurFormula.MaxTaps];
        var count = BlurFormula.GetTaps(variance, taps);
        foreach (var (offset, weight) in taps[..count])
        {
            Stops.Add(new(new(offset, offset, weight, 0), 0));
        }
        return count;
    }

    private int AddSlantedTaps(BlurPass blur, bool isRow)
    {
        Span<(float Along, float Across, float Weight)> taps = stackalloc (float, float, float)[BlurFormula.MaxSlantedTaps];
        var count = BlurFormula.GetSlantedTaps(blur, taps);
        foreach (var (along, across, weight) in taps[..count])
        {
            Stops.Add(new(isRow ? new(along, across, weight, 0) : new(across, along, weight, 0), 0));
        }
        return count;
    }

    /// <summary>Adds the taps that halve the size of a picture, or finds them.</summary>
    /// <returns>The first stop, and the number of taps.</returns>
    public (int First, int Count) AddTapsToHalve()
    {
        var key = (new BlurPass(-1, 0), false); // No blur has a negative variance
        if (_firstTaps.TryGetValue(key, out var result))
        {
            return result;
        }
        result = (Stops.Count, 2);
        // Between two pixels, so that they get 1 and 3 eighths.
        Stops.Add(new(new(0.75f, 0.75f, 0.25f, 0), 0));
        Stops.Add(new(new(0.75f, -0.75f, 0.25f, 0), 0));
        _firstTaps.Add(key, result);
        return result;
    }
}
