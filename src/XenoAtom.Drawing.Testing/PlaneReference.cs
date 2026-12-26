// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Testing;

/// <summary>One flat plane in space for <see cref="PlaneReference"/>.</summary>
/// <param name="Bounds">The bounded rectangle on the plane at <c>z = 0</c>.</param>
/// <param name="Transform">The 4×4 matrix from plane coordinates to target homogeneous coordinates.</param>
/// <param name="IsBackHidden">Whether the plane is hidden when its back face is shown.</param>
public readonly record struct ReferencePlane(RectF64 Bounds, Matrix4x4F64 Transform, bool IsBackHidden = false);

/// <summary>One ray hit against a <see cref="ReferencePlane"/> at a screen sample.</summary>
/// <param name="PlaneIndex">Zero-based index of the plane in the input span.</param>
/// <param name="U">Local x coordinate on the plane.</param>
/// <param name="V">Local y coordinate on the plane.</param>
/// <param name="Z">Projected depth <c>Z / W</c>. Larger values are closer to the viewer.</param>
/// <param name="W">Homogeneous <c>W</c> coordinate (strictly positive).</param>
/// <param name="IsBackFacing">Whether the back face of the plane was hit.</param>
/// <param name="ZScale">Uncancelled magnitude of the terms forming <paramref name="Z"/>, for relative coplanar tie tolerance.</param>
public readonly record struct ReferencePlaneHit(int PlaneIndex, double U, double V, double Z, double W, bool IsBackFacing, double ZScale = 0);

/// <summary>
/// Slow and exact ray-casting reference for flat planes in space: casts a ray in <see cref="double"/> for each of 16 × 16 samples
/// of a pixel against all planes directly from their 4×4 matrices, without clipping or splitting.
/// </summary>
public static class PlaneReference
{
    /// <summary>Number of subpixel samples along each axis of a pixel (16 × 16 = 256 samples per pixel).</summary>
    public const int SamplesPerAxis = 16;

    private const double MinWRatio = 1e-9;
    private const double SingularTolerance = 1.0 / (1L << 48);
    private const double CoplanarTolerance = 1e-11;

    /// <summary>
    /// Intersects the screen ray at <c>(x, y)</c> with a single plane in <see cref="double"/>.
    /// </summary>
    public static bool TryIntersect(in ReferencePlane plane, int planeIndex, double x, double y, out ReferencePlaneHit hit)
    {
        hit = default;
        if (!plane.Bounds.IsFinite || plane.Bounds.IsEmpty || !plane.Transform.IsFinite || !double.IsFinite(x) || !double.IsFinite(y))
        {
            return false;
        }

        // Solve (M11 - x*M14)*u + (M21 - x*M24)*v = x*M44 - M41 and (M12 - y*M14)*u + (M22 - y*M24)*v = y*M44 - M42.
        var m = plane.Transform;
        double a11 = m.M11 - x * m.M14, a12 = m.M21 - x * m.M24, b1 = x * m.M44 - m.M41;
        double a21 = m.M12 - y * m.M14, a22 = m.M22 - y * m.M24, b2 = y * m.M44 - m.M42;

        if (!double.IsFinite(a11) || !double.IsFinite(a12) || !double.IsFinite(b1)
            || !double.IsFinite(a21) || !double.IsFinite(a22) || !double.IsFinite(b2))
        {
            return false;
        }

        // Power-of-two row equilibration avoids overflow and underflow in the 2x2 solve.
        var r1 = Math.Max(Math.Abs(a11), Math.Max(Math.Abs(a12), Math.Abs(b1)));
        var r2 = Math.Max(Math.Abs(a21), Math.Max(Math.Abs(a22), Math.Abs(b2)));
        if (r1 == 0 || r2 == 0)
        {
            return false;
        }

        var s1 = InvPowerOfTwo(r1);
        var s2 = InvPowerOfTwo(r2);
        a11 *= s1; a12 *= s1; b1 *= s1;
        a21 *= s2; a22 *= s2; b2 *= s2;

        var p = a11 * a22;
        var q = a12 * a21;
        var det = p - q;
        if (!(Math.Abs(det) > (Math.Abs(p) + Math.Abs(q)) * SingularTolerance))
        {
            return false;
        }

        var u = (b1 * a22 - a12 * b2) / det;
        var v = (a11 * b2 - b1 * a21) / det;
        if (!double.IsFinite(u) || !double.IsFinite(v))
        {
            return false;
        }

        if (u < plane.Bounds.Left || u > plane.Bounds.Right || v < plane.Bounds.Top || v > plane.Bounds.Bottom)
        {
            return false;
        }

        var (_, _, zHom, w) = m.Transform(new PointF64(u, v));
        if (!double.IsFinite(zHom) || !double.IsFinite(w) || w <= 0)
        {
            return false;
        }

        // Match the homogeneous w > 0 clip threshold relative to the quad's maximum |w|.
        var b = plane.Bounds;
        var maxW = Math.Max(
            Math.Max(Math.Abs(m.Transform(new PointF64(b.Left, b.Top)).W), Math.Abs(m.Transform(new PointF64(b.Right, b.Top)).W)),
            Math.Max(Math.Abs(m.Transform(new PointF64(b.Right, b.Bottom)).W), Math.Abs(m.Transform(new PointF64(b.Left, b.Bottom)).W)));
        if (!double.IsFinite(maxW) || w < Math.Max(maxW * MinWRatio, double.Epsilon))
        {
            return false;
        }

        // Since det(H) = W * det (with s1, s2 > 0), the sign of det equals the screen-space orientation sign.
        var isBackFacing = det < 0;
        if (plane.IsBackHidden && isBackFacing)
        {
            return false;
        }

        var z = zHom / w;
        if (!double.IsFinite(z))
        {
            return false;
        }

        var zScale = (Math.Abs(u * m.M13) + Math.Abs(v * m.M23) + Math.Abs(m.M43)) / w;
        hit = new ReferencePlaneHit(planeIndex, u, v, z, w, isBackFacing, double.IsFinite(zScale) ? zScale : Math.Abs(z));
        return true;
    }

