// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Computes the colors of images for a cell. Each thread needs one of its own.</summary>
/// <remarks>
/// <para>
/// The formulas are the ones of <c>Image.glsl</c>: a <see cref="GpuImage"/> says which levels, which pixels of them and which filter a draw needs. Where
/// four pixels are mixed, a place is rounded to 1/256 of a pixel, as <c>doc/architecture.md</c> says.
/// </para>
/// <para>
/// The pixels of the image that a cell needs lie in a rectangle. All of them are converted to linear light once, and then the filter reads them. If
/// there are too many, because an image is reduced without its smaller levels, the cell is divided.
/// </para>
/// </remarks>
internal sealed class ImageSampler
{
    private const int TileSize = TileBuilder.TileSize;

    // Enough for all pixels of a cell, unless a pixel of the target is larger than about three of the image.
    private const int MaxSourcePixels = 4096;

    // The pixels of the image that are needed, row by row, and where each column of them is in the image, or -1 for nowhere.
    private readonly Vector4[] _source = new Vector4[MaxSourcePixels];
    private readonly int[] _columns = new int[MaxSourcePixels];

    // The pixels of the cell, row by row: the result, the ones of the next level, and the ones of a part.
    private readonly Vector4[] _colors = new Vector4[TileSize * TileSize];
    private readonly Vector4[] _nextColors = new Vector4[TileSize * TileSize];
    private readonly Vector4[] _partColors = new Vector4[TileSize * TileSize];

    /// <summary>Computes the colors of an image for pixels of a cell.</summary>
    /// <param name="table">The paints of the frame.</param>
    /// <param name="index">The one of the image, or the one before its nine parts.</param>
    /// <param name="images">The images of the frame, with all levels that the paints need.</param>
    /// <param name="opacity">What the colors are multiplied by.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them get colors too.</param>
    /// <param name="cell">Gets the colors, multiplied by their alpha, as <see cref="TileBlendKernels"/> has them.</param>
    public void Compute(PaintTable table, int index, ReadOnlySpan<ImagePyramid> images, float opacity, int left, int top, TileBox box, Span<float> cell)
    {
        ReadOnlySpan<GpuPaint> paints = table.Paints;
        ref readonly var paint = ref paints[index];
        GpuPaintTarget target;
        int tint;
        var alreadyInTarget = false;
        if (GetKind(paint) == GpuPaintKind.ImageInParts)
        {
            (target, tint) = ReadParts(paint, paints.Slice((int)paint.FirstStop, 9), images, left, top, box);
        }
        else
        {
            ref readonly var image = ref AsImage(paint);
            (target, tint) = (image.Target, image.Tint);
            if (tint < 0 && TryReadEncodedDirect(image, images, left, top, box, _colors))
            {
                alreadyInTarget = true;
            }
            else
            {
                Read(image, images, left, top, box, _colors);
                alreadyInTarget = CanSkipToTarget(image, images);
            }
        }

        // The kernels always take four rows at once, and nothing in them may be NaN.
        _colors.AsSpan(((box.Top & ~3) * TileSize)..(box.Top * TileSize)).Clear();
        _colors.AsSpan(((box.LastRow + 1) * TileSize)..(((box.LastRow | 3) + 1) * TileSize)).Clear();
        TileBlendKernels.WriteRows(_colors, box, cell);
        if (tint >= 0)
        {
            GradientKernels.SetColor(cell, box, table.Stops[tint].Color);
        }
        else if (!alreadyInTarget)
        {
            GradientKernels.ToTarget(cell, box, target);
        }
        if (opacity != 1)
        {
            GradientKernels.Multiply(cell, box, opacity);
        }
    }

