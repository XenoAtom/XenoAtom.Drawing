// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>How far outside of the bounds of a picture or of a layer the pixels can be that show something of it, because of the clips in it.</summary>
/// <remarks>
/// <para>
/// The bounds are around what each shape and its clip have in common. A pixel that touches an edge of both shows a part of the shape, even if it does not touch
/// this common part. If a matrix turns the edges, such a pixel can be outside of the bounds: the smaller the angle between the edges, the farther.
/// </para>
/// <para>
/// This depends on the size of a pixel, which only a renderer knows. So it is a matrix without a unit: from how far a pixel reaches along the two axes of the
/// content, it gives how far such pixels are outside of the bounds.
/// </para>
/// <para>
/// It says nothing about a shape and a clip that have nothing in common. A recorder leaves such a shape out, also if both touch the same pixel.
/// </para>
/// </remarks>
/// <param name="XX">Along x, for each unit that a pixel reaches along x. It is 0 if the content has no clip, and at least 1 if it has one.</param>
/// <param name="XY">Along x, for each unit that a pixel reaches along y.</param>
/// <param name="YX">Along y, for each unit that a pixel reaches along x.</param>
/// <param name="YY">Along y, for each unit that a pixel reaches along y.</param>
internal readonly record struct ClipReach(float XX, float XY, float YX, float YY)
{
    // From an edge to the middle of a pixel that touches it: half of its diagonal, or three standard deviations of the blur that a shadow adds for it.
    internal const double ReachOfPixel = 0.8661;

    /// <summary>Gets the reach of content with clips, if no matrix turns or slants a part of it.</summary>
    public static ClipReach OfClip => new(1, 0, 0, 1);

    /// <summary>Gets the reach of content that has the parts of two others.</summary>
    public static ClipReach Union(ClipReach a, ClipReach b)
        => new(Math.Max(a.XX, b.XX), Math.Max(a.XY, b.XY), Math.Max(a.YX, b.YX), Math.Max(a.YY, b.YY));

    /// <summary>Gets the reach in another space.</summary>
    /// <param name="matrix">Moves the content to that space.</param>
    public ClipReach Transform(in Matrix3x2F64 matrix) => XX == 0 ? default : TransformContent(matrix);

    private ClipReach TransformContent(in Matrix3x2F64 matrix)
    {
        if (!matrix.TryInvert(out var inverse))
        {
            return default; // Nothing of it can be seen
        }

        // The reach of a pixel comes back to the content, and what this gives goes to the other space.
        double reachX = Math.Abs(inverse.M11), reachXOfY = Math.Abs(inverse.M21), reachYOfX = Math.Abs(inverse.M12), reachY = Math.Abs(inverse.M22);
        double xx = XX * reachX + XY * reachYOfX, xy = XX * reachXOfY + XY * reachY, yx = YX * reachX + YY * reachYOfX, yy = YX * reachXOfY + YY * reachY;
        double m11 = Math.Abs(matrix.M11), m12 = Math.Abs(matrix.M12), m21 = Math.Abs(matrix.M21), m22 = Math.Abs(matrix.M22);
        return new((float)(m11 * xx + m21 * yx), (float)(m11 * xy + m21 * yy), (float)(m12 * xx + m22 * yx), (float)(m12 * xy + m22 * yy));
    }

    /// <summary>Gets a rectangle around all pixels that show something of the content. What steps in it show beside its bounds comes on top of that.</summary>
    /// <param name="bounds">The bounds of the content.</param>
    /// <param name="matrix">Moves the content to pixels.</param>
    public RectF64 GetPixels(RectF64 bounds, in Matrix3x2F64 matrix) => matrix.TransformBounds(AddTo(bounds, matrix));

    /// <summary>Adds the reach to the bounds of the content.</summary>
    /// <param name="bounds">The bounds.</param>
    /// <param name="matrix">Moves the content to pixels.</param>
    /// <returns>A rectangle around the middle of each pixel that shows something. If no edge is turned, the pixels that the bounds touch are enough.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public RectF64 AddTo(RectF64 bounds, in Matrix3x2F64 matrix) => XX == 0 || (XY == 0 && YX == 0 && matrix.IsAxisAligned) ? bounds : AddToTurned(bounds, matrix);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private RectF64 AddToTurned(RectF64 bounds, in Matrix3x2F64 matrix)
    {
        if (bounds.IsEmpty || !matrix.TryInvert(out var inverse))
        {
            return bounds;
        }
        double pixelX = ReachOfPixel * double.Hypot(inverse.M11, inverse.M21), pixelY = ReachOfPixel * double.Hypot(inverse.M12, inverse.M22);
        double x = XX * pixelX + XY * pixelY, y = YX * pixelX + YY * pixelY;
        return double.IsFinite(x) && double.IsFinite(y) ? bounds.Inflate(new InsetsF64(x, y)) : bounds;
    }
}