    /// <summary>
    /// Casts a ray at <c>(x, y)</c> against all planes and returns all hits sorted from back to front
    /// (ascending depth <see cref="ReferencePlaneHit.Z"/>, breaking coplanar ties by recording order).
    /// </summary>
    public static void GetHitsAtSample(ReadOnlySpan<ReferencePlane> planes, double x, double y, List<ReferencePlaneHit> hits)
    {
        hits.Clear();
        for (var i = 0; i < planes.Length; i++)
        {
            if (TryIntersect(planes[i], i, x, y, out var hit))
            {
                hits.Add(hit);
            }
        }

        // Insertion sort by depth with coplanar ties kept in recording order.
        for (var i = 1; i < hits.Count; i++)
        {
            var current = hits[i];
            var j = i - 1;
            while (j >= 0 && IsBehind(current, hits[j]))
            {
                hits[j + 1] = hits[j];
                j--;
            }
            hits[j + 1] = current;
        }
    }

    /// <summary>
    /// Renders a pixel rectangle by casting 16 × 16 rays per pixel in <see cref="double"/>, sampling each hit plane's color,
    /// compositing back to front in premultiplied linear light over <paramref name="background"/>, and averaging the 256 samples.
    /// </summary>
    public static Vector4D[,] Render(
        Rect32 pixels,
        ReadOnlySpan<ReferencePlane> planes,
        Func<int, double, double, Color> sampleColor,
        Color background)
    {
        ArgumentNullException.ThrowIfNull(sampleColor);
        var result = new Vector4D[pixels.Height, pixels.Width];
        var bgPremul = ToPremultiplied(background);
        var planeArray = planes.ToArray();
        const double invSamples = 1.0 / (SamplesPerAxis * SamplesPerAxis);
        const double step = 1.0 / SamplesPerAxis;

        Parallel.For(0, pixels.Height, row =>
        {
            var hits = new List<ReferencePlaneHit>(Math.Min(planeArray.Length, 32));
            var py = pixels.Top + row;
            for (var col = 0; col < pixels.Width; col++)
            {
                var px = pixels.Left + col;
                var accum = new Vector4D(0, 0, 0, 0);
                for (var sy = 0; sy < SamplesPerAxis; sy++)
                {
                    var y = py + (sy + 0.5) * step;
                    for (var sx = 0; sx < SamplesPerAxis; sx++)
                    {
                        var x = px + (sx + 0.5) * step;
                        GetHitsAtSample(planeArray, x, y, hits);
                        var sample = bgPremul;
                        for (var h = 0; h < hits.Count; h++)
                        {
                            var hit = hits[h];
                            var src = ToPremultiplied(sampleColor(hit.PlaneIndex, hit.U, hit.V));
                            var invAlpha = 1.0 - src.W;
                            sample = new Vector4D(
                                src.X + sample.X * invAlpha,
                                src.Y + sample.Y * invAlpha,
                                src.Z + sample.Z * invAlpha,
                                src.W + sample.W * invAlpha);
                        }
                        accum += sample;
                    }
                }
                result[row, col] = accum * invSamples;
            }
        });

        return result;
    }

    private static bool IsBehind(in ReferencePlaneHit candidate, in ReferencePlaneHit existing)
    {
        var diff = candidate.Z - existing.Z;
        var scale = Math.Max(Math.Max(Math.Abs(candidate.Z), Math.Abs(existing.Z)), Math.Max(candidate.ZScale, existing.ZScale));
        var eps = Math.Max(scale * CoplanarTolerance, double.Epsilon);
        if (Math.Abs(diff) <= eps)
        {
            return candidate.PlaneIndex < existing.PlaneIndex;
        }
        return diff < 0;
    }

    private static Vector4D ToPremultiplied(Color color)
    {
        double a = color.A;
        return new Vector4D(color.R * a, color.G * a, color.B * a, a);
    }

    private static double InvPowerOfTwo(double value)
    {
        var exponent = Math.Clamp(Math.ILogB(value), -1022, 1022);
        return BitConverter.Int64BitsToDouble((long)(1023 - exponent) << 52);
    }
}