    /// <summary>Computes the colors of a perspective plane page for pixels of a cell, matching <c>Plane.glsl</c>.</summary>
    public void ComputePlane(in GpuPlanePaint plane, ReadOnlySpan<LightSurface> levels, float opacity, int left, int top, TileBox box, Span<float> cell)
    {
        float h00 = plane.Col0And1Lo.X, h01 = plane.Col0And1Lo.Y, h02 = plane.Col0And1Lo.Z, h10 = plane.Col0And1Lo.W;
        float h11 = plane.Col1Hi.X, h12 = plane.Col1Hi.Y;
        float h20 = plane.Col2AndLod.X, h21 = plane.Col2AndLod.Y, h22 = plane.Col2AndLod.Z;
        var maxLevel = Math.Min((int)plane.Col2AndLod.W, levels.Length - 1);
        float originX = plane.Origin.X, originY = plane.Origin.Y;
        float invPageW = 1f / plane.PageWidth, invPageH = 1f / plane.PageHeight;
        var pageSize = new Size32((int)plane.PageWidth, (int)plane.PageHeight);

        for (var row = box.Top; row <= box.LastRow; row++)
        {
            var dy = top + row + 0.5f - originY;
            var baseU = h10 * dy + h20;
            var baseV = h11 * dy + h21;
            var baseW = h12 * dy + h22;
            var rowOffset = row * TileSize;
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var dx = left + column + 0.5f - originX;
                var qw = h02 * dx + baseW;
                var sampleDx = dx;
                var sampleDy = dy;
                if (!(qw > 0))
                {
                    // Covered edge pixel whose center crossed the inverse horizon: step toward the qw > 0 corner inside the pixel.
                    sampleDx = dx + (h02 >= 0f ? 0.499f : -0.499f);
                    sampleDy = dy + (h12 >= 0f ? 0.499f : -0.499f);
                    qw = h02 * sampleDx + h12 * sampleDy + h22;
                    if (!(qw > 0))
                    {
                        _colors[rowOffset + column] = default;
                        continue;
                    }
                }
                var invQw = 1f / qw;
                var pu = (h00 * sampleDx + h10 * sampleDy + h20) * invQw;
                var pv = (h01 * sampleDx + h11 * sampleDy + h21) * invQw;

                var lod = 0f;
                if (maxLevel > 0)
                {
                    // Exact quotient-rule Jacobian (independent of neighbors so partial frames match full frames).
                    var dpuDx = (h00 - pu * h02) * invQw;
                    var dpvDx = (h01 - pv * h02) * invQw;
                    var dpuDy = (h10 - pu * h12) * invQw;
                    var dpvDy = (h11 - pv * h12) * invQw;
                    var rho = MathF.Max(MathF.Sqrt(dpuDx * dpuDx + dpvDx * dpvDx), MathF.Sqrt(dpuDy * dpuDy + dpvDy * dpvDy));
                    lod = ImageLevels.GetLevel(rho, maxLevel);
                }

                var level0 = (int)lod;
                var share = lod - level0;
                var color = SampleSurfaceBilinear(levels[level0], pageSize, level0, pu, pv, invPageW, invPageH);
                if (share > 0 && level0 + 1 < levels.Length)
                {
                    var nextColor = SampleSurfaceBilinear(levels[level0 + 1], pageSize, level0 + 1, pu, pv, invPageW, invPageH);
                    color = Vector4.Lerp(color, nextColor, share);
                }
                _colors[rowOffset + column] = color;
            }
        }

