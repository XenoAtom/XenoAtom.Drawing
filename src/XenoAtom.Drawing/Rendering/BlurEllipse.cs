// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How far a blur moves the light, in pixels. The blur of a layer is round, and a matrix makes an ellipse of it, which can lie across the pixels.</summary>
internal readonly struct BlurEllipse
{
    // With more, the ellipse is more than six times as long as wide. The blur along it would need too many taps, so it gets a little wider.
    private const double MaxCorrelation = 0.95;

    /// <summary>Creates an ellipse. Each number that is too large, or no number, gets the nearest one that a blur can have.</summary>
    /// <param name="x">The standard deviation from left to right.</param>
    /// <param name="y">The one from top to bottom.</param>
    /// <param name="correlation">How much of the light that moves to the right moves down too, from -1 to 1. With 0, the ellipse lies along the pixels.</param>
    public BlurEllipse(double x, double y, double correlation = 0)
    {
        (X, Y) = (Limit(x), Limit(y));
        Correlation = double.IsNaN(correlation) ? 0 : Math.Clamp(correlation, -MaxCorrelation, MaxCorrelation);
        if (Correlation != 0 && !BlurFormula.IsSlanted(this))
        {
            Correlation = 0; // From here on, nobody asks again. A blur along the pixels has fewer taps, so its picture is halved more often
        }

        // With more, hardly anything can be seen of a picture. But a matrix after the blur can still give a color to it.
        static double Limit(double deviation) => deviation <= BlurFormula.MaxDeviation ? deviation : BlurFormula.MaxDeviation;
    }

    /// <summary>Creates the ellipse of a round blur.</summary>
    /// <param name="deviation">The standard deviation in the space of the picture.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    public static BlurEllipse Create(double deviation, in Matrix3x2F64 matrix) => Create(new SizeF64(deviation, deviation), matrix);

    /// <summary>Creates the ellipse of a blur that has two lengths.</summary>
    /// <param name="deviations">The standard deviations along both axes of the picture. With 0, nothing moves in this direction.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    public static BlurEllipse Create(SizeF64 deviations, in Matrix3x2F64 matrix)
    {
        var (rightToRight, rightToDown) = (deviations.Width * matrix.M11, deviations.Width * matrix.M12);
        var (downToRight, downToDown) = (deviations.Height * matrix.M21, deviations.Height * matrix.M22);
        var (x, y) = (double.Hypot(rightToRight, downToRight), double.Hypot(rightToDown, downToDown));
        return new(x, y, rightToRight / x * (rightToDown / y) + downToRight / x * (downToDown / y));
    }

    /// <summary>Gets the standard deviation from left to right.</summary>
    public double X { get; }

    /// <summary>Gets the standard deviation from top to bottom.</summary>
    public double Y { get; }

    /// <summary>Gets how much of the light that moves to the right moves down too. A negative number means up. With 0, the ellipse lies along the pixels.</summary>
    public double Correlation { get; }
}
