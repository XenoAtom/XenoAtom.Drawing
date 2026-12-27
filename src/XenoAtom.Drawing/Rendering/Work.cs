// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>
/// What it costs to draw something, as three sums, so that a matrix can change it later. The unit is a pixel that is filled once with one color. It can be
/// infinite or NaN, which is more than any limit.
/// </summary>
/// <param name="Things">What costs the same at any size: commands, glyphs, edges and dashes.</param>
/// <param name="Lengths">What grows with the length of the lines.</param>
/// <param name="Areas">What grows with the number of the pixels.</param>
internal readonly record struct Work(double Things, double Lengths, double Areas)
{
    /// <summary>More than any limit.</summary>
    public static Work Endless => new(double.PositiveInfinity, 0, 0);

    /// <summary>Gets all three together, for something that is in the space of the pixels.</summary>
    public double Total => Things + Lengths + Areas;

    /// <summary>Adds what something else costs.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work operator +(in Work left, in Work right) => new(left.Things + right.Things, left.Lengths + right.Lengths, left.Areas + right.Areas);

    /// <summary>Gets what the same costs after a matrix has moved it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Work Transform(in Matrix3x2F64 matrix) => matrix.IsTranslation ? this : new(Things, Lengths * GetScale(matrix), Areas * Math.Abs(matrix.Determinant));

    /// <summary>Gets how much longer a matrix makes a line, at most.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double GetScale(in Matrix3x2F64 matrix)
    {
        double first = matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12, second = matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22;
        var product = matrix.M11 * matrix.M21 + matrix.M12 * matrix.M22;
        return Math.Sqrt((first + second + Math.Sqrt((first - second) * (first - second) + 4 * product * product)) * 0.5);
    }
}