        var target = (GpuPaintTarget)(plane.Flags >> 16);
        if ((target & GpuPaintTarget.DisplayP3) != 0)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                ColorKernels.ToDisplayP3(MemoryMarshal.Cast<Vector4, Vector128<float>>(GetRow(_colors, row, box)));
            }
        }
        _colors.AsSpan(((box.Top & ~3) * TileSize)..(box.Top * TileSize)).Clear();
        _colors.AsSpan(((box.LastRow + 1) * TileSize)..(((box.LastRow | 3) + 1) * TileSize)).Clear();
        TileBlendKernels.WriteRows(_colors, box, cell);
        GradientKernels.ToTarget(cell, box, target);
        if (opacity != 1)
        {
            GradientKernels.Multiply(cell, box, opacity);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector4 SampleSurfaceBilinear(LightSurface surface, Size32 pageSize, int level, float pu, float pv, float invPageW, float invPageH)
        {
            var x = MathF.Floor(Math.Clamp(pu * ((pageSize.Width >> level) * invPageW), -1e9f, 1e9f) * 256f + 0.5f) * (1f / 256f) - 0.5f;
            var y = MathF.Floor(Math.Clamp(pv * ((pageSize.Height >> level) * invPageH), -1e9f, 1e9f) * 256f + 0.5f) * (1f / 256f) - 0.5f;
            var x0 = (int)MathF.Floor(x);
            var y0 = (int)MathF.Floor(y);
            var fx = x - x0;
            var fy = y - y0;

            // The surface has all pixels of the level that the frame reads: see PlaneMath.GetPageRegion.
            var pixels = surface.Pixels;
            var cx0 = Math.Clamp(x0, pixels.Left, pixels.Right - 1) - pixels.Left;
            var cx1 = Math.Clamp(x0 + 1, pixels.Left, pixels.Right - 1) - pixels.Left;
            var cy0 = Math.Clamp(y0, pixels.Top, pixels.Bottom - 1);
            var cy1 = Math.Clamp(y0 + 1, pixels.Top, pixels.Bottom - 1);

            var r0 = surface.GetRow(cy0);
            var r1 = cy1 == cy0 ? r0 : surface.GetRow(cy1);
            var topColor = Vector4.Lerp(r0[cx0], r0[cx1], fx);
            var botColor = Vector4.Lerp(r1[cx0], r1[cx1], fx);
            return Vector4.Lerp(topColor, botColor, fy);
        }
    }

    /// <summary>Computes the colors of an image for all pixels of a cell, in linear light and row by row.</summary>
    /// <param name="image">The image, without numbers that the target clips.</param>
    /// <param name="images">The images of the frame.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <returns>The colors, multiplied by their alpha. They are there until the next call, and can be overwritten.</returns>
    public Span<Vector4> ComputeLight(in GpuImage image, ReadOnlySpan<ImagePyramid> images, int left, int top)
    {
        Read(image, images, left, top, TileBox.All, _colors);
        return _colors;
    }

    // Each pixel shows the part in which its middle is. All parts have the same target and the same tint.
    [SkipLocalsInit]
    private (GpuPaintTarget Target, int Tint) ReadParts(in GpuPaint edges, ReadOnlySpan<GpuPaint> parts, ReadOnlySpan<ImagePyramid> images, int left, int top, TileBox box)
    {
        Span<byte> partOfPixel = stackalloc byte[TileSize * TileSize];
        Span<int> boxes = stackalloc int[9 * 4]; // For each part: the first column and row of its pixels, and the last ones
        for (var i = 0; i < boxes.Length; i++)
        {
            boxes[i] = (i & 2) == 0 ? TileSize : -1;
        }

        // Twice the same place, to compare it with both corners
        var matrix = edges.Matrix.AsVector128();
        var (perColumn, perRow) = (Vector128.Create(matrix.GetLower(), matrix.GetLower()), Vector128.Create(matrix.GetUpper(), matrix.GetUpper()));
        var offset = Vector128.Create(edges.Offset.X, edges.Offset.Y, edges.Offset.X, edges.Offset.Y);
        var corners = edges.Start.AsVector128();
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var place = perColumn * (left + column + 0.5f) + perRow * (top + row + 0.5f) + offset;
                var isBehind = Vector128.GreaterThanOrEqual(place, corners).ExtractMostSignificantBits();
                var part = (int)((isBehind & 1) + (isBehind >> 2 & 1) + 3 * ((isBehind >> 1 & 1) + (isBehind >> 3)));
                partOfPixel[row * TileSize + column] = (byte)part;
                var pixels = boxes.Slice(part * 4, 4);
                (pixels[0], pixels[1]) = (Math.Min(pixels[0], column), Math.Min(pixels[1], row));
                (pixels[2], pixels[3]) = (Math.Max(pixels[2], column), Math.Max(pixels[3], row));
            }
        }

        var (target, tint) = (GpuPaintTarget.None, -1);
        for (var part = 0; part < parts.Length; part++)
        {
            var pixels = boxes.Slice(part * 4, 4);
            if (pixels[2] < 0)
            {
                continue;
            }
            var partBox = new TileBox(pixels[0], pixels[1], pixels[2], pixels[3]);
            if (GetKind(parts[part]) == GpuPaintKind.Image)
            {
                ref readonly var image = ref AsImage(parts[part]);
                Read(image, images, left, top, partBox, _partColors);
                (target, tint) = (image.Target, image.Tint);
            }
            else
            {
                _partColors.AsSpan().Clear(); // It has no pixels
            }
            for (var row = partBox.Top; row <= partBox.LastRow; row++)
            {
                for (var i = row * TileSize + partBox.Left; i <= row * TileSize + partBox.LastColumn; i++)
                {
                    if (partOfPixel[i] == part)
                    {
                        _colors[i] = _partColors[i];
                    }
                }
            }
        }
        return (target, tint);
    }

    private static bool CanSkipToTarget(in GpuImage image, ReadOnlySpan<ImagePyramid> images)
    {
        if ((image.Target & GpuPaintTarget.Encoded) != 0)
        {
            return false;
        }
        if ((image.Target & GpuPaintTarget.Clipped) == 0)
        {
            return true;
        }
        var sourceIsP3 = (GpuImage.GetColors(image.Flags) & ImageColors.DisplayP3) != 0;
        var targetIsP3 = (image.Target & GpuPaintTarget.DisplayP3) != 0;
        if (sourceIsP3 != targetIsP3)
        {
            return false;
        }
        var filter = (GpuImageFilter)(image.Flags >> 20 & 0xF);
        if (filter == GpuImageFilter.Cubic)
        {
            return false;
        }
        var pixels = images[(int)image.Texture].GetLevel(image.FirstLevel);
        return pixels.Format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb;
    }

    // Exact float values produced by DecodeOpaque followed by SrgbLines.Encode for each 8-bit sRGB channel value.
    private static readonly float[] s_roundTripSrgb = CreateRoundTripSrgb();

    private static float[] CreateRoundTripSrgb()
    {
        var table = new float[256];
        var packed = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            packed[i] = (uint)i | (0xFFu << 24);
        }
        var decoded = new Vector4[256];
        SrgbKernels.DecodeOpaque(packed, false, decoded);
        ref var lines = ref SrgbLines.Reference;
        for (var i = 0; i < 256; i += 4)
        {
            var v = Vector128.Create(decoded[i].X, decoded[i + 1].X, decoded[i + 2].X, decoded[i + 3].X);
            var encoded = SrgbLines.Encode(v, ref lines);
            table[i] = encoded[0];
            table[i + 1] = encoded[1];
            table[i + 2] = encoded[2];
            table[i + 3] = encoded[3];
        }
        return table;
    }

    // For unblended 1:1 or nearest reads of opaque 8-bit sRGB images into EncodedSrgb targets, look up the exact
    // Encode(Decode(b)) value directly instead of decoding to linear light and running SrgbLines.Encode per pixel.
    [SkipLocalsInit]
    private bool TryReadEncodedDirect(in GpuImage image, ReadOnlySpan<ImagePyramid> images, int left, int top, TileBox box, Span<Vector4> colors)
    {
        if ((image.Target & GpuPaintTarget.Encoded) == 0 || image.NextShare > 0)
        {
            return false;
        }
        var sourceIsP3 = (GpuImage.GetColors(image.Flags) & ImageColors.DisplayP3) != 0;
        var targetIsP3 = (image.Target & GpuPaintTarget.DisplayP3) != 0;
        if (sourceIsP3 != targetIsP3)
        {
            return false;
        }
        var pyramid = images[(int)image.Texture];
        var level = new Level(image, pyramid, isNext: false, left, top);
        if (level.Pixels.Format is not (BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb)
            || level.Pixels.Alpha != BitmapAlpha.Opaque)
        {
            return false;
        }
        if (level.Filter != GpuImageFilter.Nearest)
        {
            if (level.Filter != GpuImageFilter.Linear || !level.IsExactPixelAligned(box))
            {
                return false;
            }
        }
        var isBgra = level.Pixels.Format == BitmapFormat.Bgra8Srgb;
        ref var table = ref MemoryMarshal.GetArrayDataReference(s_roundTripSrgb);

        if (level.IsUpright)
        {
            Span<int> cols = stackalloc int[TileSize];
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var px = level.GetPixel(column, box.Top, out _)[0];
                cols[column] = GetTiledPixel(level.HasTiles ? px + level.Part.Left : px, level.Part.Left, level.Part.Right, level.TileX);
            }
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var py = level.GetPixel(box.Left, row, out _)[1];
                var srcRow = GetTiledPixel(level.HasTiles ? py + level.Part.Top : py, level.Part.Top, level.Part.Bottom, level.TileY);
                var dst = colors.Slice(row * TileSize, TileSize);
                if (srcRow < 0)
                {
                    dst.Slice(box.Left, box.LastColumn - box.Left + 1).Clear();
                    continue;
                }
                var bytes = level.Pixels.GetRow(srcRow);
                for (var column = box.Left; column <= box.LastColumn; column++)
                {
                    var srcCol = cols[column];
                    dst[column] = srcCol < 0 ? default : DecodeOpaqueBytePixel(bytes, srcCol * 4, isBgra, ref table);
                }
            }
            return true;
        }
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            var dst = colors.Slice(row * TileSize, TileSize);
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var p = level.GetPixel(column, row, out _);
                var srcRow = GetTiledPixel(level.HasTiles ? p[1] + level.Part.Top : p[1], level.Part.Top, level.Part.Bottom, level.TileY);
                var srcCol = GetTiledPixel(level.HasTiles ? p[0] + level.Part.Left : p[0], level.Part.Left, level.Part.Right, level.TileX);
                dst[column] = srcRow < 0 || srcCol < 0 ? default : DecodeOpaqueBytePixel(level.Pixels.GetRow(srcRow), srcCol * 4, isBgra, ref table);
            }
        }
        return true;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static Vector4 DecodeOpaqueBytePixel(ReadOnlySpan<byte> bytes, int offset, bool isBgra, ref float table)
        {
            var b0 = bytes[offset];
            var b1 = bytes[offset + 1];
            var b2 = bytes[offset + 2];
            var r = isBgra ? b2 : b0;
            var b = isBgra ? b0 : b2;
            return new(Unsafe.Add(ref table, r), Unsafe.Add(ref table, b1), Unsafe.Add(ref table, b), 1f);
        }
    }

    private void Read(in GpuImage image, ReadOnlySpan<ImagePyramid> images, int left, int top, TileBox box, Span<Vector4> colors)
    {
        var pyramid = images[(int)image.Texture];
        ReadLevel(new(image, pyramid, isNext: false, left, top), box, colors);
        if (image.NextShare > 0)
        {
            ReadLevel(new(image, pyramid, isNext: true, left, top), box, _nextColors);
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                MixRows(GetRow(colors, row, box), GetRow(_nextColors, row, box), image.NextShare, GetRow(colors, row, box));
            }
        }
        var sourceIsP3 = (GpuImage.GetColors(image.Flags) & ImageColors.DisplayP3) != 0;
        var targetIsP3 = (image.Target & GpuPaintTarget.DisplayP3) != 0;
        if (sourceIsP3 != targetIsP3)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var span = MemoryMarshal.Cast<Vector4, Vector128<float>>(GetRow(colors, row, box));
                if (sourceIsP3)
                {
                    ColorKernels.FromDisplayP3(span);
                }
                else
                {
                    ColorKernels.ToDisplayP3(span);
                }
            }
        }
    }

    private void ReadLevel(in Level level, TileBox box, Span<Vector4> colors)
    {
        // Each step of the formula for a place keeps the order of two numbers, also when it rounds. So the corners have the smallest and the largest one.
        Vector128<int> corner0 = level.GetPixel(box.Left, box.Top, out _), corner1 = level.GetPixel(box.LastColumn, box.Top, out _);
        Vector128<int> corner2 = level.GetPixel(box.Left, box.LastRow, out _), corner3 = level.GetPixel(box.LastColumn, box.LastRow, out _);
        var first = Vector128.Min(Vector128.Min(corner0, corner1), Vector128.Min(corner2, corner3));
        var last = Vector128.Max(Vector128.Max(corner0, corner1), Vector128.Max(corner2, corner3));
        var (before, after) = level.Filter switch { GpuImageFilter.Nearest => (0, 0), GpuImageFilter.Cubic => (1, 2), _ => (0, 1) };
        long width = (long)last[0] - first[0] + 1 + before + after, height = (long)last[1] - first[1] + 1 + before + after;
        int columns = box.LastColumn - box.Left, rows = box.LastRow - box.Top;
        if (width * height > MaxSourcePixels && columns + rows > 0)
        {
            var (boxLeft, boxTop) = (box.Left, box.Top);
            var (lastColumn, lastRow) = columns >= rows ? (boxLeft + columns / 2, box.LastRow) : (box.LastColumn, boxTop + rows / 2);
            ReadLevel(level, new(boxLeft, boxTop, lastColumn, lastRow), colors);
            ReadLevel(level, columns >= rows ? new(lastColumn + 1, boxTop, box.LastColumn, box.LastRow) : new(boxLeft, lastRow + 1, box.LastColumn, box.LastRow), colors);
            return;
        }

        var source = _source.AsSpan(0, (int)(width * height));
        first -= Vector128.Create(before);
        ReadSource(level, first[0], first[1], (int)width, source);
        switch (level.Filter)
        {
            case GpuImageFilter.Nearest:
                SampleNearest(level, box, source, (int)width, first, colors);
                break;
            case GpuImageFilter.Cubic:
                SampleCubic(level, box, source, (int)width, first, colors);
                break;
            default:
                SampleLinear(level, box, source, (int)width, first, colors);
                break;
        }
    }

    // Converts a rectangle of the endless plane that the image fills with its columns and rows.
    private void ReadSource(in Level level, int left, int top, int width, Span<Vector4> source)
    {
        var columns = _columns.AsSpan(0, width);
        if (level.HasTiles)
        {
            (left, top) = (left + level.Part.Left, top + level.Part.Top); // A place counts from there
        }
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = GetTiledPixel(left + i, level.Part.Left, level.Part.Right, level.TileX);
        }
        var lastRow = -1;
        for (var y = 0; y < source.Length / width; y++)
        {
            var colors = source.Slice(y * width, width);
            var row = GetTiledPixel(top + y, level.Part.Top, level.Part.Bottom, level.TileY);
            if (row < 0)
            {
                colors.Clear();
            }
            else if (row == lastRow)
            {
                source.Slice((y - 1) * width, width).CopyTo(colors);
            }
            else
            {
                ReadRow(level.Pixels, row, columns, colors);
            }
            lastRow = row;
        }
    }

    private static void ReadRow(in ImagePixels pixels, int row, ReadOnlySpan<int> columns, Span<Vector4> colors)
    {
        var bytes = pixels.GetRow(row);
        var size = pixels.BytesPerPixel;
        for (int start = 0, end; start < columns.Length; start = end)
        {
            // Pixels beside each other are converted together, from left to right or from right to left.
            var column = columns[start];
            end = start + 1;
            if (column < 0)
            {
                colors[start] = default;
                continue;
            }

            // From one column to the next, the pixel goes up by one at most. So if the last one is that much higher, all between them are beside each other.
            if (columns[^1] - column == columns.Length - end)
            {
                end = columns.Length;
            }
            while (end < columns.Length && columns[end] == column + end - start)
            {
                end++;
            }
            var isBackward = end == start + 1;
            while (isBackward && end < columns.Length && columns[end] >= 0 && columns[end] == column - (end - start))
            {
                end++;
            }
            var run = colors[start..end];
            ImageShrinker.ReadRow(bytes.Slice((isBackward ? column - run.Length + 1 : column) * size, run.Length * size), pixels.Format, pixels.Alpha, run, pixels.IsEncodedFloat);
            if (isBackward)
            {
                run.Reverse();
            }

            // Beside the image, its last pixel goes on.
            for (; end < columns.Length && columns[end] == columns[end - 1]; end++)
            {
                colors[end] = colors[end - 1];
            }
        }
    }

    // The pixel of the image that is shown at a place in a row or a column, or -1 for none.
    private static int GetTiledPixel(int index, int first, int end, ImageTile tile)
    {
        var size = end - first;
        switch (tile)
        {
            case ImageTile.Repeat:
                return first + Wrap((long)index - first, size);
            case ImageTile.Mirror:
                var wrapped = Wrap((long)index - first, 2 * size);
                return first + Math.Min(wrapped, 2 * size - 1 - wrapped);
            case ImageTile.None when index < first || index >= end:
                return -1;
            default:
                return Math.Clamp(index, first, end - 1);
        }

        static int Wrap(long index, int size)
        {
            var rest = (int)(index % size);
            return rest < 0 ? rest + size : rest;
        }
    }

    [SkipLocalsInit]
    private static void SampleNearest(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        if (level.IsUpright)
        {
            // Each row of the cell shows pixels of one row of the image, and the same for the columns.
            Span<int> pixels = stackalloc int[TileSize];
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                pixels[column] = level.GetPixel(column, box.Top, out _)[0] - first[0];
            }
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var line = source.Slice((level.GetPixel(box.Left, row, out _)[1] - first[1]) * width, width);
                for (var column = box.Left; column <= box.LastColumn; column++)
                {
                    colors[row * TileSize + column] = line[pixels[column]];
                }
            }
            return;
        }
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var pixel = level.GetPixel(column, row, out _) - first;
                colors[row * TileSize + column] = source[pixel[1] * width + pixel[0]];
            }
        }
    }

    private static void SampleLinear(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        if (level.IsUpright)
        {
            SampleLinearUpright(level, box, source, width, first, colors);
            return;
        }
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var pixel = level.GetPixel(column, row, out var share) - first;
                var above = source.Slice(pixel[1] * width + pixel[0], width + 2);
                var (shareX, shareY) = (share[0], share[1]);
                colors[row * TileSize + column] = Mix(Mix(above[0].AsVector128(), above[1].AsVector128(), shareX),
                    Mix(above[width].AsVector128(), above[width + 1].AsVector128(), shareX), shareY).AsVector4();
            }
        }
    }

    // Each row of the image is mixed in x once, and serves all rows of the cell that lie beside it. The bits are the same as for one pixel after the other.
    [SkipLocalsInit]
    private static void SampleLinearUpright(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        if (level.IsExactPixelAligned(box))
        {
            SampleNearest(level, box, source, width, first, colors);
            return;
        }
        Span<int> pixels = stackalloc int[TileSize];
        Span<float> shares = stackalloc float[TileSize];
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            pixels[column] = level.GetPixel(column, box.Top, out var share)[0] - first[0];
            shares[column] = share[0];
        }

        // Two rows of the image are beside each other, so one of them is even and the other one odd.
        Span<Vector4> mixed = stackalloc Vector4[2 * TileSize];
        Span<int> mixedRows = [-1, -1];
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            var y = level.GetPixel(box.Left, row, out var share)[1] - first[1];
            for (var i = y; i <= y + 1; i++)
            {
                if (mixedRows[i & 1] != i)
                {
                    mixedRows[i & 1] = i;
                    MixColumns(source.Slice(i * width, width), pixels, shares, box, mixed.Slice((i & 1) * TileSize, TileSize));
                }
            }
            MixRows(GetRow(mixed, y & 1, box), GetRow(mixed, ~y & 1, box), share[1], GetRow(colors, row, box));
        }
    }

    private static void MixColumns(ReadOnlySpan<Vector4> line, ReadOnlySpan<int> pixels, ReadOnlySpan<float> shares, TileBox box, Span<Vector4> mixed)
    {
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var pair = line.Slice(pixels[column], 2);
            mixed[column] = Mix(pair[0].AsVector128(), pair[1].AsVector128(), shares[column]).AsVector4();
        }
    }

    private static void MixRows(ReadOnlySpan<Vector4> from, ReadOnlySpan<Vector4> to, float share, Span<Vector4> colors)
    {
        from = from[..colors.Length];
        to = to[..colors.Length];
        var (fromShare, toShare) = (Vector128.Create(1 - share), Vector128.Create(share));
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = (from[i].AsVector128() * fromShare + to[i].AsVector128() * toShare).AsVector4();
        }
    }

    // The pixels of a box in one row of a cell.
    private static Span<Vector4> GetRow(Span<Vector4> colors, int row, TileBox box) => colors.Slice(row * TileSize + box.Left, box.LastColumn + 1 - box.Left);

    private static void SampleCubic(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        if (level.IsUpright)
        {
            SampleCubicUpright(level, box, source, width, first, colors);
            return;
        }
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                // The first of the 16 pixels is one above and one at the left.
                var pixel = level.GetPixel(column, row, out var share) - first - Vector128<int>.One;
                var pixels = source[(pixel[1] * width + pixel[0])..];
                Vector128<float> sharesX = GetCubicShares(share[0]), sharesY = GetCubicShares(share[1]);
                colors[row * TileSize + column] = Clip(Mix(Mix(pixels, sharesX), Mix(pixels[width..], sharesX), Mix(pixels[(2 * width)..], sharesX), Mix(pixels[(3 * width)..], sharesX), sharesY), level.HasExtendedRange);
            }
        }
    }

    // As SampleLinearUpright, with four rows of the image for each row of the cell.
    [SkipLocalsInit]
    private static void SampleCubicUpright(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        Span<int> pixels = stackalloc int[TileSize];
        Span<Vector128<float>> shares = stackalloc Vector128<float>[TileSize];
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            pixels[column] = level.GetPixel(column, box.Top, out var share)[0] - first[0] - 1;
            shares[column] = GetCubicShares(share[0]);
        }

        Span<Vector4> mixed = stackalloc Vector4[4 * TileSize];
        Span<int> mixedRows = [-1, -1, -1, -1];
        for (var row = box.Top; row <= box.LastRow; row++)
        {
            var y = level.GetPixel(box.Left, row, out var share)[1] - first[1] - 1;
            for (var i = y; i < y + 4; i++)
            {
                if (mixedRows[i & 3] != i)
                {
                    mixedRows[i & 3] = i;
                    var line = source.Slice(i * width, width);
                    for (var column = box.Left; column <= box.LastColumn; column++)
                    {
                        mixed[(i & 3) * TileSize + column] = Mix(line[pixels[column]..], shares[column]).AsVector4();
                    }
                }
            }
            ReadOnlySpan<Vector4> line0 = GetRow(mixed, y & 3, box), line1 = GetRow(mixed, y + 1 & 3, box), line2 = GetRow(mixed, y + 2 & 3, box), line3 = GetRow(mixed, y + 3 & 3, box);
            var result = GetRow(colors, row, box);
            var sharesY = GetCubicShares(share[1]);
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = Clip(Mix(line0[i].AsVector128(), line1[i].AsVector128(), line2[i].AsVector128(), line3[i].AsVector128(), sharesY), level.HasExtendedRange);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Mix(ReadOnlySpan<Vector4> pixels, Vector128<float> shares)
    {
        pixels = pixels[..4];
        return Mix(pixels[0].AsVector128(), pixels[1].AsVector128(), pixels[2].AsVector128(), pixels[3].AsVector128(), shares);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Mix(Vector128<float> color0, Vector128<float> color1, Vector128<float> color2, Vector128<float> color3, Vector128<float> shares)
        => color0 * shares[0] + color1 * shares[1] + color2 * shares[2] + color3 * shares[3];

    // The curve goes beyond the pixels at an edge.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector4 Clip(Vector128<float> color, bool hasExtendedRange)
    {
        var alpha = Math.Clamp(color[3], 0, 1);
        if (!hasExtendedRange)
        {
            color = VectorHelper.Min(VectorHelper.Max(color, Vector128<float>.Zero), Vector128.Create(alpha));
        }
        return color.WithElement(3, alpha).AsVector4();
    }

    // The shares of the four pixels around a place, on the curve of Catmull and Rom.
    private static Vector128<float> GetCubicShares(float place) => Vector128.Create(
        place * (-0.5f + place * (1 - 0.5f * place)),
        1 + place * place * (-2.5f + 1.5f * place),
        place * (0.5f + place * (2 - 1.5f * place)),
        place * place * (-0.5f + 0.5f * place));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> Mix(Vector128<float> from, Vector128<float> to, float share) => from * (1 - share) + to * share;

    private static GpuPaintKind GetKind(in GpuPaint paint) => (GpuPaintKind)(paint.Flags & 0xFF);

    private static ref readonly GpuImage AsImage(in GpuPaint paint) => ref Unsafe.As<GpuPaint, GpuImage>(ref Unsafe.AsRef(in paint));

    // One of the two levels, and the way from the pixels of a cell to its pixels.
    private readonly struct Level
    {
        private readonly Vector128<float> _perColumn;
        private readonly Vector128<float> _perRow;
        private readonly Vector128<float> _offset;
        private readonly Vector128<float> _scale;
        private readonly Vector128<float> _shift;
        private readonly int _left;
        private readonly int _top;
        private readonly bool _isRounded;

        // How many times each pixel is repeated before the filter, or 0 if it is not GpuImageFilter.Pixelated
        private readonly Vector128<float> _multiple;

        public readonly ImagePixels Pixels;

        /// <summary>The pixels that can be read.</summary>
        public readonly Rect32 Part;

        public readonly GpuImageFilter Filter;
        public readonly ImageTile TileX;
        public readonly ImageTile TileY;
        public readonly bool HasExtendedRange;

        /// <summary>Whether a place counts from the first pixel of the part, which is one tile of an endless plane.</summary>
        public readonly bool HasTiles;

        /// <summary>Whether the image is not turned, so that a column of the cell decides about x alone, and a row about y.</summary>
        public bool IsUpright => _perColumn[1] == 0 && _perRow[0] == 0;

        /// <summary>Whether every pixel in <paramref name="box"/> lands on an exact integer texel center (zero horizontal and vertical blend share).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsExactPixelAligned(TileBox box)
        {
            if (!IsUpright || _perColumn[0] * _scale[0] != 1f || _perRow[1] * _scale[1] != 1f)
            {
                return false;
            }
            _ = GetPixel(box.Left, box.Top, out var firstShare);
            if (firstShare[0] != 0f || firstShare[1] != 0f)
            {
                return false;
            }
            _ = GetPixel(box.LastColumn, box.LastRow, out var lastShare);
            return lastShare[0] == 0f && lastShare[1] == 0f;
        }

        public Level(in GpuImage image, ImagePyramid pyramid, bool isNext, int left, int top)
        {
            var level = image.FirstLevel + (isNext ? 1 : 0);
            Pixels = pyramid.GetLevel(level);
            var (first, end) = isNext ? (image.NextFirst, image.NextEnd) : (image.First, image.End);
            Part = GpuImage.UnpackRect(first, end);
            Filter = (GpuImageFilter)(image.Flags >> 20 & 0xF);
            (TileX, TileY) = ((ImageTile)(image.Flags >> 8 & 0xF), (ImageTile)(image.Flags >> 24 & 0xF));
            HasExtendedRange = (GpuImage.GetColors(image.Flags) & ImageColors.Extended) != 0;
            HasTiles = GpuImage.HasTiles(image.Flags);

            (_left, _top) = (left, top);
            _perColumn = Vector128.Create(image.Matrix.X, image.Matrix.Y, 0, 0);
            _perRow = Vector128.Create(image.Matrix.Z, image.Matrix.W, 0, 0);
            _offset = Vector128.Create(image.Offset.X, image.Offset.Y, 0, 0);

            // A place between two pixels belongs to the second one, also if the matrix is not exact. The other filters begin at the middle of a pixel.
            var isNearest = Filter == GpuImageFilter.Nearest;
            var (size, largestSize) = HasTiles ? (Part.Size, new Size32((int)(image.Size & 0xFFFF), (int)(image.Size >> 16))) : (Pixels.Size, pyramid.Size);
            if (pyramid.PartialLevels > 0 && level > 0)
            {
                // A clamped side keeps the last partial square. A tiled side keeps the period of the tile.
                var mask = (1 << Math.Min(level, pyramid.PartialLevels)) - 1;
                largestSize = new(TileX == ImageTile.Clamp ? (largestSize.Width + mask) & ~mask : largestSize.Width,
                    TileY == ImageTile.Clamp ? (largestSize.Height + mask) & ~mask : largestSize.Height);
            }
            _scale = isNearest ? Vector128<float>.One : Vector128.Create((float)size.Width / largestSize.Width, (float)size.Height / largestSize.Height, 1, 1);
            _shift = Vector128.Create(isNearest ? 1f / 1024 : -0.5f);
            _isRounded = Filter is GpuImageFilter.Linear or GpuImageFilter.Pixelated;
            if (Filter == GpuImageFilter.Pixelated)
            {
                _multiple = Vector128.Create((float)image.NextFirst, (float)image.NextEnd, 1, 1);
            }
        }

        /// <summary>Gets the pixel at the upper left of the place that a pixel of the cell shows, as x and y.</summary>
        /// <param name="column">The column in the cell.</param>
        /// <param name="row">The row in the cell.</param>
        /// <param name="share">How far the place is from there to the next pixel, from 0 to 1.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<int> GetPixel(int column, int row, out Vector128<float> share)
        {
            var place = _perColumn * (_left + column + 0.5f) + _perRow * (_top + row + 0.5f) + _offset;
            place = VectorHelper.Min(VectorHelper.Max(place, Vector128.Create(-1e9f)), Vector128.Create(1e9f)); // It becomes an integer
            place *= _scale;
            if (_isRounded)
            {
                if (_multiple[0] > 0)
                {
                    // Only half a pixel of the enlarged image at each edge of a pixel is mixed. This keeps the order of two numbers.
                    var first = Vector128.Floor(place);
                    var way = (place - first) * _multiple;
                    var half = Vector128.Create(0.5f);
                    place = first + half + VectorHelper.Min(way - half, Vector128<float>.Zero) + VectorHelper.Max(way - _multiple + half, Vector128<float>.Zero);
                }
                place = Vector128.Floor(place * 256 + Vector128.Create(0.5f)) * (1f / 256);
            }
            place += _shift;
            var pixel = Vector128.Floor(place);
            share = place - pixel;
            return Vector128.ConvertToInt32(pixel);
        }
    }
}
