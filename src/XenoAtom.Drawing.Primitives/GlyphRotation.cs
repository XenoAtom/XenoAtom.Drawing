// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How one glyph of a <see cref="GlyphRun"/> is turned around its origin. The default is a glyph that is not turned.</summary>
public readonly record struct GlyphRotation
{
    // Both are 0 for a glyph that is not turned, so that it is equal to the default.
    private readonly double _sin;
    private readonly double _cos;

    /// <summary>Creates a rotation from an angle.</summary>
    /// <param name="radians">
    /// The angle. A positive one turns to the right on a screen, where y grows to the bottom. A glyph with an angle that is infinite or <c>NaN</c>
    /// is not drawn.
    /// </param>
    public GlyphRotation(double radians)
    {
        var (sin, cos) = Matrix3x2F64.SinCos(radians);
        (_sin, _cos) = sin == 0 && cos == 1 ? default : (sin, cos);
    }

    private GlyphRotation(double sin, double cos) => (_sin, _cos) = sin == 0 && cos > 0 ? default : (sin, cos);

    /// <summary>Gets the sine of the angle.</summary>
    public double Sin => _sin;

    /// <summary>Gets the cosine of the angle.</summary>
    public double Cos => IsIdentity ? 1 : _cos;

    /// <summary>Gets whether the glyph is not turned.</summary>
    public bool IsIdentity => _sin == 0 && _cos == 0;

    /// <summary>Creates the rotation of a glyph that stands on a line with a direction, such as the tangent of a curve.</summary>
    /// <remarks>The direction of an existing rotation keeps its sine and cosine to the last bit. The identity always has a positive zero sine.</remarks>
    /// <param name="direction">
    /// Where the line goes. Its length does not count. With a width and a height of 0, the glyph is not turned. With one that is infinite or
    /// <c>NaN</c>, it is not drawn.
    /// </param>
    public static GlyphRotation FromDirection(SizeF64 direction)
    {
        var longest = Math.Max(Math.Abs(direction.Width), Math.Abs(direction.Height));
        if (longest == 0)
        {
            return default;
        }

        // The squared length of a rounded unit vector can differ from 1 by two units in the last place.
        // Keep axes exact and never let a sine or cosine go beyond 1.
        if (longest <= 1 && direction.Width != 0 && direction.Height != 0)
        {
            const double tolerance = 2 * 2.2204460492503131e-16;
            var squared = direction.Width * direction.Width + direction.Height * direction.Height;
            if (Math.Abs(squared - 1) <= tolerance)
            {
                return new(direction.Height, direction.Width);
            }
        }

        // Without the first division, the squares of large and of small numbers have no place in a double.
        var (x, y) = (direction.Width / longest, direction.Height / longest);
        var length = Math.Sqrt(x * x + y * y);
        return new(y / length, x / length);
    }
}
