// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>A vertex in local plane coordinates <c>(u, v)</c> with the exact line equation of its outgoing edge.</summary>
internal readonly record struct PlaneLocalVertex(double U, double V, double EdgeA, double EdgeB, double EdgeC);

/// <summary>
/// The planned page of a visible plane: its visible pixel slice locked to the content grid, whole-pixel scale, mip level count,
/// and exact affine maps between plane local coordinates and page pixels.
/// </summary>
/// <param name="ContentBounds">The effective local bounds on the plane (including any turned-clip reach).</param>
/// <param name="VisibleLocal">The target-clipped local bounds.</param>
/// <param name="ScaleX">Whole-pixel aligned scale along local x.</param>
/// <param name="ScaleY">Whole-pixel aligned scale along local y.</param>
/// <param name="GridOffsetX">Start column in content pixels (locked to a multiple of <c>2^MaxLevel</c> when clipped).</param>
/// <param name="GridOffsetY">Start row in content pixels (locked to a multiple of <c>2^MaxLevel</c> when clipped).</param>
/// <param name="ContentWidth">Width in page pixels drawn with content (at most <paramref name="PageWidth"/>).</param>
/// <param name="ContentHeight">Height in page pixels drawn with content (at most <paramref name="PageHeight"/>).</param>
/// <param name="PageWidth">Total width of the page texture in pixels (a multiple of <c>2^MaxLevel</c> when <paramref name="MaxLevel"/> &gt; 0).</param>
/// <param name="PageHeight">Total height of the page texture in pixels (a multiple of <c>2^MaxLevel</c> when <paramref name="MaxLevel"/> &gt; 0).</param>
/// <param name="MaxLevel">Highest mip level needed for the visible polygon.</param>
/// <param name="ContentToPage">Affine map from plane local coordinates to page pixels.</param>
/// <param name="PageToLocal">Affine map from page pixels to plane local coordinates.</param>
/// <param name="IsScaleReduced">Whether the page scale was reduced to fit the size or pixel cap.</param>
internal readonly record struct PlanePagePlan(
    RectF64 ContentBounds,
    RectF64 VisibleLocal,
    double ScaleX,
    double ScaleY,
    long GridOffsetX,
    long GridOffsetY,
    int ContentWidth,
    int ContentHeight,
    int PageWidth,
    int PageHeight,
    int MaxLevel,
    Matrix3x2F64 ContentToPage,
    Matrix3x2F64 PageToLocal,
    bool IsScaleReduced);

/// <summary>
/// A 3×3 inverse homography from rebased target pixel coordinates <c>(x - OriginX, y - OriginY, 1)</c>
/// to page pixel homogeneous coordinates <c>(qu, qv, qw)</c>, normalized for float precision.
/// </summary>
internal readonly record struct PlaneHomography(
    float H00, float H01, float H02,
    float H10, float H11, float H12,
    float H20, float H21, float H22,
    float OriginX, float OriginY);

/// <summary>
/// Pure geometry and scale math shared by both renderers, <see cref="PlaneSpace"/>, and the recorder: clipping a plane to <c>w &gt; 0</c> and a target,
/// deriving the visible grid-locked page box and whole-pixel scale, computing the rebased 3×3 inverse homography, and projecting bounds.
/// All methods are stateless and allocate nothing.
/// </summary>
internal static class PlaneMath
{
    /// <summary>The maximum number of pixels in a single plane page (16 M, matching <see cref="PictureImage"/>).</summary>
    public const long MaxPagePixels = 16_777_216;

    /// <summary>The maximum width or height of a plane page in pixels.</summary>
    public const int DefaultMaxSide = 16_384;

    /// <summary>The maximum number of vertices produced when clipping a rectangle against 5 half-planes (4 + 5 = 9).</summary>
    public const int MaxClippedVertices = 16;

    internal const double MinWRatio = 1e-9;
    internal const double SingularTolerance = 1.0 / (1L << 48);
    private const long MaxGridPixels = 1L << 30;
    private const int MaxMipShift = 14;

    /// <summary>
    /// Gets whether the back face of a plane at <c>z = 0</c> faces the viewer under <paramref name="transform"/>, matching CSS <c>backface-visibility</c>.
    /// A mirror in z turns the normal around, so the sign of the 4×4 determinant flips the screen orientation <c>det(H)</c>.
    /// </summary>
    public static bool IsBackFacing(in Matrix4x4F64 transform)
    {
        if (!transform.IsFinite)
        {
            return false;
        }

        // Each row times a positive power of two: exact, and huge and tiny numbers keep their signs.
        ScaleRow(transform.M11, transform.M12, transform.M13, transform.M14, out var a1, out var a2, out var a3, out var a4);
        ScaleRow(transform.M21, transform.M22, transform.M23, transform.M24, out var b1, out var b2, out var b3, out var b4);
        ScaleRow(transform.M31, transform.M32, transform.M33, transform.M34, out var c1, out var c2, out var c3, out var c4);
        ScaleRow(transform.M41, transform.M42, transform.M43, transform.M44, out var d1, out var d2, out var d3, out var d4);

        double s12 = a1 * b2 - a2 * b1, s13 = a1 * b3 - a3 * b1, s14 = a1 * b4 - a4 * b1;
        double s23 = a2 * b3 - a3 * b2, s24 = a2 * b4 - a4 * b2, s34 = a3 * b4 - a4 * b3;
        var withoutX = d2 * s34 - d3 * s24 + d4 * s23;
        var withoutY = d1 * s34 - d3 * s14 + d4 * s13;
        var withoutZ = d1 * s24 - d2 * s14 + d4 * s12; // det(H), minor of rows 1, 2, 4 and columns 1, 2, 4
        var withoutW = d1 * s23 - d2 * s13 + d3 * s12;
        var determinant = c1 * withoutX - c2 * withoutY + c3 * withoutZ - c4 * withoutW;
        return determinant < -SingularTolerance ? withoutZ > 0 : withoutZ < 0;

        static void ScaleRow(double m1, double m2, double m3, double m4, out double r1, out double r2, out double r3, out double r4)
        {
            var max = MaxAbs4(m1, m2, m3, m4);
            var scale = max > 0 ? InvPowerOfTwo(max) : 1.0;
            r1 = m1 * scale;
            r2 = m2 * scale;
            r3 = m3 * scale;
            r4 = m4 * scale;
        }
    }

    /// <summary>Gets whether <paramref name="transform"/> has no perspective (<c>M14 = M24 = 0</c>, <c>M44 &gt; 0</c>) and returns its 2D affine matrix.</summary>
    public static bool TryGetFlatMatrix(in Matrix4x4F64 transform, out Matrix3x2F64 matrix2D)
    {
        matrix2D = default;
        if (!transform.IsFinite || transform.M14 != 0 || transform.M24 != 0 || !(transform.M44 > 0))
        {
            return false;
        }

        var w = transform.M44;
        matrix2D = new Matrix3x2F64(
            transform.M11 / w, transform.M12 / w,
            transform.M21 / w, transform.M22 / w,
            transform.M41 / w, transform.M42 / w);
        return true;
    }

