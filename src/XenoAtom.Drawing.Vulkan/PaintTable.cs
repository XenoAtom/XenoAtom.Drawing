// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The paints of a frame that are not one color, as the shaders read them. It knows no object of the GPU.</summary>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer.</param>
internal sealed class PaintTable(uint maxBufferSize)
{
    /// <summary>An image in nine parts has a paint for each, and one that says where they are.</summary>
    public const int PaintsOfParts = 10;

    // Larger numbers could overflow in the shader.
    private const double MaxValue = 1e30;

    // From here on, a repeated gradient counts its place again from 0, because a float has too few digits. That moves nothing.
    private const double MaxPlace = 1024;

    // The index is a float in a draw.
    private readonly int _maxCount = Math.Min((int)(maxBufferSize / (uint)Unsafe.SizeOf<GpuPaint>()), 1 << 24);

    /// <summary>Gets what the target of this frame gets.</summary>
    public GpuPaintTarget Target { get; private set; }

    /// <summary>What the shaders read.</summary>
    public UnsafeList<GpuPaint> Paints = new();

    /// <summary>Gets whether there is no place for another paint.</summary>
    public bool IsFull => Paints.Count >= _maxCount;

    /// <summary>Gets whether there is a place for an image in nine parts.</summary>
    public bool HasPlaceForParts => Paints.Count <= _maxCount - PaintsOfParts;

    /// <summary>Starts a frame.</summary>
    /// <param name="isEncoded">Whether the target gets the numbers of sRGB, and not linear light.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    public void Begin(bool isEncoded, bool isClipped)
    {
        Paints.Clear();
        Target = (isEncoded ? GpuPaintTarget.Encoded : 0) | (isClipped ? GpuPaintTarget.Clipped : 0);
    }

    /// <summary>Adds a paint.</summary>
    /// <param name="source">What has the colors.</param>
    /// <param name="matrix">Moves the space of the shape to pixels.</param>
    /// <returns>Its index.</returns>
    public int Add(PaintSource source, in Matrix3x2F64 matrix)
    {
        Paints.Add(source switch
        {
            LinearGradient gradient => Create(gradient, matrix),
            _ => throw new NotSupportedException($"The renderer does not know {source.GetType()}."),
        });
        return Paints.Count - 1;
    }

    private GpuPaint Create(LinearGradient gradient, in Matrix3x2F64 matrix)
    {
        // In the space of the paint, the gradient goes from (0, 0) to (1, 0).
        var way = gradient.End - gradient.Start;
        var toShape = new Matrix3x2F64(way.Width, way.Height, -way.Height, way.Width, gradient.Start.X, gradient.Start.Y);
        return Create(GpuPaintKind.LinearGradient, gradient, toShape, matrix);
    }

    private GpuPaint Create(GpuPaintKind kind, Gradient gradient, in Matrix3x2F64 toGradient, in Matrix3x2F64 matrix)
    {
        var space = gradient.Interpolation switch
        {
            ColorInterpolation.Srgb => GpuPaintSpace.Srgb,
            ColorInterpolation.Oklab => GpuPaintSpace.Oklab,
            _ => GpuPaintSpace.Linear,
        };
        var result = new GpuPaint
        {
            Flags = GpuPaint.CreateFlags(kind, gradient.Spread, space, Target),
            Start = gradient.StartValues,
            End = gradient.EndValues,
        };
        if (!(toGradient * gradient.Transform * matrix).TryInvert(out var toPaint) || !IsSmall(toPaint))
        {
            // Without a length, every place is behind the end. Nothing repeats there.
            result.Flags = GpuPaint.CreateFlags(kind, GradientSpread.Pad, space, Target);
            result.Offset = Vector2.One;
            return result;
        }

        var x = toPaint.M31;
        if (gradient.Spread != GradientSpread.Pad && Math.Abs(x) > MaxPlace)
        {
            x -= 2 * Math.Round(x * 0.5);
        }
        result.Matrix = new((float)toPaint.M11, (float)toPaint.M12, (float)toPaint.M21, (float)toPaint.M22);
        result.Offset = new((float)x, (float)toPaint.M32);
        return result;

        static bool IsSmall(in Matrix3x2F64 matrix)
            => Math.Abs(matrix.M11) < MaxValue && Math.Abs(matrix.M12) < MaxValue && Math.Abs(matrix.M21) < MaxValue && Math.Abs(matrix.M22) < MaxValue
               && Math.Abs(matrix.M31) < MaxValue && Math.Abs(matrix.M32) < MaxValue;
    }
}
