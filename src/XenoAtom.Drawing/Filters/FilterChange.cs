// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>Other numbers for a step of a <see cref="LayerFilter"/>, in one layer. The step itself says which numbers they replace.</summary>
/// <remarks>
/// <para>
/// <see cref="PictureRecorder.Layer(in LayerOptions, ReadOnlySpan{FilterChange})"/> copies them, so a graph can stay while a blur or a color moves in each
/// frame, and nothing is allocated. If several changes are for the same numbers of a step, the last one counts.
/// </para>
/// <para>
/// What cannot change this way are the steps themselves, what they read, their <see cref="LayerFilter.BlendSpace"/>, curves, and the table of a convolution. This needs another graph.
/// </para>
/// </remarks>
/// <example>
/// A blur that grows, with a time from 0 to 1:
/// <code>
/// var blur = new BlurFilter(0); // Kept for all frames
/// var time = 0.25;
/// using (recorder.Layer(new LayerOptions { Filter = blur }, [new FilterChange(blur, 32 * time)]))
/// {
///     recorder.FillEllipse(new RectF64(0, 0, 100, 100), Colors.Teal);
/// }
/// </code>
/// </example>
public readonly struct FilterChange : IEquatable<FilterChange>
{
    private readonly LayerFilter? _step;
    private readonly NumberArray _numbers;
    private readonly bool _isRegion;

    /// <summary>Gives a step another <see cref="LayerFilter.Region"/>.</summary>
    /// <param name="step">The step. It has a region.</param>
    /// <param name="region">Where it has a result, in the space of the layer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    /// <exception cref="ArgumentException">The step has no region.</exception>
    public FilterChange(LayerFilter step, RectF64 region)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step.Region is null)
        {
            throw new ArgumentException("A change can only move a region that the step already has.", nameof(step));
        }
        (_step, _isRegion) = (step, true);
        (_numbers[0], _numbers[1], _numbers[2], _numbers[3]) = (region.Left, region.Top, region.Right, region.Bottom);
    }

    /// <summary>Gives a blur another length, which is the same in all directions.</summary>
    /// <param name="step">The step.</param>
    /// <param name="blur"><inheritdoc cref="BlurFilter(double)" path="/param[@name='blur']"/></param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(BlurFilter step, double blur) : this(step, new SizeF64(blur, blur))
    {
    }

    /// <summary>Gives a blur other lengths.</summary>
    /// <param name="step">The step.</param>
    /// <param name="blur">How soft the picture becomes from left to right, and from top to bottom.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(BlurFilter step, SizeF64 blur)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        (_numbers[0], _numbers[1]) = (blur.Width, blur.Height);
    }

    /// <summary>Gives a step another matrix.</summary>
    /// <param name="step">The step.</param>
    /// <param name="matrix">What makes the new colors.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(ColorMatrixFilter step, in ColorMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        matrix.CopyTo(_numbers);
    }

    /// <summary>Gives a shadow other numbers, and a blur that is the same in all directions.</summary>
    /// <param name="step">The step.</param>
    /// <param name="offset">How far the shadow is from the picture, in the space of the layer.</param>
    /// <param name="blur">How soft the shadow is.</param>
    /// <param name="color">The color of the shadow.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(DropShadowFilter step, SizeF64 offset, double blur, Color color) : this(step, offset, new SizeF64(blur, blur), color)
    {
    }

    /// <summary>Gives a shadow other numbers.</summary>
    /// <param name="step">The step.</param>
    /// <param name="offset">How far the shadow is from the picture, in the space of the layer.</param>
    /// <param name="blur">How soft the shadow is from left to right, and from top to bottom.</param>
    /// <param name="color">The color of the shadow.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(DropShadowFilter step, SizeF64 offset, SizeF64 blur, Color color)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        DropShadowFilter.CopyNumbers(offset, blur, color, _numbers);
    }

    /// <summary>Gives a step another offset.</summary>
    /// <param name="step">The step.</param>
    /// <param name="offset">How far the picture moves, in the space of the layer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(OffsetFilter step, SizeF64 offset)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        (_numbers[0], _numbers[1]) = (offset.Width, offset.Height);
    }

    /// <summary>Gives a step another color.</summary>
    /// <param name="step">The step.</param>
    /// <param name="color">The color.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(FloodFilter step, Color color)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        FloodFilter.CopyNumbers(color, _numbers);
    }

    /// <summary>Gives a step another formula.</summary>
    /// <param name="step">The step.</param>
    /// <param name="k1">The factor of the product of both pictures.</param>
    /// <param name="k2">The factor of <see cref="ArithmeticFilter.Input"/>.</param>
    /// <param name="k3">The factor of <see cref="ArithmeticFilter.Below"/>.</param>
    /// <param name="k4">What is added to all pixels.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(ArithmeticFilter step, double k1, double k2, double k3, double k4)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        (_numbers[0], _numbers[1], _numbers[2], _numbers[3]) = (k1, k2, k3, k4);
    }

    /// <summary>Gives a step another radius.</summary>
    /// <param name="step">The step.</param>
    /// <param name="radius">How far the rectangle goes to the left and to the right of a pixel, and up and down, in the space of the layer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(MorphologyFilter step, SizeF64 radius)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        (_numbers[0], _numbers[1]) = (radius.Width, radius.Height);
    }

    /// <summary>Gives a noise another frequency.</summary>
    /// <param name="step">The step.</param>
    /// <param name="frequency">How many waves a unit of the layer has from left to right, and from top to bottom.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(NoiseFilter step, SizeF64 frequency)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        (_numbers[0], _numbers[1]) = (frequency.Width, frequency.Height);
    }

    /// <summary>Gives a step another scale.</summary>
    /// <param name="step">The step.</param>
    /// <param name="scale">What the colors of the map are multiplied by, in the space of the layer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(DisplacementFilter step, double scale)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        _numbers[0] = scale;
    }

    /// <summary>Gives a step another light.</summary>
    /// <param name="step">The step.</param>
    /// <param name="light">Where the light comes from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(DiffuseLightFilter step, LightSource light)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        light.CopyTo(_numbers);
    }

    /// <summary>Gives a step another light.</summary>
    /// <param name="step">The step.</param>
    /// <param name="light">Where the light comes from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="step"/> is null.</exception>
    public FilterChange(SpecularLightFilter step, LightSource light)
    {
        ArgumentNullException.ThrowIfNull(step);
        _step = step;
        light.CopyTo(_numbers);
    }

    /// <summary>Gets the step that gets other numbers, or <see langword="null"/> for the default value, which is no change.</summary>
    public LayerFilter? Step => _step;

    /// <summary>Whether the numbers are the ones of its <see cref="LayerFilter.Region"/>.</summary>
    public bool IsRegion => _isRegion;

    internal FilterChange(LayerFilter step, bool isRegion, ReadOnlySpan<double> numbers)
    {
        (_step, _isRegion) = (step, isRegion);
        numbers.CopyTo(_numbers);
    }

    /// <summary>Gets the new region.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new region.</exception>
    public RectF64 GetRegion()
        => _isRegion ? new(_numbers[0], _numbers[1], _numbers[2], _numbers[3]) : throw WrongChange();

    /// <summary>Gets the new color matrix.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new color matrix.</exception>
    public ColorMatrix GetMatrix()
        => !_isRegion && _step is ColorMatrixFilter ? new(Numbers) : throw WrongChange();

    /// <summary>Gets the new lengths of a blur or drop shadow.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new lengths of a blur or drop shadow.</exception>
    public SizeF64 GetBlur()
        => !_isRegion && _step is BlurFilter or DropShadowFilter ? _step is BlurFilter ? new(_numbers[0], _numbers[1]) : new(_numbers[2], _numbers[3]) : throw WrongChange();

    /// <summary>Gets the new offset of an offset or drop shadow.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new offset of an offset or drop shadow.</exception>
    public SizeF64 GetOffset()
        => !_isRegion && _step is OffsetFilter or DropShadowFilter ? new(_numbers[0], _numbers[1]) : throw WrongChange();

    /// <summary>Gets the new color of a flood or drop shadow.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new color of a flood or drop shadow.</exception>
    public Color GetColor()
    {
        if (_isRegion || _step is not (FloodFilter or DropShadowFilter))
        {
            throw WrongChange();
        }
        var values = Numbers[^4..];
        return Color.FromLinear((float)values[0], (float)values[1], (float)values[2], (float)values[3]);
    }

    /// <summary>Gets the four new factors of an arithmetic step.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the four new factors of an arithmetic step.</exception>
    public (double K1, double K2, double K3, double K4) GetFactors()
        => !_isRegion && _step is ArithmeticFilter ? (_numbers[0], _numbers[1], _numbers[2], _numbers[3]) : throw WrongChange();

    /// <summary>Gets the new radius of a morphology step.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new radius of a morphology step.</exception>
    public SizeF64 GetRadius()
        => !_isRegion && _step is MorphologyFilter ? new(_numbers[0], _numbers[1]) : throw WrongChange();

    /// <summary>Gets the new frequencies of a noise.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new frequencies of a noise.</exception>
    public SizeF64 GetFrequency()
        => !_isRegion && _step is NoiseFilter ? new(_numbers[0], _numbers[1]) : throw WrongChange();

    /// <summary>Gets the new scale of a displacement map.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new scale of a displacement map.</exception>
    public double GetScale()
        => !_isRegion && _step is DisplacementFilter ? _numbers[0] : throw WrongChange();

    /// <summary>Gets the new light of a diffuse or specular step.</summary>
    /// <exception cref="InvalidOperationException">The change does not give the new light of a diffuse or specular step.</exception>
    public LightSource GetLight()
        => !_isRegion && _step is DiffuseLightFilter or SpecularLightFilter ? LightSource.FromNumbers(Numbers) : throw WrongChange();

    private static InvalidOperationException WrongChange() => new("This filter change does not have the requested value.");

    /// <summary>The numbers in the order of <see cref="LayerFilter.CopyNumbers"/>, or the edges of a region.</summary>
    [UnscopedRef]
    internal ReadOnlySpan<double> Numbers => ((ReadOnlySpan<double>)_numbers)[..(_isRegion ? 4 : _step?.NumberCount ?? 0)];

    /// <inheritdoc />
    public bool Equals(FilterChange other)
        => ReferenceEquals(_step, other._step) && _isRegion == other._isRegion && MemoryMarshal.Cast<double, long>(Numbers).SequenceEqual(MemoryMarshal.Cast<double, long>(other.Numbers));

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is FilterChange other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_step);
        hash.AddBytes(MemoryMarshal.AsBytes(Numbers));
        return hash.ToHashCode();
    }

    /// <summary>Compares two changes.</summary>
    /// <param name="left">The first change.</param>
    /// <param name="right">The second change.</param>
    /// <returns><c>true</c> if both give the same numbers to the same step.</returns>
    public static bool operator ==(in FilterChange left, in FilterChange right) => left.Equals(right);

    /// <summary>Compares two changes.</summary>
    /// <param name="left">The first change.</param>
    /// <param name="right">The second change.</param>
    /// <returns><c>true</c> if the step or a number differs.</returns>
    public static bool operator !=(in FilterChange left, in FilterChange right) => !left.Equals(right);

    // The most numbers of a step: the ones of a color matrix.
    [InlineArray(ColorMatrix.Length)]
    private struct NumberArray
    {
        private double _first;
    }
}