    /// <summary>Computes the projected bounding rectangle of <paramref name="bounds"/> in picture space.</summary>
    /// <param name="bounds">The local bounds on the plane at <c>z = 0</c>.</param>
    /// <param name="transform">The 4×4 matrix from plane coordinates to picture coordinates.</param>
    /// <param name="crossingWFallback">The rectangle returned when some corners have <c>w &gt; 0</c> and others have <c>w &lt;= 0</c>.</param>
    /// <returns>The projected bounds, <see cref="RectF64.Empty"/> if behind the viewer or invalid, or <paramref name="crossingWFallback"/> if crossing <c>w = 0</c>.</returns>
    public static RectF64 GetProjectedBounds(RectF64 bounds, in Matrix4x4F64 transform, RectF64 crossingWFallback)
    {
        if (!bounds.IsFinite || bounds.IsEmpty || !transform.IsFinite)
        {
            return default;
        }

        var m = NormalizeMatrix(transform);
        var (x0, y0, _, w0) = m.Transform(new PointF64(bounds.Left, bounds.Top));
        var (x1, y1, _, w1) = m.Transform(new PointF64(bounds.Right, bounds.Top));
        var (x2, y2, _, w2) = m.Transform(new PointF64(bounds.Right, bounds.Bottom));
        var (x3, y3, _, w3) = m.Transform(new PointF64(bounds.Left, bounds.Bottom));
        if (!IsAllFinite(w0, w1, w2, w3))
        {
            return default;
        }
        if (w0 <= 0 && w1 <= 0 && w2 <= 0 && w3 <= 0)
        {
            return default;
        }
        if (w0 <= 0 || w1 <= 0 || w2 <= 0 || w3 <= 0)
        {
            return crossingWFallback;
        }

        double px0 = x0 / w0, py0 = y0 / w0;
        double px1 = x1 / w1, py1 = y1 / w1;
        double px2 = x2 / w2, py2 = y2 / w2;
        double px3 = x3 / w3, py3 = y3 / w3;
        if (!IsAllFinite(px0, py0, px1, py1) || !IsAllFinite(px2, py2, px3, py3))
        {
            return crossingWFallback;
        }

        var minX = Math.Min(Math.Min(px0, px1), Math.Min(px2, px3));
        var maxX = Math.Max(Math.Max(px0, px1), Math.Max(px2, px3));
        var minY = Math.Min(Math.Min(py0, py1), Math.Min(py2, py3));
        var maxY = Math.Max(Math.Max(py0, py1), Math.Max(py2, py3));
        return RectF64.Intersect(new RectF64(minX, minY, maxX, maxY), crossingWFallback);
    }

