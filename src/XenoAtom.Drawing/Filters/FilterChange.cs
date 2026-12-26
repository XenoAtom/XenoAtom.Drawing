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
/// frame, and nothing is allocated. If several changes are for the same step, the last one counts.
/// </para>
/// <para>What cannot change this way are the steps themselves, what they read, and their <see cref="LayerFilter.Space"/>. This needs another graph.</para>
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

    /// <summary>Gets the step that gets other numbers, or <see langword="null"/> for the default value, which is no change.</summary>
    public LayerFilter? Step => _step;

    /// <summary>The numbers in the order of <see cref="LayerFilter.CopyNumbers"/>.</summary>
    [UnscopedRef]
    internal ReadOnlySpan<double> Numbers => ((ReadOnlySpan<double>)_numbers)[..(_step?.NumberCount ?? 0)];

    /// <inheritdoc />
    public bool Equals(FilterChange other)
        => ReferenceEquals(_step, other._step) && MemoryMarshal.Cast<double, long>(Numbers).SequenceEqual(MemoryMarshal.Cast<double, long>(other.Numbers));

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
