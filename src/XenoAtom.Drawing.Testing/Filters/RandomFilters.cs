// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Testing.Filters;

/// <summary>Creates graphs with random steps.</summary>
public static class RandomFilters
{
    /// <summary>Creates a graph.</summary>
    /// <param name="next">Gives numbers from 0 to 1.</param>
    /// <param name="maxSteps">The most steps. There is at least one.</param>
    /// <param name="maxBlur">The most that a step blurs, or 0 for shadows without a blur and no other blurs.</param>
    /// <param name="maxOffset">How far a shadow can be from its picture.</param>
    public static LayerFilter Create(Func<double> next, int maxSteps, double maxBlur, double maxOffset)
    {
        var filter = LayerFilter.Source;
        for (var count = 1 + (int)(next() * maxSteps); count > 0; count--)
        {
            BlendSpace? space = (int)(next() * 3) switch { 0 => BlendSpace.Linear, 1 => BlendSpace.EncodedSrgb, _ => null };
            filter = (int)(next() * 5) switch
            {
                0 when maxBlur > 0 => new BlurFilter(NextBlur()) { Input = filter, Space = space, Edges = (ImageTile)(int)(next() * 4) }, // In a layer, they have no effect
                0 or 1 or 2 => new ColorMatrixFilter(NextMatrix()) { Input = filter, Space = space },
                _ => new DropShadowFilter(new(NextOffset(), NextOffset()), NextBlur(), Color.FromSrgbF32((float)next(), (float)next(), (float)next(), (float)(0.3 + 0.7 * next()))) { Input = filter, Space = space },
            };
        }
        return filter;

        // Often the same length in both directions, and sometimes none
        SizeF64 NextBlur()
        {
            var (width, height) = (NextLength(), NextLength());
            return next() < 0.6 ? new(width, width) : new(width, height);
        }

        double NextLength() => maxBlur == 0 || next() < 0.15 ? 0 : Math.Exp(next() * Math.Log(maxBlur + 1)) - 0.5;

        double NextOffset() => next() < 0.5 ? Math.Round((next() * 2 - 1) * maxOffset) : (next() * 2 - 1) * maxOffset;

        ColorMatrix NextMatrix() => (int)(next() * 9) switch
        {
            0 => ColorMatrix.CreateBrightness(0.5 + next() * 0.8),
            1 => ColorMatrix.CreateContrast(0.4 + next()),
            2 => ColorMatrix.CreateHueRotation(next() * 360),
            3 => ColorMatrix.CreateSaturation(next() * 2),
            4 => ColorMatrix.CreateSepia(next()),
            5 => ColorMatrix.CreateInversion(next()),
            6 => ColorMatrix.CreateOpacity(0.5 + next() * 0.5),
            7 => new(new(0.8f, 0.1f, 0, 0.1f), new(0.1f, 0.7f, 0.1f, 0), new(0, 0.2f, 0.8f, 0), new(0.1f, 0.2f, 0, 0.7f), new(0.05f, 0, 0.1f, 0)), // It reads the alpha, and makes one
            _ => new(Vector4.UnitX, Vector4.UnitY, Vector4.UnitZ, new(0, 0, 0, 0.8f), new(0, 0.05f, 0.1f, (float)next() * 0.2f)), // It gives a color to what is empty
        };
    }
}
