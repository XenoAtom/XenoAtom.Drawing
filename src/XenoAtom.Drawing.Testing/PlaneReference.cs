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
/// <param name="ZScale">Local magnitude scale of <paramref name="Z"/> for coplanar tie tolerance.</param>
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
    private const double CoplanarTolerance = 1e-13;

    /// <summary>
    /// Intersects the screen ray at <c>(x, y)</c> with a single plane in <see cref="double"/>.
    /// Uses half-open <see cref="RectF64.Contains(PointF64)"/> semantics (left and top edges included, right and bottom excluded).
    /// </summary>
    public static bool TryIntersect(in ReferencePlane plane, int planeIndex, double x, double y, out ReferencePlaneHit hit)
    {
        hit = default;
        if (!plane.Bounds.IsFinite || plane.Bounds.IsEmpty || !plane.Transform.IsFinite || !double.IsFinite(x) || !double.IsFinite(y))
        {
            return false;
        }

        // Normalize extreme or subnormal projective matrices identically to PlaneSpace so wMin and solves agree on subnormals.
        var m = NormalizeMatrix(plane.Transform);

        // Solve (M11 - x*M14)*u + (M21 - x*M24)*v = x*M44 - M41 and (M12 - y*M14)*u + (M22 - y*M24)*v = y*M44 - M42.
        double a11 = m.M11 - x * m.M14, a12 = m.M21 - x * m.M24, b1 = x * m.M44 - m.M41;
        double a21 = m.M12 - y * m.M14, a22 = m.M22 - y * m.M24, b2 = y * m.M44 - m.M42;

        if (!double.IsFinite(a11) || !double.IsFinite(a12) || !double.IsFinite(b1)
            || !double.IsFinite(a21) || !double.IsFinite(a22) || !double.IsFinite(b2))
        {
            return false;
        }

        // Scale each row by its LHS entries only (not RHS b1/b2) so extreme scales like 2^-600 never underflow det.
        var r1 = Math.Max(Math.Abs(a11), Math.Abs(a12));
        var r2 = Math.Max(Math.Abs(a21), Math.Abs(a22));
        if (r1 == 0 || r2 == 0)
        {
            return false;
        }

        var e1 = Math.Clamp(Math.ILogB(r1), -1022, 1022);
        var e2 = Math.Clamp(Math.ILogB(r2), -1022, 1022);
        double m11 = Math.ScaleB(a11, -e1), m12 = Math.ScaleB(a12, -e1);
        double m21 = Math.ScaleB(a21, -e2), m22 = Math.ScaleB(a22, -e2);

        var p = m11 * m22;
        var q = m12 * m21;
        var det = p - q;
        if (!(Math.Abs(det) > (Math.Abs(p) + Math.Abs(q)) * SingularTolerance))
        {
            return false;
        }

        double u, v;
        if (b1 == 0 && b2 == 0)
        {
            u = 0;
            v = 0;
        }
        else
        {
            var er1 = b1 == 0 ? int.MinValue : Math.ILogB(b1) - e1;
            var er2 = b2 == 0 ? int.MinValue : Math.ILogB(b2) - e2;
            var commonExp = Math.Max(er1, er2);
            var k1 = b1 == 0 ? 0 : Math.ScaleB(b1, -(e1 + commonExp));
            var k2 = b2 == 0 ? 0 : Math.ScaleB(b2, -(e2 + commonExp));
            u = Math.ScaleB((k1 * m22 - m12 * k2) / det, commonExp);
            v = Math.ScaleB((m11 * k2 - k1 * m21) / det, commonExp);
        }

        if (!double.IsFinite(u) || !double.IsFinite(v))
        {
            return false;
        }

        if (!plane.Bounds.Contains(new PointF64(u, v)))
        {
            return false;
        }

        var (_, _, zHom, w) = m.Transform(new PointF64(u, v));
        if (!double.IsFinite(zHom) || !double.IsFinite(w) || w <= 0)
        {
            return false;
        }

        // Match the homogeneous w > 0 clip threshold relative to the normalized quad's maximum positive w.
        var b = plane.Bounds;
        var maxW = Math.Max(
            Math.Max(EvalLine(m.M14, m.M24, m.M44, b.Left, b.Top), EvalLine(m.M14, m.M24, m.M44, b.Right, b.Top)),
            Math.Max(EvalLine(m.M14, m.M24, m.M44, b.Right, b.Bottom), EvalLine(m.M14, m.M24, m.M44, b.Left, b.Bottom)));
        if (!double.IsFinite(maxW) || !(maxW > 0) || w < Math.Max(maxW * MinWRatio, double.Epsilon))
        {
            return false;
        }

        // Transform the local normal (0, 0, 1, 0)^T via M^-1: its z-component is inv.M33 = det(H) / det(M).
        // Where M has no inverse (depth collapsed, e.g. scaleZ(0)), fall back to screen-space orientation det < 0.
        var isBackFacing = m.TryInvert(out var inv) ? inv.M33 < 0 : det < 0;
        if (plane.IsBackHidden && isBackFacing)
        {
            return false;
        }

        var z = zHom / w;
        if (!double.IsFinite(z))
        {
            return false;
        }

        // Measure ZScale around the local rectangle center so a large translated offset (e.g. u = 2^40) does not inflate tolerance.
        var du = u - (b.Left + b.Right) * 0.5;
        var dv = v - (b.Top + b.Bottom) * 0.5;
        var zScale = Math.Max(Math.Abs(z), (Math.Abs(du * m.M13) + Math.Abs(dv * m.M23)) / w);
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

    private static Matrix4x4F64 NormalizeMatrix(in Matrix4x4F64 m)
    {
        var max = Math.Max(
            Math.Max(MaxAbs4(m.M11, m.M12, m.M13, m.M14), MaxAbs4(m.M21, m.M22, m.M23, m.M24)),
            Math.Max(MaxAbs4(m.M31, m.M32, m.M33, m.M34), MaxAbs4(m.M41, m.M42, m.M43, m.M44)));
        if (max == 0 || (max >= Math.ScaleB(1.0, -500) && max <= Math.ScaleB(1.0, 500)))
        {
            return m;
        }

        var scale = InvPowerOfTwo(max);
        return new(
            m.M11 * scale, m.M12 * scale, m.M13 * scale, m.M14 * scale,
            m.M21 * scale, m.M22 * scale, m.M23 * scale, m.M24 * scale,
            m.M31 * scale, m.M32 * scale, m.M33 * scale, m.M34 * scale,
            m.M41 * scale, m.M42 * scale, m.M43 * scale, m.M44 * scale);
    }

    private static double EvalLine(double a, double b, double c, double u, double v)
    {
        var au = a * u;
        var bv = b * v;
        double absAu = Math.Abs(au), absBv = Math.Abs(bv), absC = Math.Abs(c);
        if (absC <= absAu && absC <= absBv) return (au + bv) + c;
        if (absBv <= absAu) return (au + c) + bv;
        return (bv + c) + au;
    }

    private static double MaxAbs4(double a, double b, double c, double d)
        => Math.Max(Math.Max(Math.Abs(a), Math.Abs(b)), Math.Max(Math.Abs(c), Math.Abs(d)));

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
