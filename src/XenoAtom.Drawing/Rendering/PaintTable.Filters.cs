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
    private const int MaxStopsPerFilter = 2 + 2 * BlurFormula.MaxTaps + 6;

    // A product with the numbers of a layer stays finite in the shader.
    private const float MaxFactor = 1e20f;

    // The first stop and the number of taps for the variance of a blur. Many layers can have the same one.
    private UnsafeDictionary<double, (int First, int Count)> _firstTaps = new();

    /// <summary>Gets whether there is a place for a filter with some steps.</summary>
    public bool HasPlaceForFilter(int steps) => !_hasNoPlace && _paints.Count <= _maxCount - steps && Stops.Count <= _maxStops - MaxStopsPerFilter;

    /// <summary>Adds a filter without its texture.</summary>
    /// <returns>Its index.</returns>
    public int Add(in GpuFilter filter) => Add(Unsafe.BitCast<GpuFilter, GpuPaint>(filter));

    /// <summary>Adds the last step of a filter, which has the colors of the target.</summary>
    /// <param name="filter">The filter without its stops.</param>
    /// <param name="matrix">What changes the colors, or null.</param>
    /// <param name="isLuminanceMask">Whether the alpha is multiplied by the brightness after that.</param>
    /// <param name="color">What the target gets where the layer is opaque, or null for the colors of the layer.</param>
    /// <returns>Its index.</returns>
    public int AddLastStep(GpuFilter filter, ColorMatrix? matrix, bool isLuminanceMask, Vector4? color)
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
        filter.Count |= (uint)(isLuminanceMask ? GpuFilterColors.LuminanceMask : GpuFilterColors.None);
        if (color is { } value)
        {
            filter.Count |= (uint)GpuFilterColors.OneColor;
            Stops.Add(new(value, 0));
        }
        return Add(filter);

        void AddRow(Vector4 row) => Stops.Add(new(Vector4.Clamp(row, new(-MaxFactor), new(MaxFactor)), 0));
    }

    /// <summary>Adds the taps of a blur, or finds the same ones.</summary>
    /// <param name="variance">The variance of the blur, in pixels that are read.</param>
    /// <returns>The first stop, and the number of taps.</returns>
    public (int First, int Count) AddTaps(double variance)
    {
        if (_firstTaps.TryGetValue(variance, out var result))
        {
            return result;
        }
        Span<(float Offset, float Weight)> taps = stackalloc (float, float)[BlurFormula.MaxTaps];
        result = (Stops.Count, BlurFormula.GetTaps(variance, taps));
        foreach (var (offset, weight) in taps[..result.Count])
        {
            Stops.Add(new(new(offset, offset, weight, 0), 0));
        }
        _firstTaps.Add(variance, result);
        return result;
    }

    /// <summary>Adds the taps that halve the size of a picture, or finds them.</summary>
    /// <returns>The first stop, and the number of taps.</returns>
    public (int First, int Count) AddTapsToHalve()
    {
        const double key = -1; // No blur has a negative variance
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
