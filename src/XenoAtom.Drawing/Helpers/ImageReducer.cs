// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Makes small levels of a part of a large image with the processor. If there is enough to do, the thread pool helps.</summary>
/// <remarks>
/// <para>
/// A pixel of the level n is the mean of 2^n × 2^n pixels of the image, in linear light. This square begins at a multiple of 2^n. Where the image ends in it, the
/// pixel is the mean of what is there. The mean is rounded once, so a pixel has the same bits in each part and beside each other level.
/// </para>
/// <para>
/// <see cref="ImageShrinker"/> rounds after each halving, and stretches the pixels of an image with an odd size. So its pixels can differ by a step.
/// </para>
/// <para>It keeps its memory for the next call, up to half a megabyte for each thread.</para>
/// </remarks>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
internal sealed unsafe class ImageReducer(int costPerHelper = SharedWork.DefaultCostPerHelper) : SharedWork(maxHelpers: 0, costPerHelper)
{
    /// <summary>The last level for which the sums of opaque images with 8 bits have room in an <see cref="int"/>.</summary>
    public const int MaxLevelOfWholeNumbers = 7;

    // The pixels of the image that a thread takes at once. Its sums then stay in the cache.
    private const int TileWidth = 4096;
    private const int TileHeight = 64;

    // Raw reduction tiles at 64 rows (level 6), keeping full thread parallelism; any levels above 6 fold from those unrounded sums on the caller thread.
    private const int RawSplitLevel = 6;

    // One for each thread.
    private Worker[] _workers = [new()];
    private Vector128<int>[] _splitSums = [];
    private RawLongSum[] _aboveSums = [];
    private Job _job;

    /// <summary>Gets the pixels of a level that a part of the image has.</summary>
    /// <param name="area">The part, in pixels of the image. It begins at multiples of 2^<paramref name="level"/>.</param>
    /// <param name="level">The level.</param>
    public static Rect32 GetPixels(Rect32 area, int level)
    {
        var last = (1 << level) - 1;
        return new(area.Left >> level, area.Top >> level, (int)(((long)area.Right + last) >> level), (int)(((long)area.Bottom + last) >> level));
    }

    /// <summary>Gets the format of the levels: 8 bits with the primaries of the image, or half floats if it has more bits or <paramref name="isFloat"/> is true.</summary>
    /// <param name="format">The format of the image.</param>
    /// <param name="keepGray">Whether a gray bitmap stays gray.</param>
    /// <param name="isFloat">Whether to force half-float output (used for translucent gain map bases).</param>
    public static BitmapFormat GetFormat(BitmapFormat format, bool keepGray = false, bool isFloat = false)
        => format.NeedsFloat || isFloat ? BitmapFormat.RgbaF16Linear
            : format == BitmapFormat.Rgba8DisplayP3 || (keepGray && format == BitmapFormat.Gray8Srgb) ? format
            : BitmapFormat.Rgba8Srgb;

    /// <summary>Gets the number of bytes of some levels.</summary>
    /// <param name="format">The format of the image.</param>
    /// <param name="area">The part of the image.</param>
    /// <param name="level">The first level.</param>
    /// <param name="count">The number of levels.</param>
    /// <param name="isFloat">Whether to force half-float output.</param>
    public static long GetLength(BitmapFormat format, Rect32 area, int level, int count, bool isFloat = false)
        => GetLength(GetFormat(format, isFloat: isFloat).BytesPerPixel, area, level, count);

    /// <summary>Gets the number of bytes of some levels with <paramref name="bytesPerPixel"/> bytes per pixel.</summary>
    public static long GetLength(int bytesPerPixel, Rect32 area, int level, int count)
    {
        var length = 0L;
        for (var i = level; i < level + count; i++)
        {
            var pixels = GetPixels(area, i);
            length += (long)pixels.Width * pixels.Height * bytesPerPixel;
        }
        return length;
    }