    /// <summary>Computes a conservative pixel bounding rectangle for a plane command under a 2D picture-to-pixel transform.</summary>
    public static RectF64 GetProjectedBoundsInPixels(RectF64 localBounds, ClipReach clipReach, in Matrix4x4F64 planeTransform, in Matrix3x2F64 frameMatrix, in PlaneOptions options)
    {
        if (!localBounds.IsFinite || localBounds.IsEmpty || !planeTransform.IsFinite || !frameMatrix.IsFinite)
        {
            return default;
        }

        var combined = planeTransform * (Matrix4x4F64)frameMatrix;
        var everything = new RectF64(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var hasTurnedClip = clipReach.XX != 0 && (clipReach.XY != 0 || clipReach.YX != 0);

        if (options.Scale is { } explicitScale)
        {
            // With an explicit scale, the recorder already added ClipReach.AddTo(content, CreateScale(scale)) into localBounds.
            // If the page could be reduced by DefaultMaxSide or MaxPagePixels, expand for the reduced scale too.
            var expanded = localBounds;
            if (hasTurnedClip)
            {
                var bw = localBounds.Width;
                var bh = localBounds.Height;
                var factor = ComputeLimitReductionFactor(bw * explicitScale, bh * explicitScale, DefaultMaxSide, MaxPagePixels);
                if (factor < 1.0)
                {
                    var reduced = explicitScale * factor;
                    if (reduced > 0 && double.IsFinite(reduced))
                    {
                        expanded = clipReach.AddTo(localBounds, Matrix3x2F64.CreateScale(reduced, reduced));
                    }
                }
            }
            var projectedExplicit = GetProjectedBounds(expanded, combined, everything);
            return projectedExplicit.IsEmpty ? default : projectedExplicit.IsFinite ? projectedExplicit.Inflate(PictureContent.RoomOfGlyphs) : everything;
        }

        // Without an explicit scale, a page pixel is at most one target pixel (scaled up only if the page hits its size/pixel limit).
        var projected = GetProjectedBounds(localBounds, combined, everything);
        if (projected.IsEmpty)
        {
            return default;
        }
        if (!projected.IsFinite)
        {
            return everything;
        }
        if (!hasTurnedClip)
        {
            return projected.Inflate(PictureContent.RoomOfGlyphs);
        }

        // Evaluate the exact corner scales so anisotropic foreshortening and limit reduction are both covered conservatively.
        // With anisotropic foreshortening (e.g. a plane tilted around X with sx = 1 and sy = 0.1) containing a slanted clip
        // with ClipReach.XY > 0, one foreshortened page pixel along y spans 1/sy = 10 local units and expands local x by
        // ClipReach.ReachOfPixel * XY / sy (10x wider than a target pixel), which withTargetRoom alone would miss.
        var m = NormalizeMatrix(combined);
        Span<PointF64> localCorners =
        [
            new(localBounds.Left, localBounds.Top),
            new(localBounds.Right, localBounds.Top),
            new(localBounds.Right, localBounds.Bottom),
            new(localBounds.Left, localBounds.Bottom),
        ];
        Span<PointF64> targetCorners = stackalloc PointF64[4];
        for (var i = 0; i < 4; i++)
        {
            var (hx, hy, _, hw) = m.Transform(localCorners[i]);
            if (!IsAllFinite(hx, hy, hw, 0) || hw <= 0)
            {
                return everything;
            }
            targetCorners[i] = new(hx / hw, hy / hw);
        }

        var factorAuto = 1.0;
        var expandedAuto = localBounds;
        if (TryComputeMaxScale(m, localCorners, targetCorners, out var sx, out var sy))
        {
            sx = RoundUpToStep(sx);
            sy = RoundUpToStep(sy);
            factorAuto = ComputeLimitReductionFactor(localBounds.Width * sx, localBounds.Height * sy, DefaultMaxSide, MaxPagePixels);
            var effSx = sx * factorAuto;
            var effSy = sy * factorAuto;
            if (effSx > 0 && effSy > 0 && double.IsFinite(effSx) && double.IsFinite(effSy))
            {
                expandedAuto = clipReach.AddTo(localBounds, Matrix3x2F64.CreateScale(effSx, effSy));
            }
        }

        var projectedExpanded = GetProjectedBounds(expandedAuto, combined, everything);
        if (!projectedExpanded.IsFinite)
        {
            return everything;
        }
        var invFactor = factorAuto > 0 ? 1.0 / factorAuto : 1.0;
        var targetRoomX = ClipReach.ReachOfPixel * (clipReach.XX + clipReach.XY) * invFactor + PictureContent.RoomOfGlyphs;
        var targetRoomY = ClipReach.ReachOfPixel * (clipReach.YX + clipReach.YY) * invFactor + PictureContent.RoomOfGlyphs;
        var withTargetRoom = double.IsFinite(targetRoomX) && double.IsFinite(targetRoomY)
            ? projected.Inflate(new InsetsF64(targetRoomX, targetRoomY))
            : everything;
        var result = RectF64.Union(projectedExpanded.Inflate(PictureContent.RoomOfGlyphs), withTargetRoom);
        return result.IsFinite ? result : everything;
    }

    /// <summary>
    /// Clips a plane against <c>w &gt; 0</c> and <paramref name="fullTarget"/>, and computes its visible grid-locked page plan.
    /// Uses <paramref name="fullTarget"/> (never <see cref="RenderOptions.Area"/>) so partial frames produce identical pages and pixels.
    /// </summary>
    public static bool TryPlanPage(
        RectF64 contentBounds,
        ClipReach clipReach,
        in Matrix4x4F64 transform,
        double? scale,
        RectF64 fullTarget,
        int maxSide,
        long maxPixels,
        Span<PointF64> targetVertices,
        out int vertexCount,
        out PlanePagePlan plan)
    {
        vertexCount = 0;
        plan = default;

        if (!contentBounds.IsFinite || contentBounds.IsEmpty || !transform.IsFinite || !IsValidTarget(fullTarget)
            || maxSide < 1 || maxPixels < 1 || targetVertices.Length < MaxClippedVertices)
        {
            return false;
        }

        var m = NormalizeMatrix(transform);
        Span<PointF64> localVertices = stackalloc PointF64[MaxClippedVertices];
        if (!TryClipNormalized(contentBounds, m, fullTarget, localVertices, targetVertices, out vertexCount))
        {
            return false;
        }

        double sx, sy;
        if (scale is { } explicitScale)
        {
            if (!(explicitScale > 0 && double.IsFinite(explicitScale)))
            {
                return false;
            }
            sx = explicitScale;
            sy = explicitScale;
        }
        else if (!TryComputeMaxScale(m, localVertices[..vertexCount], targetVertices[..vertexCount], out sx, out sy))
        {
            return false;
        }
        else
        {
            sx = RoundUpToStep(sx);
            sy = RoundUpToStep(sy);
        }

        // For an explicit scale, the recorder already applied ClipReach.AddTo into contentBounds.
        // For automatic scale, apply ClipReach.AddTo now using the page's scale matrix.
        var effectiveBounds = scale is null ? clipReach.AddTo(contentBounds, Matrix3x2F64.CreateScale(sx, sy)) : contentBounds;
        if (!effectiveBounds.IsFinite || effectiveBounds.IsEmpty)
        {
            return false;
        }

        if (effectiveBounds != contentBounds)
        {
            if (!TryClipNormalized(effectiveBounds, m, fullTarget, localVertices, targetVertices, out vertexCount))
            {
                return false;
            }
            if (!TryComputeMaxScale(m, localVertices[..vertexCount], targetVertices[..vertexCount], out sx, out sy))
            {
                return false;
            }
            if (scale is null)
            {
                sx = RoundUpToStep(sx);
                sy = RoundUpToStep(sy);
            }
        }

        var bw = effectiveBounds.Width;
        var bh = effectiveBounds.Height;
        if (!(bw > 0 && bh > 0 && double.IsFinite(bw) && double.IsFinite(bh)))
        {
            return false;
        }

        // Compute the visible box in plane coordinates from the target-clipped local polygon.
        var visibleLocal = ComputeBoundingBox(localVertices[..vertexCount], effectiveBounds);

        // When content bounds fit within MaxGridPixels, round total size up to whole pixels so both ends land on whole pixels.
        // When an axis spans huge conservative bounds (e.g. a crossing-horizon child plane contributing +-1e20), keep the requested
        // scale on that axis instead of collapsing it to MaxGridPixels / bw, and anchor the grid to whole local units.
        var hasBoundedX = bw * sx <= MaxGridPixels;
        var hasBoundedY = bh * sy <= MaxGridPixels;
        var totalW = hasBoundedX ? ClampPositiveCeiling(bw * sx, MaxGridPixels) : 0L;
        var totalH = hasBoundedY ? ClampPositiveCeiling(bh * sy, MaxGridPixels) : 0L;
        var alignedSx = hasBoundedX ? totalW / bw : sx;
        var alignedSy = hasBoundedY ? totalH / bh : sy;
        if (!double.IsFinite(alignedSx) || !double.IsFinite(alignedSy) || alignedSx <= 0 || alignedSy <= 0)
        {
            return false;
        }

        var originX = hasBoundedX
            ? effectiveBounds.Left
            : (Math.Abs(visibleLocal.Left * alignedSx) <= (1L << 48) && Math.Abs(visibleLocal.Right * alignedSx) <= (1L << 48) ? 0.0 : Math.Floor(visibleLocal.Left));
        var originY = hasBoundedY
            ? effectiveBounds.Top
            : (Math.Abs(visibleLocal.Top * alignedSy) <= (1L << 48) && Math.Abs(visibleLocal.Bottom * alignedSy) <= (1L << 48) ? 0.0 : Math.Floor(visibleLocal.Top));

        var maxSideAllowed = Math.Min(maxSide, DefaultMaxSide);
        var maxPixelsAllowed = Math.Min(maxPixels, MaxPagePixels);
        var maxStepShift = ComputeMaxStepShift(maxSideAllowed, maxPixelsAllowed);
        var isReduced = false;

        ComputeVisiblePageBox(
            effectiveBounds, visibleLocal, originX, originY, totalW, totalH, alignedSx, alignedSy, m,
            localVertices[..vertexCount], targetVertices[..vertexCount],
            maxSideAllowed, maxStepShift,
            out var px0, out var py0, out var contentW, out var contentH, out var pageW, out var pageH, out var maxLevel);

        // If the visible slice exceeds maxSide or maxPixels, scale both axes proportionally while keeping whole content pixels.
        // Strictly shrinking bounded totals or unbounded scales is guaranteed to converge without discarding the visible region.
        if (pageW > maxSideAllowed || pageH > maxSideAllowed || pageW * pageH > maxPixelsAllowed)
        {
            isReduced = true;
            for (var attempt = 0; pageW > maxSideAllowed || pageH > maxSideAllowed || pageW * pageH > maxPixelsAllowed; attempt++)
            {
                var factor = ComputeLimitReductionFactor(pageW, pageH, maxSideAllowed, maxPixelsAllowed);
                if (attempt > 0)
                {
                    factor *= attempt >= 8 ? 0.5 : 0.9;
                }

                var shrunk = false;
                if (hasBoundedX)
                {
                    var nextW = Math.Clamp((long)Math.Floor(totalW * factor), 1L, totalW);
                    if (pageW > maxSideAllowed && nextW == totalW && totalW > 1)
                    {
                        nextW = Math.Max(1L, attempt >= 8 ? totalW / 2 : totalW - 1);
                    }
                    if (nextW < totalW)
                    {
                        totalW = nextW;
                        alignedSx = totalW / bw;
                        shrunk = true;
                    }
                }
                else
                {
                    var nextSx = alignedSx * factor;
                    if (nextSx > 0 && nextSx < alignedSx)
                    {
                        alignedSx = nextSx;
                        shrunk = true;
                    }
                }

                if (hasBoundedY)
                {
                    var nextH = Math.Clamp((long)Math.Floor(totalH * factor), 1L, totalH);
                    if (pageH > maxSideAllowed && nextH == totalH && totalH > 1)
                    {
                        nextH = Math.Max(1L, attempt >= 8 ? totalH / 2 : totalH - 1);
                    }
                    if (nextH < totalH)
                    {
                        totalH = nextH;
                        alignedSy = totalH / bh;
                        shrunk = true;
                    }
                }
                else
                {
                    var nextSy = alignedSy * factor;
                    if (nextSy > 0 && nextSy < alignedSy)
                    {
                        alignedSy = nextSy;
                        shrunk = true;
                    }
                }

                if (!shrunk)
                {
                    if (hasBoundedX && totalW > 1 && (!hasBoundedY || totalW >= totalH))
                    {
                        totalW = Math.Max(1L, attempt >= 8 ? totalW / 2 : totalW - 1);
                        alignedSx = totalW / bw;
                    }
                    else if (hasBoundedY && totalH > 1)
                    {
                        totalH = Math.Max(1L, attempt >= 8 ? totalH / 2 : totalH - 1);
                        alignedSy = totalH / bh;
                    }
                    else
                    {
                        maxStepShift = 0;
                    }
                }

                ComputeVisiblePageBox(
                    effectiveBounds, visibleLocal, originX, originY, totalW, totalH, alignedSx, alignedSy, m,
                    localVertices[..vertexCount], targetVertices[..vertexCount],
                    maxSideAllowed, maxStepShift,
                    out px0, out py0, out contentW, out contentH, out pageW, out pageH, out maxLevel);
            }
        }

        var finalW = (int)pageW;
        var finalH = (int)pageH;
        var finalContentW = (int)contentW;
        var finalContentH = (int)contentH;
        var availableLevels = ImageLevels.GetCount(new Size32(finalW, finalH), isShared: false);
        maxLevel = Math.Clamp(maxLevel, 0, availableLevels - 1);

        var contentToPage = new Matrix3x2F64(
            alignedSx, 0,
            0, alignedSy,
            -originX * alignedSx - px0,
            -originY * alignedSy - py0);

        var invSx = 1.0 / alignedSx;
        var invSy = 1.0 / alignedSy;
        var pageToLocal = new Matrix3x2F64(
            invSx, 0,
            0, invSy,
            originX + px0 * invSx,
            originY + py0 * invSy);

        plan = new PlanePagePlan(
            effectiveBounds,
            visibleLocal,
            alignedSx,
            alignedSy,
            px0,
            py0,
            finalContentW,
            finalContentH,
            finalW,
            finalH,
            maxLevel,
            contentToPage,
            pageToLocal,
            isReduced);
        return true;
    }

    /// <summary>
    /// Clips a plane rectangle against <c>w &gt; 0</c> and <paramref name="target"/> without allocating.
    /// </summary>
    public static bool TryClipPolygon(
        RectF64 bounds,
        in Matrix4x4F64 transform,
        RectF64 target,
        Span<PointF64> targetVertices,
        out int vertexCount)
    {
        vertexCount = 0;
        if (!bounds.IsFinite || bounds.IsEmpty || !transform.IsFinite || !IsValidTarget(target) || targetVertices.Length < MaxClippedVertices)
        {
            return false;
        }

        Span<PointF64> localVertices = stackalloc PointF64[MaxClippedVertices];
        return TryClipNormalized(bounds, NormalizeMatrix(transform), target, localVertices, targetVertices, out vertexCount);
    }

    /// <summary>
    /// Computes the normalized 3×3 inverse homography from rebased target coordinates <c>(x - originX, y - originY, 1)</c>
    /// to page pixel coordinates <c>(pu, pv)</c>, choosing its sign so <c>qw &gt; 0</c> at <c>(refTargetX, refTargetY)</c>.
    /// </summary>
    public static bool TryComputeInverseHomography(
        in Matrix3x2F64 pageToLocal,
        in Matrix4x4F64 transform,
        double originX,
        double originY,
        double refTargetX,
        double refTargetY,
        out PlaneHomography homography)
    {
        homography = default;
        if (!pageToLocal.IsFinite || !transform.IsFinite || !IsAllFinite(originX, originY, refTargetX, refTargetY))
        {
            return false;
        }

        // Compose page pixels -> local plane -> target homogeneous coordinates.
        var m = NormalizeMatrix((Matrix4x4F64)pageToLocal * transform);

        // Rebase target coordinates by (-originX, -originY) before inverting so float evaluation stays near zero.
        double h00 = m.M11 - originX * m.M14, h01 = m.M12 - originY * m.M14, h02 = m.M14;
        double h10 = m.M21 - originX * m.M24, h11 = m.M22 - originY * m.M24, h12 = m.M24;
        double h20 = m.M41 - originX * m.M44, h21 = m.M42 - originY * m.M44, h22 = m.M44;

        // Scale each row of H by a power of two before taking cofactors to avoid overflow/underflow.
        var r0 = MaxAbs3(h00, h01, h02);
        var r1 = MaxAbs3(h10, h11, h12);
        var r2 = MaxAbs3(h20, h21, h22);
        if (r0 == 0 || r1 == 0 || r2 == 0 || !IsAllFinite(r0, r1, r2, 0))
        {
            return false;
        }

        var s0 = InvPowerOfTwo(r0);
        var s1 = InvPowerOfTwo(r1);
        var s2 = InvPowerOfTwo(r2);
        h00 *= s0; h01 *= s0; h02 *= s0;
        h10 *= s1; h11 *= s1; h12 *= s1;
        h20 *= s2; h21 *= s2; h22 *= s2;

        // Adjugate of row-scaled H: rows of H_inv correspond to columns of H's cofactor matrix,
        // and columns of H_inv are scaled back by (s0, s1, s2).
        double c00 = h11 * h22 - h12 * h21;
        double c01 = h12 * h20 - h10 * h22;
        double c02 = h10 * h21 - h11 * h20;

        double c10 = h02 * h21 - h01 * h22;
        double c11 = h00 * h22 - h02 * h20;
        double c12 = h01 * h20 - h00 * h21;

        double c20 = h01 * h12 - h02 * h11;
        double c21 = h02 * h10 - h00 * h12;
        double c22 = h00 * h11 - h01 * h10;

        var det = h00 * c00 + h01 * c01 + h02 * c02;
        var perm = Math.Abs(h00) * (Math.Abs(h11 * h22) + Math.Abs(h12 * h21))
            + Math.Abs(h01) * (Math.Abs(h12 * h20) + Math.Abs(h10 * h22))
            + Math.Abs(h02) * (Math.Abs(h10 * h21) + Math.Abs(h11 * h20));
        if (!(Math.Abs(det) > perm * SingularTolerance) || !double.IsFinite(det))
        {
            return false;
        }

        // Undo the row scaling (which scales columns of the inverse: col 0 by s0, col 1 by s1, col 2 by s2).
        // Because H_inv is homogeneous, shift exponents relative to max(s0, s1, s2) so products stay in range.
        var maxS = MaxAbs3(s0, s1, s2);
        var invMaxS = 1.0 / maxS;
        double k0 = s0 * invMaxS, k1 = s1 * invMaxS, k2 = s2 * invMaxS;

        double i00 = c00 * k0, i01 = c10 * k1, i02 = c20 * k2;
        double i10 = c01 * k0, i11 = c11 * k1, i12 = c21 * k2;
        double i20 = c02 * k0, i21 = c12 * k1, i22 = c22 * k2;

        // Normalize all 9 entries to O(1) so float conversion never overflows or underflows.
        var maxInv = Math.Max(MaxAbs3(i00, i01, i02), Math.Max(MaxAbs3(i10, i11, i12), MaxAbs3(i20, i21, i22)));
        if (!(maxInv > 0 && double.IsFinite(maxInv)))
        {
            return false;
        }

        var norm = InvPowerOfTwo(maxInv);
        var refDx = refTargetX - originX;
        var refDy = refTargetY - originY;
        var refQw = i02 * refDx + i12 * refDy + i22;
        if (refQw < 0)
        {
            norm = -norm;
        }

        i00 *= norm; i01 *= norm; i02 *= norm;
        i10 *= norm; i11 *= norm; i12 *= norm;
        i20 *= norm; i21 *= norm; i22 *= norm;

        homography = new PlaneHomography(
            (float)i00, (float)i01, (float)i02,
            (float)i10, (float)i11, (float)i12,
            (float)i20, (float)i21, (float)i22,
            (float)originX, (float)originY);
        return float.IsFinite(homography.H00) && float.IsFinite(homography.H01) && float.IsFinite(homography.H02)
            && float.IsFinite(homography.H10) && float.IsFinite(homography.H11) && float.IsFinite(homography.H12)
            && float.IsFinite(homography.H20) && float.IsFinite(homography.H21) && float.IsFinite(homography.H22);
    }

    /// <summary>
    /// Gets the part of a page that target pixels read, with what all of its levels need. It begins and ends at multiples of <c>2^MaxLevel</c>, so each level of it has
    /// the same pixels as the level of the whole page.
    /// </summary>
    /// <param name="plan">The page.</param>
    /// <param name="homography">Where a target pixel is in the page.</param>
    /// <param name="pixels">The target pixels. The plane does not need to cover all of them.</param>
    public static Rect32 GetPageRegion(in PlanePagePlan plan, in PlaneHomography homography, Rect32 pixels)
    {
        // The corners have the smallest and the largest place, if the horizon is not between them. Close to it, float is not exact enough to say where a pixel is.
        const double MinShareOfW = 1.0 / 1024;
        const double RelativeError = 1.0 / (1 << 21);
        double left = double.PositiveInfinity, top = double.PositiveInfinity, right = double.NegativeInfinity, bottom = double.NegativeInfinity;
        for (var i = 0; i < 4; i++)
        {
            var x = ((i & 1) == 0 ? pixels.Left : pixels.Right) - (double)homography.OriginX;
            var y = ((i & 2) == 0 ? pixels.Top : pixels.Bottom) - (double)homography.OriginY;
            double u0 = homography.H00 * x, u1 = homography.H10 * y, u2 = homography.H20;
            double v0 = homography.H01 * x, v1 = homography.H11 * y, v2 = homography.H21;
            double w0 = homography.H02 * x, w1 = homography.H12 * y, w2 = homography.H22;
            var (w, sizeOfW) = (w0 + w1 + w2, Math.Abs(w0) + Math.Abs(w1) + Math.Abs(w2));
            if (!(w > sizeOfW * MinShareOfW))
            {
                return new(0, 0, plan.PageWidth, plan.PageHeight);
            }
            var (u, v) = ((u0 + u1 + u2) / w, (v0 + v1 + v2) / w);
            var errorOfU = (Math.Abs(u0) + Math.Abs(u1) + Math.Abs(u2) + Math.Abs(u) * sizeOfW) / w * RelativeError;
            var errorOfV = (Math.Abs(v0) + Math.Abs(v1) + Math.Abs(v2) + Math.Abs(v) * sizeOfW) / w * RelativeError;
            (left, right) = (Math.Min(left, u - errorOfU), Math.Max(right, u + errorOfU));
            (top, bottom) = (Math.Min(top, v - errorOfV), Math.Max(bottom, v + errorOfV));
        }
        var (first, last) = GetRange(left, right, plan.ContentWidth, plan.PageWidth, 1 << plan.MaxLevel);
        var (firstRow, lastRow) = GetRange(top, bottom, plan.ContentHeight, plan.PageHeight, 1 << plan.MaxLevel);
        return new(first, firstRow, last, lastRow);

        // A place beside the page reads its last pixels. The ones after the content are copies of the last one in it. Each level mixes a pixel with the next one.
        static (int First, int End) GetRange(double from, double to, int contentLength, int length, int step)
        {
            var first = (int)Math.Clamp(from, 0, contentLength - 1);
            var last = (int)Math.Clamp(to, 0, length - 1);
            return (Math.Max((first & -step) - step, 0), Math.Min((last & -step) + 2 * step, length));
        }
    }

    /// <summary>Computes the axis-aligned bounding box of a non-empty polygon.</summary>
    public static RectF64 ComputePolygonBounds(ReadOnlySpan<PointF64> vertices)
    {
        double minX = vertices[0].X, maxX = vertices[0].X, minY = vertices[0].Y, maxY = vertices[0].Y;
        for (var i = 1; i < vertices.Length; i++)
        {
            var v = vertices[i];
            if (v.X < minX) minX = v.X;
            if (v.X > maxX) maxX = v.X;
            if (v.Y < minY) minY = v.Y;
            if (v.Y > maxY) maxY = v.Y;
        }
        return new(minX, minY, maxX, maxY);
    }

    /// <summary>Computes the vertex average (interior reference point) of a convex polygon.</summary>
    public static void ComputePolygonCentroid(ReadOnlySpan<PointF64> vertices, out double cx, out double cy)
    {
        double sx = 0, sy = 0;
        for (var i = 0; i < vertices.Length; i++)
        {
            sx += vertices[i].X;
            sy += vertices[i].Y;
        }
        var inv = 1.0 / vertices.Length;
        cx = sx * inv;
        cy = sy * inv;
    }

    /// <summary>Adds a closed polygon path into a reusable <see cref="PicturePaths"/> buffer.</summary>
    public static PicturePath AddPolygonPath(ref PicturePaths? paths, ReadOnlySpan<PointF64> vertices, RectF64 bounds)
    {
        paths ??= new();
        Span<PathVerb> verbs = stackalloc PathVerb[MaxClippedVertices + 1];
        verbs[0] = PathVerb.Move;
        for (var i = 1; i < vertices.Length; i++)
        {
            verbs[i] = PathVerb.Line;
        }
        verbs[vertices.Length] = PathVerb.Close;
        var pathIndex = paths.Add(verbs[..(vertices.Length + 1)], vertices, bounds, bounds);
        return new(paths, pathIndex);
    }

    /// <summary>Clips a convex polygon in local <c>(u, v)</c> coordinates against the half-plane <c>ca*u + cb*v + cc &gt;= 0</c>.</summary>
    internal static int ClipLocal(ReadOnlySpan<PlaneLocalVertex> input, Span<PlaneLocalVertex> output, double ca, double cb, double cc)
    {
        var count = input.Length;
        if (count < 3 || !double.IsFinite(ca) || !double.IsFinite(cb) || !double.IsFinite(cc))
        {
            return 0;
        }

        var maxLine = MaxAbs3(ca, cb, cc);
        if (maxLine == 0)
        {
            input.CopyTo(output);
            return count;
        }

        var scale = InvPowerOfTwo(maxLine);
        ca *= scale;
        cb *= scale;
        cc *= scale;

        if (ca == 0 && cb == 0)
        {
            if (cc < 0)
            {
                return 0;
            }
            input.CopyTo(output);
            return count;
        }

        var prev = input[count - 1];
        var prevDist = EvalLine(ca, cb, cc, prev.U, prev.V);
        if (!double.IsFinite(prevDist))
        {
            return 0;
        }
        var prevInside = prevDist >= 0;
        var write = 0;

        for (var i = 0; i < count; i++)
        {
            var curr = input[i];
            var currDist = EvalLine(ca, cb, cc, curr.U, curr.V);
            if (!double.IsFinite(currDist))
            {
                return 0;
            }
            var currInside = currDist >= 0;

            if (prevInside != currInside)
            {
                IntersectLocalEdge(prev, prevDist, curr, currDist, ca, cb, cc, out var iu, out var iv);
                output[write++] = prevInside
                    ? new PlaneLocalVertex(iu, iv, ca, cb, cc)
                    : new PlaneLocalVertex(iu, iv, prev.EdgeA, prev.EdgeB, prev.EdgeC);
            }
            if (currInside)
            {
                output[write++] = curr;
            }

            prev = curr;
            prevDist = currDist;
            prevInside = currInside;
        }

        return write;
    }

    internal static void IntersectLocalEdge(
        in PlaneLocalVertex a, double da,
        in PlaneLocalVertex b, double db,
        double ca, double cb, double cc,
        out double u, out double v)
    {
        if (TrySolveLineIntersection(a.EdgeA, a.EdgeB, a.EdgeC, ca, cb, cc, out u, out v))
        {
            u = Math.Clamp(u, Math.Min(a.U, b.U), Math.Max(a.U, b.U));
            v = Math.Clamp(v, Math.Min(a.V, b.V), Math.Max(a.V, b.V));
            return;
        }

        if (Math.Abs(da) <= Math.Abs(db))
        {
            var denom = da - db;
            var t = denom == 0 ? 0.5 : Math.Clamp(da / denom, 0.0, 1.0);
            u = a.U + (b.U - a.U) * t;
            v = a.V + (b.V - a.V) * t;
        }
        else
        {
            var denom = db - da;
            var t = denom == 0 ? 0.5 : Math.Clamp(db / denom, 0.0, 1.0);
            u = b.U + (a.U - b.U) * t;
            v = b.V + (a.V - b.V) * t;
        }
    }

    internal static bool TrySolveLineIntersection(double a1, double b1, double c1, double a2, double b2, double c2, out double u, out double v)
    {
        u = v = 0;
        var r1 = Math.Max(Math.Abs(a1), Math.Abs(b1));
        var r2 = Math.Max(Math.Abs(a2), Math.Abs(b2));
        if (r1 == 0 || r2 == 0)
        {
            return false;
        }

        var e1 = Math.Clamp(Math.ILogB(r1), -1022, 1022);
        var e2 = Math.Clamp(Math.ILogB(r2), -1022, 1022);
        double m11 = Math.ScaleB(a1, -e1), m12 = Math.ScaleB(b1, -e1);
        double m21 = Math.ScaleB(a2, -e2), m22 = Math.ScaleB(b2, -e2);

        var p = m11 * m22;
        var q = m12 * m21;
        var det = p - q;
        if (!(Math.Abs(det) > (Math.Abs(p) + Math.Abs(q)) * SingularTolerance))
        {
            return false;
        }

        double rhs1 = -c1, rhs2 = -c2;
        if (rhs1 == 0 && rhs2 == 0)
        {
            return true;
        }

        var er1 = rhs1 == 0 ? int.MinValue : Math.ILogB(rhs1) - e1;
        var er2 = rhs2 == 0 ? int.MinValue : Math.ILogB(rhs2) - e2;
        var commonExp = Math.Max(er1, er2);
        var k1 = rhs1 == 0 ? 0 : Math.ScaleB(rhs1, -(e1 + commonExp));
        var k2 = rhs2 == 0 ? 0 : Math.ScaleB(rhs2, -(e2 + commonExp));

        u = Math.ScaleB((k1 * m22 - m12 * k2) / det, commonExp);
        v = Math.ScaleB((m11 * k2 - k1 * m21) / det, commonExp);
        return double.IsFinite(u) && double.IsFinite(v);
    }

    internal static Matrix4x4F64 NormalizeMatrix(in Matrix4x4F64 m)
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double EvalLine(double a, double b, double c, double u, double v)
    {
        var au = a * u;
        var bv = b * v;
        double absAu = Math.Abs(au), absBv = Math.Abs(bv), absC = Math.Abs(c);
        if (absC <= absAu && absC <= absBv)
        {
            return (au + bv) + c;
        }
        if (absBv <= absAu)
        {
            return (au + c) + bv;
        }
        return (bv + c) + au;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsValidTarget(RectF64 target)
        => target.IsFinite && !target.IsEmpty && double.IsFinite(target.Right - target.Left) && double.IsFinite(target.Bottom - target.Top);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAllFinite(double a, double b, double c, double d)
        => double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(c) && double.IsFinite(d);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double MaxAbs3(double a, double b, double c)
        => Math.Max(Math.Abs(a), Math.Max(Math.Abs(b), Math.Abs(c)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double MaxAbs4(double a, double b, double c, double d)
        => Math.Max(Math.Max(Math.Abs(a), Math.Abs(b)), Math.Max(Math.Abs(c), Math.Abs(d)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double InvPowerOfTwo(double value)
    {
        var exponent = Math.Clamp(Math.ILogB(value), -1022, 1022);
        return BitConverter.Int64BitsToDouble((long)(1023 - exponent) << 52);
    }

    private static int ComputeMaxStepShift(int maxSideAllowed, long maxPixelsAllowed)
    {
        var sideBudget = Math.Min(maxSideAllowed, (long)Math.Sqrt(maxPixelsAllowed)) / 8;
        return sideBudget < 2 ? 0 : Math.Min(BitOperations.Log2((ulong)sideBudget), MaxMipShift);
    }

    private static double ComputeLimitReductionFactor(double width, double height, int maxSideAllowed, long maxPixelsAllowed)
    {
        var factor = 1.0;
        if (width > maxSideAllowed)
        {
            factor = Math.Min(factor, maxSideAllowed / width);
        }
        if (height > maxSideAllowed)
        {
            factor = Math.Min(factor, maxSideAllowed / height);
        }
        var area = width * height;
        if (area * factor * factor > maxPixelsAllowed)
        {
            factor = Math.Min(factor, Math.Sqrt(maxPixelsAllowed / area));
        }
        return factor;
    }

    private static void ComputeVisiblePageBox(
        RectF64 effectiveBounds,
        RectF64 visibleLocal,
        double originX,
        double originY,
        long totalW,
        long totalH,
        double sx,
        double sy,
        in Matrix4x4F64 m,
        ReadOnlySpan<PointF64> localVertices,
        ReadOnlySpan<PointF64> targetVertices,
        int maxSideAllowed,
        int maxStepShift,
        out long px0,
        out long py0,
        out long contentW,
        out long contentH,
        out long pageW,
        out long pageH,
        out int maxLevel)
    {
        // Find the largest minification rho (page pixels per target pixel) across the clipped polygon vertices.
        var maxRho = 0.0;
        for (var i = 0; i < localVertices.Length; i++)
        {
            var (_, _, _, w) = m.Transform(localVertices[i]);
            if (w <= 0 || !double.IsFinite(w))
            {
                continue;
            }
            var invW = 1.0 / w;
            var tx = targetVertices[i].X;
            var ty = targetVertices[i].Y;
            var a = (m.M11 - tx * m.M14) * invW / sx;
            var c = (m.M12 - ty * m.M14) * invW / sx;
            var b = (m.M21 - tx * m.M24) * invW / sy;
            var d = (m.M22 - ty * m.M24) * invW / sy;
            var det = Math.Abs(a * d - b * c);
            if (det > 0 && double.IsFinite(det))
            {
                var rhoX = double.Hypot(d, c) / det;
                var rhoY = double.Hypot(b, a) / det;
                var rho = Math.Max(rhoX, rhoY);
                if (double.IsFinite(rho) && rho > maxRho)
                {
                    maxRho = rho;
                }
            }
        }

        // Highest mip level that ImageLevels's rule can read on the visible polygon.
        // Cap the grid step to at most an eighth of the allowed side so alignment never prevents fitting within limits.
        var wantedLod = ImageLevels.GetLevel(maxRho, MaxMipShift);
        var k = Math.Clamp((int)Math.Ceiling(wantedLod), 0, maxStepShift);
        var step = 1L << k;

        var gx0 = (visibleLocal.Left - originX) * sx;
        var gx1 = (visibleLocal.Right - originX) * sx;
        var gy0 = (visibleLocal.Top - originY) * sy;
        var gy1 = (visibleLocal.Bottom - originY) * sy;

        // Lock the page start and end to multiples of 2^k from the content origin so moving the visible box never shakes
        // text or changes odd/even mipmap reduction weights. Add one level-k texel margin on clipped sides when limits permit.
        var margin = maxSideAllowed >= 4 ? step : 0;
        const long maxCoord = 1L << 50;

        if (totalW > 0)
        {
            var alignedTotalW = (totalW + step - 1) & ~(step - 1);
            px0 = visibleLocal.Left <= effectiveBounds.Left ? 0 : Math.Max(0L, ((long)Math.Floor(gx0) - margin) & ~(step - 1));
            var px1 = visibleLocal.Right >= effectiveBounds.Right ? alignedTotalW : Math.Min(alignedTotalW, ((long)Math.Ceiling(gx1) + margin + step - 1) & ~(step - 1));
            if (px1 <= px0)
            {
                px0 = Math.Clamp(px0, 0, Math.Max(0, alignedTotalW - step));
                px1 = Math.Min(alignedTotalW, px0 + step);
            }
            pageW = px1 - px0;
            contentW = Math.Clamp(Math.Min(px1, totalW) - px0, 1L, pageW);
        }
        else
        {
            var fl = (long)Math.Clamp(Math.Floor(gx0), -maxCoord, maxCoord);
            var ce = (long)Math.Clamp(Math.Ceiling(gx1), -maxCoord, maxCoord);
            px0 = (fl - margin) & ~(step - 1);
            var px1 = (ce + margin + step - 1) & ~(step - 1);
            if (px1 <= px0)
            {
                px1 = px0 + step;
            }
            pageW = px1 - px0;
            contentW = pageW;
        }

        if (totalH > 0)
        {
            var alignedTotalH = (totalH + step - 1) & ~(step - 1);
            py0 = visibleLocal.Top <= effectiveBounds.Top ? 0 : Math.Max(0L, ((long)Math.Floor(gy0) - margin) & ~(step - 1));
            var py1 = visibleLocal.Bottom >= effectiveBounds.Bottom ? alignedTotalH : Math.Min(alignedTotalH, ((long)Math.Ceiling(gy1) + margin + step - 1) & ~(step - 1));
            if (py1 <= py0)
            {
                py0 = Math.Clamp(py0, 0, Math.Max(0, alignedTotalH - step));
                py1 = Math.Min(alignedTotalH, py0 + step);
            }
            pageH = py1 - py0;
            contentH = Math.Clamp(Math.Min(py1, totalH) - py0, 1L, pageH);
        }
        else
        {
            var fl = (long)Math.Clamp(Math.Floor(gy0), -maxCoord, maxCoord);
            var ce = (long)Math.Clamp(Math.Ceiling(gy1), -maxCoord, maxCoord);
            py0 = (fl - margin) & ~(step - 1);
            var py1 = (ce + margin + step - 1) & ~(step - 1);
            if (py1 <= py0)
            {
                py1 = py0 + step;
            }
            pageH = py1 - py0;
            contentH = pageH;
        }

        maxLevel = k;
    }

    private static bool TryComputeMaxScale(in Matrix4x4F64 m, ReadOnlySpan<PointF64> localVertices, ReadOnlySpan<PointF64> targetVertices, out double sx, out double sy)
    {
        sx = 0;
        sy = 0;
        for (var i = 0; i < localVertices.Length; i++)
        {
            var (_, _, _, w) = m.Transform(localVertices[i]);
            if (w <= 0 || !double.IsFinite(w))
            {
                return false;
            }
            var invW = 1.0 / w;
            var tx = targetVertices[i].X;
            var ty = targetVertices[i].Y;
            var dux = (m.M11 - tx * m.M14) * invW;
            var duy = (m.M12 - ty * m.M14) * invW;
            var dvx = (m.M21 - tx * m.M24) * invW;
            var dvy = (m.M22 - ty * m.M24) * invW;
            var su = double.Hypot(dux, duy);
            var sv = double.Hypot(dvx, dvy);
            if (!double.IsFinite(su) || !double.IsFinite(sv))
            {
                return false;
            }
            if (su > sx) sx = su;
            if (sv > sy) sy = sv;
        }
        return sx > 0 && sy > 0;
    }

    private static RectF64 ComputeBoundingBox(ReadOnlySpan<PointF64> points, RectF64 clampBounds)
    {
        double minX = points[0].X, maxX = points[0].X, minY = points[0].Y, maxY = points[0].Y;
        for (var i = 1; i < points.Length; i++)
        {
            var p = points[i];
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.Y > maxY) maxY = p.Y;
        }
        return new(
            Math.Clamp(minX, clampBounds.Left, clampBounds.Right),
            Math.Clamp(minY, clampBounds.Top, clampBounds.Bottom),
            Math.Clamp(maxX, clampBounds.Left, clampBounds.Right),
            Math.Clamp(maxY, clampBounds.Top, clampBounds.Bottom));
    }

    private static bool TryClipNormalized(
        RectF64 b,
        in Matrix4x4F64 m,
        RectF64 target,
        Span<PointF64> localOut,
        Span<PointF64> targetOut,
        out int count)
    {
        count = 0;

        var w0 = EvalLine(m.M14, m.M24, m.M44, b.Left, b.Top);
        var w1 = EvalLine(m.M14, m.M24, m.M44, b.Right, b.Top);
        var w2 = EvalLine(m.M14, m.M24, m.M44, b.Right, b.Bottom);
        var w3 = EvalLine(m.M14, m.M24, m.M44, b.Left, b.Bottom);
        if (!IsAllFinite(w0, w1, w2, w3))
        {
            return false;
        }
        if (w0 <= 0 && w1 <= 0 && w2 <= 0 && w3 <= 0)
        {
            return false;
        }

        var maxW = Math.Max(Math.Max(w0, w1), Math.Max(w2, w3));
        if (!(maxW > 0))
        {
            return false;
        }
        var wMin = Math.Max(maxW * MinWRatio, double.Epsilon);

        Span<PlaneLocalVertex> bufA = stackalloc PlaneLocalVertex[MaxClippedVertices];
        Span<PlaneLocalVertex> bufB = stackalloc PlaneLocalVertex[MaxClippedVertices];
        bufA[0] = new(b.Left, b.Top, 0, 1, -b.Top);
        bufA[1] = new(b.Right, b.Top, 1, 0, -b.Right);
        bufA[2] = new(b.Right, b.Bottom, 0, 1, -b.Bottom);
        bufA[3] = new(b.Left, b.Bottom, 1, 0, -b.Left);
        var n = 4;

        if ((n = ClipLocal(bufA[..n], bufB, m.M14, m.M24, m.M44 - wMin)) < 3) return false;
        if ((n = ClipLocal(bufB[..n], bufA, m.M11 - target.Left * m.M14, m.M21 - target.Left * m.M24, m.M41 - target.Left * m.M44)) < 3) return false;
        if ((n = ClipLocal(bufA[..n], bufB, target.Right * m.M14 - m.M11, target.Right * m.M24 - m.M21, target.Right * m.M44 - m.M41)) < 3) return false;
        if ((n = ClipLocal(bufB[..n], bufA, m.M12 - target.Top * m.M14, m.M22 - target.Top * m.M24, m.M42 - target.Top * m.M44)) < 3) return false;
        if ((n = ClipLocal(bufA[..n], bufB, target.Bottom * m.M14 - m.M12, target.Bottom * m.M24 - m.M22, target.Bottom * m.M44 - m.M42)) < 3) return false;

        var write = 0;
        for (var i = 0; i < n; i++)
        {
            var u = Math.Clamp(bufB[i].U, b.Left, b.Right);
            var v = Math.Clamp(bufB[i].V, b.Top, b.Bottom);
            var (hx, hy, _, hw) = m.Transform(new PointF64(u, v));
            if (!IsAllFinite(hx, hy, hw, 0) || hw <= 0)
            {
                return false;
            }
            var px = hx / hw;
            var py = hy / hw;
            if (!double.IsFinite(px) || !double.IsFinite(py))
            {
                return false;
            }
            px = Math.Clamp(px, target.Left, target.Right);
            py = Math.Clamp(py, target.Top, target.Bottom);

            if (write > 0 && targetOut[write - 1].X == px && targetOut[write - 1].Y == py)
            {
                continue;
            }
            localOut[write] = new(u, v);
            targetOut[write] = new(px, py);
            write++;
        }

        while (write > 1 && targetOut[write - 1].X == targetOut[0].X && targetOut[write - 1].Y == targetOut[0].Y)
        {
            write--;
        }

        if (write < 3)
        {
            return false;
        }

        var ox = targetOut[0].X;
        var oy = targetOut[0].Y;
        var twoArea = 0.0;
        for (var i = 1; i + 1 < write; i++)
        {
            twoArea += (targetOut[i].X - ox) * (targetOut[i + 1].Y - oy) - (targetOut[i].Y - oy) * (targetOut[i + 1].X - ox);
        }
        if (!double.IsFinite(twoArea) || twoArea == 0)
        {
            return false;
        }

        count = write;
        return true;
    }

    // Exact 2^(k/4) step constants in [1, 2) so rounding is identical on every CPU/runtime without Math.Log2/Math.Pow.
    private const double Step1 = 1.1892071150027210667; // 2^(1/4)
    private const double Step2 = 1.4142135623730950488; // 2^(2/4)
    private const double Step3 = 1.6817928305074290861; // 2^(3/4)
    private const double StepRoom = 1.01;               // 1 % room downwards

    /// <summary>
    /// Rounds a positive automatic rasterization scale up to a step of <c>2^(k/4)</c>, with 1 % room downwards
    /// so tiny tilts near a step keep the lower step and text glyph caches stay warm while a plane turns.
    /// </summary>
    internal static double RoundUpToStep(double scale)
    {
        if (!(scale > 0 && double.IsFinite(scale)))
        {
            return scale;
        }

        var exp = Math.ILogB(scale);
        var m = Math.ScaleB(scale, -exp); // Exact mantissa in [1, 2)
        var check = m / StepRoom;         // <= step iff m <= step * 1.01, guaranteeing result >= scale / 1.01

        // Subnormal values (exp < -1022) cannot represent fractional steps without rounding drift; snap to exact powers of 2.
        if (exp < -1022)
        {
            return Math.ScaleB(check <= 1.0 ? 1.0 : 2.0, exp);
        }

        double step;
        if (check <= 1.0)
        {
            step = 1.0;
        }
        else if (check <= Step1)
        {
            step = Step1;
        }
        else if (check <= Step2)
        {
            step = Step2;
        }
        else if (check <= Step3)
        {
            step = Step3;
        }
        else
        {
            step = 2.0;
        }

        var result = Math.ScaleB(step, exp);
        return double.IsFinite(result) ? result : Math.ScaleB(Step3, 1023);
    }

    /// <summary>
    /// Creates an ordinary 1:1 target-pixel layer page plan for a constant-<c>w</c> plane in a split component (clamped to
    /// <paramref name="maxSide"/> and <paramref name="maxPagePixels"/> only if larger than device limits).
    /// </summary>
    public static PlanePagePlan CreateConstantWPagePlan(Rect32 pageBox, in Matrix3x2F64 flat2D, int maxSide, long maxPagePixels)
    {
        var maxSideAllowed = Math.Min(maxSide, DefaultMaxSide);
        var maxPixelsAllowed = Math.Min(maxPagePixels, MaxPagePixels);
        if (pageBox.Width <= maxSideAllowed && pageBox.Height <= maxSideAllowed && (long)pageBox.Width * pageBox.Height <= maxPixelsAllowed)
        {
            var toPage = flat2D * Matrix3x2F64.CreateTranslation(-pageBox.Left, -pageBox.Top);
            return new PlanePagePlan(
                ContentBounds: (RectF64)pageBox,
                VisibleLocal: (RectF64)pageBox,
                ScaleX: 1.0,
                ScaleY: 1.0,
                GridOffsetX: 0,
                GridOffsetY: 0,
                ContentWidth: pageBox.Width,
                ContentHeight: pageBox.Height,
                PageWidth: pageBox.Width,
                PageHeight: pageBox.Height,
                MaxLevel: 0,
                ContentToPage: toPage,
                PageToLocal: Matrix3x2F64.Identity,
                IsScaleReduced: false);
        }

        var factor = Math.Min(1.0, Math.Min((double)maxSideAllowed / pageBox.Width, (double)maxSideAllowed / pageBox.Height));
        var area = (double)pageBox.Width * pageBox.Height * factor * factor;
        if (area > maxPixelsAllowed)
        {
            factor *= Math.Sqrt(maxPixelsAllowed / area);
        }
        var contentW = Math.Clamp((int)Math.Floor(pageBox.Width * factor), 1, maxSideAllowed);
        var contentH = Math.Clamp((int)Math.Floor(pageBox.Height * factor), 1, maxSideAllowed);
        while ((long)contentW * contentH > maxPixelsAllowed && (contentW > 1 || contentH > 1))
        {
            if (contentW >= contentH) contentW--;
            else contentH--;
        }
        var sx = (double)contentW / pageBox.Width;
        var sy = (double)contentH / pageBox.Height;
        var scaledToPage = flat2D * Matrix3x2F64.CreateTranslation(-pageBox.Left, -pageBox.Top) * Matrix3x2F64.CreateScale(sx, sy);
        return new PlanePagePlan(
            ContentBounds: (RectF64)pageBox,
            VisibleLocal: (RectF64)pageBox,
            ScaleX: sx,
            ScaleY: sy,
            GridOffsetX: 0,
            GridOffsetY: 0,
            ContentWidth: contentW,
            ContentHeight: contentH,
            PageWidth: contentW,
            PageHeight: contentH,
            MaxLevel: 0,
            ContentToPage: scaledToPage,
            PageToLocal: Matrix3x2F64.Identity,
            IsScaleReduced: true);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long ClampPositiveCeiling(double value, long max)
        => !(value > 1) ? 1 : value >= max ? max : (long)Math.Ceiling(value);
}
