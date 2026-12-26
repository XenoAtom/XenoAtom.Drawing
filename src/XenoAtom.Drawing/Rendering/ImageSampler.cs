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
/// four pixels are mixed, a place is rounded to 1/256 of a pixel, as <c>doc/rendering.md</c> says.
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

    // The pixels of the cell, column by column: the result, the ones of the next level, and the ones of a part.
    private readonly Vector4[] _colors = new Vector4[TileSize * TileSize];
    private readonly Vector4[] _nextColors = new Vector4[TileSize * TileSize];
    private readonly Vector4[] _partColors = new Vector4[TileSize * TileSize];

    /// <summary>Computes the colors of an image for pixels of a cell.</summary>
    /// <param name="paints">The paints of the frame.</param>
    /// <param name="index">The one of the image, or the one before its nine parts.</param>
    /// <param name="images">The images of the frame, with all levels that the paints need.</param>
    /// <param name="opacity">What the colors are multiplied by.</param>
    /// <param name="left">The first column of pixels of the cell.</param>
    /// <param name="top">Its first row.</param>
    /// <param name="box">The pixels that are needed. Up to three rows above and below them get colors too.</param>
    /// <param name="cell">Gets the colors, multiplied by their alpha, as <see cref="TileBlendKernels"/> has them.</param>
    public void Compute(ReadOnlySpan<GpuPaint> paints, int index, ReadOnlySpan<ImagePyramid> images, float opacity, int left, int top, TileBox box, Span<float> cell)
    {
        ref readonly var paint = ref paints[index];
        GpuPaintTarget target;
        if (GetKind(paint) == GpuPaintKind.ImageInParts)
        {
            target = ReadParts(paint, paints.Slice((int)paint.FirstStop, 9), images, left, top, box);
        }
        else
        {
            ref readonly var image = ref AsImage(paint);
            Read(image, images, left, top, box, _colors);
            target = GetTarget(image);
        }

        // The kernels always take four rows at once, and nothing in them may be NaN.
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            var pixels = _colors.AsSpan(column * TileSize, TileSize);
            pixels[(box.Top & ~3)..box.Top].Clear();
            pixels[(box.LastRow + 1)..((box.LastRow | 3) + 1)].Clear();
        }
        TileBlendKernels.WriteColumns(_colors, box, cell);
        GradientKernels.ToTarget(cell, box, target);
        if (opacity != 1)
        {
            GradientKernels.Multiply(cell, box, opacity);
        }
    }

    // Each pixel shows the part in which its middle is.
    [SkipLocalsInit]
    private GpuPaintTarget ReadParts(in GpuPaint edges, ReadOnlySpan<GpuPaint> parts, ReadOnlySpan<ImagePyramid> images, int left, int top, TileBox box)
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
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var place = perColumn * (left + column + 0.5f) + perRow * (top + row + 0.5f) + offset;
                var isBehind = Vector128.GreaterThanOrEqual(place, corners).ExtractMostSignificantBits();
                var part = (int)((isBehind & 1) + (isBehind >> 2 & 1) + 3 * ((isBehind >> 1 & 1) + (isBehind >> 3)));
                partOfPixel[column * TileSize + row] = (byte)part;
                var pixels = boxes.Slice(part * 4, 4);
                (pixels[0], pixels[1]) = (Math.Min(pixels[0], column), Math.Min(pixels[1], row));
                (pixels[2], pixels[3]) = (Math.Max(pixels[2], column), Math.Max(pixels[3], row));
            }
        }

        var target = GpuPaintTarget.None;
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
                target = GetTarget(image);
            }
            else
            {
                _partColors.AsSpan().Clear(); // It has no pixels
            }
            for (var column = partBox.Left; column <= partBox.LastColumn; column++)
            {
                for (var i = column * TileSize + partBox.Top; i <= column * TileSize + partBox.LastRow; i++)
                {
                    if (partOfPixel[i] == part)
                    {
                        _colors[i] = _partColors[i];
                    }
                }
            }
        }
        return target;
    }

    private void Read(in GpuImage image, ReadOnlySpan<ImagePyramid> images, int left, int top, TileBox box, Span<Vector4> colors)
    {
        var pyramid = images[(int)image.Texture];
        ReadLevel(new(image, pyramid, isNext: false, left, top), box, colors);
        if (image.NextShare > 0)
        {
            ReadLevel(new(image, pyramid, isNext: true, left, top), box, _nextColors);
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                for (var i = column * TileSize + box.Top; i <= column * TileSize + box.LastRow; i++)
                {
                    colors[i] = Mix(colors[i].AsVector128(), _nextColors[i].AsVector128(), image.NextShare).AsVector4();
                }
            }
        }
        if (GpuImage.GetColors(image.Flags) == ImageColors.DisplayP3)
        {
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                ColorKernels.FromDisplayP3(MemoryMarshal.Cast<Vector4, Vector128<float>>(colors[(column * TileSize + box.Top)..(column * TileSize + box.LastRow + 1)]));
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
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = GetTiledPixel(left + i, level.Part.Left, level.Part.Right, level.Pixels.Size.Width, level.TileX);
        }
        var lastRow = -1;
        for (var y = 0; y < source.Length / width; y++)
        {
            var colors = source.Slice(y * width, width);
            var row = GetTiledPixel(top + y, level.Part.Top, level.Part.Bottom, level.Pixels.Size.Height, level.TileY);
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
        var size = pixels.Format.BytesPerPixel;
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
            ImageShrinker.ReadRow(bytes.Slice((isBackward ? column - run.Length + 1 : column) * size, run.Length * size), pixels.Format, pixels.Alpha, run);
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
    private static int GetTiledPixel(int index, int first, int end, int size, ImageTile tile)
    {
        switch (tile)
        {
            case ImageTile.Repeat:
                return Wrap(index, size);
            case ImageTile.Mirror:
                var wrapped = Wrap(index, 2L * size);
                return (int)Math.Min(wrapped, 2L * size - 1 - wrapped);
            case ImageTile.None when index < 0 || index >= size:
                return -1;
            default:
                return Math.Clamp(index, first, end - 1);
        }

        static int Wrap(long index, long size)
        {
            var rest = index % size;
            return (int)(rest < 0 ? rest + size : rest);
        }
    }

    [SkipLocalsInit]
    private static void SampleNearest(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        if (level.IsUpright)
        {
            // Each row of the cell shows pixels of one row of the image, and the same for the columns.
            Span<int> rows = stackalloc int[TileSize];
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                rows[row] = (level.GetPixel(box.Left, row, out _)[1] - first[1]) * width;
            }
            for (var column = box.Left; column <= box.LastColumn; column++)
            {
                var pixels = source[(level.GetPixel(column, box.Top, out _)[0] - first[0])..];
                for (var row = box.Top; row <= box.LastRow; row++)
                {
                    colors[column * TileSize + row] = pixels[rows[row]];
                }
            }
            return;
        }
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var pixel = level.GetPixel(column, row, out _) - first;
                colors[column * TileSize + row] = source[pixel[1] * width + pixel[0]];
            }
        }
    }

    private static void SampleLinear(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                var pixel = level.GetPixel(column, row, out var share) - first;
                var above = source.Slice(pixel[1] * width + pixel[0], width + 2);
                var (shareX, shareY) = (share[0], share[1]);
                colors[column * TileSize + row] = Mix(Mix(above[0].AsVector128(), above[1].AsVector128(), shareX),
                    Mix(above[width].AsVector128(), above[width + 1].AsVector128(), shareX), shareY).AsVector4();
            }
        }
    }

    private static void SampleCubic(in Level level, TileBox box, ReadOnlySpan<Vector4> source, int width, Vector128<int> first, Span<Vector4> colors)
    {
        for (var column = box.Left; column <= box.LastColumn; column++)
        {
            for (var row = box.Top; row <= box.LastRow; row++)
            {
                // The first of the 16 pixels is one above and one at the left.
                var pixel = level.GetPixel(column, row, out var share) - first - Vector128<int>.One;
                var pixels = source[(pixel[1] * width + pixel[0])..];
                Vector128<float> sharesX = GetCubicShares(share[0]), sharesY = GetCubicShares(share[1]);
                var color = Vector128<float>.Zero;
                for (var y = 0; y < 4; y++)
                {
                    var line = pixels.Slice(y * width, 4);
                    color += (line[0].AsVector128() * sharesX[0] + line[1].AsVector128() * sharesX[1] + line[2].AsVector128() * sharesX[2] + line[3].AsVector128() * sharesX[3]) * sharesY[y];
                }

                // The curve goes beyond the pixels at an edge.
                var alpha = Math.Clamp(color[3], 0, 1);
                if (!level.HasExtendedRange)
                {
                    color = Vector128.Min(Vector128.Max(color, Vector128<float>.Zero), Vector128.Create(alpha));
                }
                colors[column * TileSize + row] = color.WithElement(3, alpha).AsVector4();
            }
        }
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

    private static GpuPaintTarget GetTarget(in GpuImage image) => (GpuPaintTarget)(image.Flags >> 16 & 0xF);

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

        public readonly ImagePixels Pixels;

        /// <summary>The pixels that can be read.</summary>
        public readonly Rect32 Part;

        public readonly GpuImageFilter Filter;
        public readonly ImageTile TileX;
        public readonly ImageTile TileY;
        public readonly bool HasExtendedRange;

        /// <summary>Whether the image is not turned, so that a column of the cell decides about x alone, and a row about y.</summary>
        public bool IsUpright => _perColumn[1] == 0 && _perRow[0] == 0;

        public Level(in GpuImage image, ImagePyramid pyramid, bool isNext, int left, int top)
        {
            Pixels = pyramid.GetLevel((int)image.Level + (isNext ? 1 : 0));
            var (first, end) = isNext ? (image.NextFirst, image.NextEnd) : (image.First, image.End);
            Part = GpuImage.UnpackRect(first, end);
            Filter = (GpuImageFilter)(image.Flags >> 20 & 0xF);
            (TileX, TileY) = ((ImageTile)(image.Flags >> 8 & 0xF), (ImageTile)(image.Flags >> 24 & 0xF));
            HasExtendedRange = GpuImage.GetColors(image.Flags) == ImageColors.Extended;

            (_left, _top) = (left, top);
            _perColumn = Vector128.Create(image.Matrix.X, image.Matrix.Y, 0, 0);
            _perRow = Vector128.Create(image.Matrix.Z, image.Matrix.W, 0, 0);
            _offset = Vector128.Create(image.Offset.X, image.Offset.Y, 0, 0);

            // A place between two pixels belongs to the second one, also if the matrix is not exact. The other filters begin at the middle of a pixel.
            var isNearest = Filter == GpuImageFilter.Nearest;
            _scale = isNearest ? Vector128<float>.One : Vector128.Create((float)Pixels.Size.Width / pyramid.Size.Width, (float)Pixels.Size.Height / pyramid.Size.Height, 1, 1);
            _shift = Vector128.Create(isNearest ? 1f / 1024 : -0.5f);
            _isRounded = Filter == GpuImageFilter.Linear;
        }

        /// <summary>Gets the pixel at the upper left of the place that a pixel of the cell shows, as x and y.</summary>
        /// <param name="column">The column in the cell.</param>
        /// <param name="row">The row in the cell.</param>
        /// <param name="share">How far the place is from there to the next pixel, from 0 to 1.</param>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector128<int> GetPixel(int column, int row, out Vector128<float> share)
        {
            var place = _perColumn * (_left + column + 0.5f) + _perRow * (_top + row + 0.5f) + _offset;
            place = Vector128.Min(Vector128.Max(place, Vector128.Create(-1e9f)), Vector128.Create(1e9f)); // It becomes an integer
            place *= _scale;
            if (_isRounded)
            {
                place = Vector128.Floor(place * 256 + Vector128.Create(0.5f)) * (1f / 256);
            }
            place += _shift;
            var pixel = Vector128.Floor(place);
            share = place - pixel;
            return Vector128.ConvertToInt32(pixel);
        }
    }
}