    /// <summary>
    /// Makes some levels of a non-color gain map (<see cref="BitmapFormat.Gray8Srgb"/> or <see cref="BitmapFormat.Rgba8Srgb"/>) in one pass,
    /// averaging raw byte values directly without sRGB decoding. Results are bit-for-bit identical to <see cref="GainMapKernels.ReduceRawRegion"/>.
    /// </summary>
    public void ReduceRaw(ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, Rect32 area, int level, int count, Span<byte> result, int rowWidth = 0, Span<byte> next = default)
    {
        rowWidth = rowWidth == 0 ? size.Width : rowWidth;
        ArgumentOutOfRangeException.ThrowIfLessThan(rowWidth, size.Width);
        var last = level + count - 1;
        Debug.Assert(format is BitmapFormat.Gray8Srgb or BitmapFormat.Rgba8Srgb);
        Debug.Assert(level >= 1 && count >= 1 && last < 31);
        Debug.Assert(!area.IsEmpty && new Rect32(0, 0, size.Width, size.Height).Contains(area) && ((area.Left | area.Top) & ((1 << last) - 1)) == 0);
        var bpp = format.BytesPerPixel;
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, ((long)rowWidth * (size.Height - 1) + size.Width) * bpp, nameof(pixels));
        if (!next.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(count, 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(next.Length, GetLength(bpp, area, last, 1), nameof(next));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(result.Length, GetLength(bpp, area, level, next.IsEmpty ? count : 1), nameof(result));

        var usesSplit = last > RawSplitLevel;
        var workerFirst = usesSplit ? Math.Min(level, RawSplitLevel) : level;
        var workerLast = usesSplit ? RawSplitLevel : last;
        var workerCount = workerLast - workerFirst + 1;
        var splitPixels = usesSplit ? GetPixels(area, RawSplitLevel) : default;
        if (usesSplit)
        {
            EnsureLength(ref _splitSums, checked(splitPixels.Width * splitPixels.Height));
        }

        var tile = new Size32(TileWidth, TileHeight);
        var (columns, rows) = ((area.Width - 1) / tile.Width + 1, (area.Height - 1) / tile.Height + 1);
        var costOfPixel = 1.0 + 4.0 / (1L << (2 * Math.Min(workerFirst, 2)));
        var helperCount = GetHelperCount(columns * rows, (long)((double)area.Width * area.Height * costOfPixel / 10));
        while (_workers.Length <= helperCount)
        {
            ObjectArray.Add(ref _workers, new());
        }
        fixed (byte* source = pixels, target = result, second = next)
        fixed (Vector128<int>* splitSums = _splitSums)
        {
            _job = new()
            {
                Source = source,
                Target = target,
                Next = second,
                Output = format,
                Size = size,
                RowWidth = rowWidth,
                Format = format,
                Alpha = BitmapAlpha.Opaque,
                Area = area,
                Level = workerFirst,
                Count = workerCount,
                Tile = tile,
                Columns = columns,
                HasWholeNumbers = true,
                IsRaw = true,
                WriteFirstLevel = level,
                SplitLevel = usesSplit ? RawSplitLevel : -1,
                SplitSums = usesSplit ? splitSums : null,
                SplitPixels = splitPixels,
            };
            try
            {
                foreach (var worker in _workers)
                {
                    worker.Prepare(_job);
                }
                DoAll(columns * rows, helperCount);
                if (usesSplit)
                {
                    FinishRawAboveSplit(splitPixels, area, format, level, last, target, second);
                }
            }
            finally
            {
                _job = default;
            }
        }
    }

    // Folds unrounded level-6 whole-number sums up to level last using 64-bit integers (exact, zero overflow at any size).
    private void FinishRawAboveSplit(Rect32 splitPixels, Rect32 area, BitmapFormat format, int writeFirst, int last, byte* target, byte* next)
    {
        var bpp = format.BytesPerPixel;
        var levelsAbove = last - RawSplitLevel;
        Span<int> offsets = stackalloc int[levelsAbove];
        Span<int> widths = stackalloc int[levelsAbove];
        var total = 0;
        for (var i = 0; i < levelsAbove; i++)
        {
            offsets[i] = total;
            widths[i] = GetPixels(area, RawSplitLevel + 1 + i).Width;
            total += widths[i];
        }
        EnsureLength(ref _aboveSums, total);
        _aboveSums.AsSpan(0, total).Clear();

        var splitWidth = splitPixels.Width;
        var splitHeight = splitPixels.Height;
        for (var yOff = 0; yOff < splitHeight; yOff++)
        {
            var y6 = splitPixels.Top + yOff;
            var srcRow = _splitSums.AsSpan(yOff * splitWidth, splitWidth);
            var dst7 = _aboveSums.AsSpan(offsets[0], widths[0]);
            for (var x = 0; x < splitWidth; x++)
            {
                var s = srcRow[x];
                ref var acc = ref dst7[x >> 1];
                acc.R += s.GetElement(0);
                acc.G += s.GetElement(1);
                acc.B += s.GetElement(2);
                acc.Count += s.GetElement(3);
            }

            var isLast6 = yOff + 1 == splitHeight;
            if ((y6 & 1) == 0 && !isLast6)
            {
                continue;
            }

            var y = y6 >> 1;
            for (var cur = RawSplitLevel + 1; cur <= last; cur++, y >>= 1)
            {
                var idx = cur - RawSplitLevel - 1;
                var sums = _aboveSums.AsSpan(offsets[idx], widths[idx]);
                if (cur >= writeFirst)
                {
                    var pixels = GetPixels(area, cur);
                    var dstPtr = next != null && cur > writeFirst ? next : target + GetLength(bpp, area, writeFirst, cur - writeFirst);
                    var row = new Span<byte>(dstPtr + (nint)(y - pixels.Top) * pixels.Width * bpp, sums.Length * bpp);
                    if (bpp == 1)
                    {
                        for (var x = 0; x < sums.Length; x++)
                        {
                            ref readonly var s = ref sums[x];
                            row[x] = (byte)((s.R * 2 + s.Count) / (2 * s.Count));
                        }
                    }
                    else
                    {
                        for (var x = 0; x < sums.Length; x++)
                        {
                            ref readonly var s = ref sums[x];
                            var twoCount = 2 * s.Count;
                            var di = x * 4;
                            row[di] = (byte)((s.R * 2 + s.Count) / twoCount);
                            row[di + 1] = (byte)((s.G * 2 + s.Count) / twoCount);
                            row[di + 2] = (byte)((s.B * 2 + s.Count) / twoCount);
                            row[di + 3] = 255;
                        }
                    }
                }

                if (cur < last)
                {
                    var nextSums = _aboveSums.AsSpan(offsets[idx + 1], widths[idx + 1]);
                    for (var x = 0; x < sums.Length; x++)
                    {
                        ref readonly var s = ref sums[x];
                        ref var acc = ref nextSums[x >> 1];
                        acc.R += s.R;
                        acc.G += s.G;
                        acc.B += s.B;
                        acc.Count += s.Count;
                    }
                }

                sums.Clear();
                var curPixels = GetPixels(area, cur);
                if (cur == last || ((y & 1) == 0 && y + 1 != curPixels.Bottom))
                {
                    break;
                }
            }
        }
    }

    private struct RawLongSum
    {
        public long R;
        public long G;
        public long B;
        public long Count;
    }

    /// <summary>Makes some levels of a part of an image, and returns when they are done.</summary>
    /// <param name="pixels">The bytes from the first pixel of the image to the last.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="format">The format of its pixels.</param>
    /// <param name="alpha">What their alpha means.</param>
    /// <param name="area">
    /// The part. Its edges are at multiples of the pixels of the last level, or where the image ends.
    /// </param>
    /// <param name="level">The first level, at least 1.</param>
    /// <param name="count">The number of levels.</param>
    /// <param name="maxLevel">
    /// The last level that any part of this image gets. It has to be the same each time, because it decides how the means are calculated.
    /// </param>
    /// <param name="result">
    /// Gets the levels one after the other, in the format of <see cref="GetFormat"/>. The rows have no gap between them. Colors are multiplied by their alpha.
    /// </param>
    /// <param name="rowWidth">The distance between rows in pixels, or zero for the width. A narrow part can have other pixels between its rows.</param>
    /// <param name="next">If two levels have separate arrays, the second one.</param>
    /// <param name="keepGray">Whether the copies of a gray bitmap also use one byte per pixel.</param>
    /// <param name="isFloat">Whether to write half floats even for an 8-bit source format.</param>
    /// <param name="isEncodedFloat">Whether half-float pixels store encoded products of an encoded float surface.</param>
    public void Reduce(ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, Rect32 area, int level, int count, int maxLevel, Span<byte> result, int rowWidth = 0, Span<byte> next = default, bool keepGray = false, bool isFloat = false, bool isEncodedFloat = false)
    {
        rowWidth = rowWidth == 0 ? size.Width : rowWidth;
        ArgumentOutOfRangeException.ThrowIfLessThan(rowWidth, size.Width);
        var last = level + count - 1;
        Debug.Assert(level >= 1 && count >= 1 && last <= maxLevel && maxLevel < 31);
        Debug.Assert(!area.IsEmpty && new Rect32(0, 0, size.Width, size.Height).Contains(area) && ((area.Left | area.Top) & ((1 << last) - 1)) == 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, ((long)rowWidth * (size.Height - 1) + size.Width) * format.BytesPerPixel, nameof(pixels));
        var output = GetFormat(format, keepGray, isFloat).WithSrgbPrimaries;
        if (!next.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(count, 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(next.Length, GetLength(output.BytesPerPixel, area, last, 1), nameof(next));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(result.Length, GetLength(output.BytesPerPixel, area, level, next.IsEmpty ? count : 1), nameof(result));

        var hasWholeNumbers = !isFloat && maxLevel <= MaxLevelOfWholeNumbers && alpha == BitmapAlpha.Opaque && format is BitmapFormat.Rgba8Srgb or BitmapFormat.Bgra8Srgb or BitmapFormat.Rgba8DisplayP3 or BitmapFormat.Gray8Srgb;
        var tile = new Size32(Math.Max(TileWidth, 1 << last), Math.Max(TileHeight, 1 << last));
        var (columns, rows) = ((area.Width - 1) / tile.Width + 1, (area.Height - 1) / tile.Height + 1);

        // About a nanosecond for each pixel of the image, or four with floats, and ten for each one of the first level.
        var costOfPixel = (hasWholeNumbers ? 1 : 4) + 10.0 / (1L << 2 * level);
        var helperCount = GetHelperCount(columns * rows, (long)((double)area.Width * area.Height * costOfPixel / 10));
        while (_workers.Length <= helperCount)
        {
            ObjectArray.Add(ref _workers, new());
        }
        fixed (byte* source = pixels, target = result, second = next)
        {
            _job = new()
            {
                Source = source, Target = target, Next = second, Output = output, Size = size, RowWidth = rowWidth, Format = format, Alpha = alpha, Area = area, Level = level, Count = count, Tile = tile, Columns = columns, HasWholeNumbers = hasWholeNumbers, IsEncodedFloat = isEncodedFloat,
            };
            try
            {
                // A late helper from the last call can take a tile even when we ask for fewer helpers.
                foreach (var worker in _workers)
                {
                    worker.Prepare(_job);
                }
                DoAll(columns * rows, helperCount);
            }
            finally
            {
                _job = default;
            }
        }
    }

    protected override void Work(int chunk, int worker)
    {
        var (row, column) = Math.DivRem(chunk, _job.Columns);
        var (left, top) = (_job.Area.Left + column * _job.Tile.Width, _job.Area.Top + row * _job.Tile.Height);
        var part = new Rect32(left, top, (int)Math.Min((long)left + _job.Tile.Width, _job.Area.Right), (int)Math.Min((long)top + _job.Tile.Height, _job.Area.Bottom));
        _workers[worker].Reduce(_job, part);
    }

    private static void EnsureLength<T>(ref T[] array, int length)
    {
        if (array.Length < length)
        {
            array = GC.AllocateUninitializedArray<T>(length);
        }
    }

    private struct Job
    {
        public byte* Source;
        public byte* Target;
        public byte* Next;
        public BitmapFormat Output;
        public Size32 Size;
        public int RowWidth;
        public BitmapFormat Format;
        public BitmapAlpha Alpha;
        public Rect32 Area;
        public int Level;
        public int Count;
        public Size32 Tile;
        public int Columns;
        public bool HasWholeNumbers;
        public bool IsEncodedFloat;
        public bool IsRaw;
        public int WriteFirstLevel;
        public int SplitLevel;
        public Vector128<int>* SplitSums;
        public Rect32 SplitPixels;
    }

    // Reduces one part after the other. Each edge of a part is an edge of a pixel of the last level, or the end of the image.
    private sealed class Worker
    {
        private readonly List<Sums> _levels = [];
        private ulong[] _packed = [];
        private Vector4[] _colors = [];
        private Job _job;
        private Rect32 _part;

        /// <summary>Gets the memory for all parts of a job.</summary>
        public void Prepare(in Job job)
        {
            var width = Math.Min(job.Tile.Width, job.Area.Width);
            for (var level = _levels.Count; level < job.Level + job.Count; level++)
            {
                _levels.Add(new());
            }
            if (job.HasWholeNumbers)
            {
                EnsureLength(ref _packed, (width + 1) / 2);
            }
            for (var level = job.HasWholeNumbers ? job.Level : 0; level < job.Level + job.Count; level++)
            {
                _levels[level].Prepare(((width - 1) >> level) + 1, job.HasWholeNumbers);
            }
            if (!job.IsRaw)
            {
                EnsureLength(ref _colors, (width + 1) / 2);
            }
        }

        public void Reduce(in Job job, Rect32 part)
        {
            (_job, _part) = (job, part);
            if (job.HasWholeNumbers)
            {
                ReduceWholeNumbers();
            }
            else
            {
                ReduceFloats();
            }
            _job = default;
        }

        // The number of pixels of a level in a row of the part.
        private int GetWidth(int level) => GetPixels(_part, level).Width;

        private bool IsLastRow(int y, int level) => y + 1 == GetPixels(_part, level).Bottom;

        // Adds the light (or raw gain-map bytes) of all pixels in squares of 2 × 2 or 4 × 4, and then these sums.
        private void ReduceWholeNumbers()
        {
            var first = Math.Min(_job.Level, 2);
            var side = 1 << first;
            var packed = _packed.AsSpan(0, GetWidth(first));
            var table = _job.IsRaw ? LinearSums.RawTable : LinearSums.LightTable;
            var unit = _job.IsRaw ? 1 : LinearSums.One;
            var isGray = _job.Format == BitmapFormat.Gray8Srgb;
            for (var level = _job.Level; level < _job.Level + _job.Count; level++)
            {
                _levels[level].Width = GetWidth(level);
                _levels[level].WholeNumbers.Clear();
            }
            for (var y = _part.Top; y < _part.Bottom; y += side)
            {
                packed.Clear();
                var rows = Math.Min(side, _part.Bottom - y);
                for (var i = 0; i < rows; i++)
                {
                    LinearSums.AddRow(GetSource(y + i), _part.Width, _job.Format, first, packed, table);
                }

                // Lane 3 accumulates alpha (or pixel count for raw maps), which is what the other lanes are divided by, also where the image ends.
                LinearSums.Unpack(packed, _part.Width, rows, isGray, first, _job.Level - first, _levels[_job.Level].WholeNumbers, unit);
                var row = y >> first;
                for (var level = first; level < _job.Level && ((row & 1) != 0 || IsLastRow(row, level)); level++)
                {
                    row >>= 1;
                    if (level + 1 == _job.Level)
                    {
                        WriteWholeNumbers(row);
                    }
                }
                if (first == _job.Level)
                {
                    WriteWholeNumbers(row);
                }
            }
        }

        // A row of the first level is complete, and maybe one of the next levels too.
        private void WriteWholeNumbers(int y)
        {
            for (var level = _job.Level; ; level++, y >>= 1)
            {
                var sums = _levels[level].WholeNumbers;
                if (_job.IsRaw)
                {
                    if (level >= _job.WriteFirstLevel)
                    {
                        WriteRawRow(level, y, sums);
                    }
                    if (level == _job.SplitLevel && _job.SplitSums != null)
                    {
                        var offset = (nint)(y - _job.SplitPixels.Top) * _job.SplitPixels.Width + (_part.Left >> level) - _job.SplitPixels.Left;
                        sums.CopyTo(new Span<Vector128<int>>(_job.SplitSums + offset, sums.Length));
                    }
                }
                else
                {
                    var colors = _colors.AsSpan(0, sums.Length);
                    for (var x = 0; x < colors.Length; x++)
                    {
                        var sum = Vector128.ConvertToSingle(sums[x]);
                        colors[x] = (sum / Vector128.Shuffle(sum, Vector128.Create(3))).AsVector4();
                    }
                    WriteColors(level, y, colors);
                }
                var isLast = level == _job.Level + _job.Count - 1;
                if (!isLast)
                {
                    var next = _levels[level + 1].WholeNumbers;
                    for (var x = 0; x < sums.Length; x++)
                    {
                        next[x >> 1] += sums[x];
                    }
                }
                sums.Clear();
                if (isLast || ((y & 1) == 0 && !IsLastRow(y, level)))
                {
                    return;
                }
            }
        }

        private void WriteRawRow(int level, int y, ReadOnlySpan<Vector128<int>> sums)
        {
            var (pixels, bytesPerPixel) = (GetPixels(_job.Area, level), _job.Output.BytesPerPixel);
            var target = _job.Next != null && level > _job.WriteFirstLevel ? _job.Next : _job.Target + GetLength(bytesPerPixel, _job.Area, _job.WriteFirstLevel, level - _job.WriteFirstLevel);
            var offset = (nint)(y - pixels.Top) * pixels.Width + (_part.Left >> level) - pixels.Left;
            var row = new Span<byte>(target + offset * bytesPerPixel, sums.Length * bytesPerPixel);
            var shift = 2 * level;
            var fullCount = 1u << shift;
            var half = fullCount >> 1;
            if (bytesPerPixel == 1)
            {
                for (var x = 0; x < sums.Length; x++)
                {
                    var s = sums[x];
                    var count = (uint)s.GetElement(3);
                    row[x] = count == fullCount
                        ? (byte)(((uint)s.GetElement(0) + half) >> shift)
                        : (byte)(((uint)s.GetElement(0) * 2u + count) / (count << 1));
                }
            }
            else
            {
                var vHalf = Vector128.Create(half);
                for (var x = 0; x < sums.Length; x++)
                {
                    var s = sums[x];
                    var count = (uint)s.GetElement(3);
                    var di = x * 4;
                    if (count == fullCount)
                    {
                        var r = Vector128.ShiftRightLogical(s.AsUInt32() + vHalf, shift);
                        row[di] = (byte)r.GetElement(0);
                        row[di + 1] = (byte)r.GetElement(1);
                        row[di + 2] = (byte)r.GetElement(2);
                        row[di + 3] = 255;
                    }
                    else
                    {
                        var twoCount = count << 1;
                        row[di] = (byte)(((uint)s.GetElement(0) * 2u + count) / twoCount);
                        row[di + 1] = (byte)(((uint)s.GetElement(1) * 2u + count) / twoCount);
                        row[di + 2] = (byte)(((uint)s.GetElement(2) * 2u + count) / twoCount);
                        row[di + 3] = 255;
                    }
                }
            }
        }

        // The sum of floats depends on the order. So each square is the sum of its two halves of rows, and these are the sums of their two squares.
        private void ReduceFloats()
        {
            for (var level = 0; level < _job.Level + _job.Count; level++)
            {
                _levels[level].Width = GetWidth(level);
            }
            for (var y = _part.Top; y < _part.Bottom; y++)
            {
                var row = y;
                ImageShrinker.ReadRow(GetSource(y), _job.Format, _job.Alpha, _levels[0].Floats, _job.IsEncodedFloat);
                for (var level = 0; level < _job.Level + _job.Count - 1; level++)
                {
                    var (sums, upper) = (_levels[level], (row & 1) == 0);
                    if (upper && !IsLastRow(row, level))
                    {
                        sums.KeepFloats();
                        break;
                    }
                    AddPairs(sums.Floats, upper ? default : sums.UpperFloats, _levels[level + 1].Floats);
                    row >>= 1;
                    if (level + 1 >= _job.Level)
                    {
                        WriteFloats(level + 1, row);
                    }
                }
            }

            static void AddPairs(ReadOnlySpan<Vector4> lower, ReadOnlySpan<Vector4> upper, Span<Vector4> next)
            {
                var pairs = lower.Length / 2;
                if (upper.IsEmpty)
                {
                    for (var x = 0; x < pairs; x++)
                    {
                        next[x] = lower[2 * x] + lower[2 * x + 1];
                    }
                    if (pairs < next.Length)
                    {
                        next[pairs] = lower[^1];
                    }
                    return;
                }
                upper = upper[..lower.Length];
                for (var x = 0; x < pairs; x++)
                {
                    next[x] = (upper[2 * x] + lower[2 * x]) + (upper[2 * x + 1] + lower[2 * x + 1]);
                }
                if (pairs < next.Length)
                {
                    next[pairs] = upper[^1] + lower[^1];
                }
            }
        }

        private void WriteFloats(int level, int y)
        {
            var sums = _levels[level].Floats;
            var colors = _colors.AsSpan(0, sums.Length);
            var side = 1L << level;
            var height = Math.Min(side, _job.Size.Height - y * side);
            var scale = 1 / ((float)side * height);
            for (var x = 0; x < colors.Length; x++)
            {
                colors[x] = sums[x] * scale;
            }
            if (_part.Right == _job.Size.Width)
            {
                colors[^1] = sums[^1] * (1 / ((float)(_part.Width - (colors.Length - 1) * side) * height));
            }
            WriteColors(level, y, colors);
        }

        private ReadOnlySpan<byte> GetSource(int y)
        {
            var bytesPerPixel = _job.Format.BytesPerPixel;
            return new(_job.Source + ((nint)y * _job.RowWidth + _part.Left) * bytesPerPixel, _part.Width * bytesPerPixel);
        }

        // Encodes one row of this part and writes it at its place in the level.
        private void WriteColors(int level, int y, Span<Vector4> colors)
        {
            var (pixels, bytesPerPixel) = (GetPixels(_job.Area, level), _job.Output.BytesPerPixel);
            var target = _job.Next != null && level > _job.Level ? _job.Next : _job.Target + GetLength(bytesPerPixel, _job.Area, _job.Level, level - _job.Level);
            var offset = (nint)(y - pixels.Top) * pixels.Width + (_part.Left >> level) - pixels.Left;
            var row = new Span<byte>(target + offset * bytesPerPixel, colors.Length * bytesPerPixel);
            if (_job.Output == BitmapFormat.Gray8Srgb)
            {
                // All channels agree. Computing the luminance would round the gray a second time.
                for (var x = 0; x < colors.Length; x++)
                {
                    row[x] = (byte)SrgbKernels.Encode(colors[x].AsVector128());
                }
                return;
            }
            ColorKernels.Write(MemoryMarshal.Cast<Vector4, Color>(colors), _job.Output, BitmapAlpha.Straight, row);
        }
    }

    // The sums for one row of a level.
    private sealed class Sums
    {
        private Vector128<int>[] _wholeNumbers = [];
        private Vector4[] _floats = [];
        private Vector4[] _upperFloats = [];

        /// <summary>The number of pixels in the row.</summary>
        public int Width { get; set; }

        public Span<Vector128<int>> WholeNumbers => _wholeNumbers.AsSpan(0, Width);

        public Span<Vector4> Floats => _floats.AsSpan(0, Width);

        /// <summary>The row above, if it was kept.</summary>
        public Span<Vector4> UpperFloats => _upperFloats.AsSpan(0, Width);

        public void Prepare(int maxWidth, bool hasWholeNumbers)
        {
            if (hasWholeNumbers)
            {
                EnsureLength(ref _wholeNumbers, maxWidth);
                return;
            }
            EnsureLength(ref _floats, maxWidth);
            EnsureLength(ref _upperFloats, maxWidth);
        }

        public void KeepFloats() => (_floats, _upperFloats) = (_upperFloats, _floats);
    }

    // The linear light of opaque colors with 8 bits, as whole numbers with 17 bits. Three of them are in a ulong, where each has room for 16 pixels.
    private static class LinearSums
    {
        private const int FieldBits = 21;
        private const ulong Field = (1ul << FieldBits) - 1;
        public const int One = (1 << 17) - 1;

        // For the first color of a pixel, then for the second one, and for the third one.
        public static readonly ulong[] LightTable = CreateTable();
        private static ulong[]? s_raw;

        /// <summary>Gets the lazily created table for raw non-color bytes (0..255).</summary>
        public static ulong[] RawTable => s_raw ?? CreateRawTable();

        /// <summary>Adds a row of pixels to the squares in which they are.</summary>
        public static void AddRow(ReadOnlySpan<byte> row, int width, BitmapFormat format, int level, Span<ulong> sums, ulong[] table)
        {
            fixed (byte* source = row)
            fixed (ulong* light = table)
            fixed (ulong* sum = sums)
            {
                var count = width >> level;
                var done = count << level;
                if (format == BitmapFormat.Gray8Srgb)
                {
                    for (var x = 0; x < width; x++)
                    {
                        sum[x >> level] += light[source[x]];
                    }
                    return;
                }
                var isBgra = format == BitmapFormat.Bgra8Srgb;
                var red = isBgra ? light + 512 : light;
                var green = light + 256;
                var blue = isBgra ? light : light + 512;
                var pixels = (uint*)source;
                if (level == 1)
                {
                    for (var x = 0; x < count; x++)
                    {
                        sum[x] += GetPair(((ulong*)pixels)[x], red, green, blue);
                    }
                }
                else
                {
                    for (var x = 0; x < count; x++)
                    {
                        sum[x] += GetPair(((ulong*)pixels)[2 * x], red, green, blue) + GetPair(((ulong*)pixels)[2 * x + 1], red, green, blue);
                    }
                }
                for (var x = done; x < width; x++)
                {
                    sum[count] += red[(byte)pixels[x]] + green[(byte)(pixels[x] >> 8)] + blue[(byte)(pixels[x] >> 16)];
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong GetPair(ulong pixels, ulong* red, ulong* green, ulong* blue)
            => (red[(byte)pixels] + green[(byte)(pixels >> 8)] + blue[(byte)(pixels >> 16)]) + (red[(byte)(pixels >> 32)] + green[(byte)(pixels >> 40)] + blue[(byte)(pixels >> 48)]);

        /// <summary>Adds squares to those of a smaller level, as four numbers. The fourth one is the sum of the alpha (or pixel count).</summary>
        /// <param name="packed">The squares.</param>
        /// <param name="width">The number of pixels in a row of the image.</param>
        /// <param name="rows">The number of rows of the image in the squares.</param>
        /// <param name="isGray">Whether only the first color was added.</param>
        /// <param name="level">The level of the squares.</param>
        /// <param name="shift">How many levels the result is further.</param>
        /// <param name="sums">Gets the numbers.</param>
        /// <param name="unit">The per-pixel weight added to lane 3 (<see cref="One"/> for sRGB light, <c>1</c> for raw bytes).</param>
        public static void Unpack(ReadOnlySpan<ulong> packed, int width, int rows, bool isGray, int level, int shift, Span<Vector128<int>> sums, int unit)
        {
            var factor = isGray ? 1 | 1ul << FieldBits | 1ul << 2 * FieldBits : 1;
            var alpha = (ulong)(rows << level) * (ulong)unit << 32;
            var count = width >> level;
            for (var x = 0; x < count; x++)
            {
                sums[x >> shift] += Unpack(packed[x] * factor, alpha);
            }
            if (count < packed.Length)
            {
                sums[count >> shift] += Unpack(packed[count] * factor, (ulong)(rows * (width - (count << level))) * (ulong)unit << 32);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector128<int> Unpack(ulong sum, ulong alpha)
            => Vector128.Create(sum & Field | (sum & Field << FieldBits) << 32 - FieldBits, sum >> 2 * FieldBits | alpha).AsInt32();

        private static ulong[] CreateTable()
        {
            var table = new ulong[3 * 256];
            for (var i = 0; i < 256; i++)
            {
                var light = (ulong)Math.Round((double)SrgbKernels.Decode((uint)i).ToScalar() * One);
                (table[i], table[256 + i], table[512 + i]) = (light, light << FieldBits, light << 2 * FieldBits);
            }
            return table;
        }

        private static ulong[] CreateRawTable()
        {
            var table = new ulong[3 * 256];
            for (var i = 0; i < 256; i++)
            {
                var value = (ulong)i;
                (table[i], table[256 + i], table[512 + i]) = (value, value << FieldBits, value << 2 * FieldBits);
            }
            return Interlocked.CompareExchange(ref s_raw, table, null) ?? table;
        }
    }
}
