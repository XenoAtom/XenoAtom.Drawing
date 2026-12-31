// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws the programs of a <see cref="FilterPlan"/>, row by row. Each thread needs one of its own.</summary>
/// <remarks>
/// The formulas are the ones of FilterProgram.glsl and FilterNeighbors.glsl. The time only depends on the program and on the number of pixels, and never on their colors: a page must not
/// find out what it is not allowed to read. So nothing here asks whether a pixel is transparent.
/// </remarks>
internal sealed partial class FilterKernels
{
    public FrameCancellation? Cancellation { get; set; }

    // A GPU knows as many places between two pixels.
    private const float PlacesPerPixel = 256;

    // The stack: what is read, and what is mixed with it. A row has room for a multiple of four pixels.
    private UnsafeList<Vector4> _colors = new();
    private UnsafeList<Vector4> _others = new();

    // Four rows of a picture that is read between its pixels, and one that is mixed of them. Or what an operation with neighbors reads.
    private UnsafeList<Vector4> _source = new();
    private int _sourceCount;
    private UnsafeList<BlurKernels.SplinePlace> _places = new();
    private UnsafeList<BlurKernels.SplinePlace> _secondPlaces = new();
    private UnsafeList<BlurKernels.LinearPlace> _linearPlaces = new();
    private UnsafeList<BlurKernels.LinearPlace> _secondLinearPlaces = new();
    private int _firstPlacesColumn, _secondPlacesColumn;
    private int _firstLinearColumn, _secondLinearColumn;
    private bool _hasFirstPlaces, _hasSecondPlaces, _hasFirstLinear, _hasSecondLinear;
    private int _rowLeft;

    // Where the colors of a row come from, if they are the ones of other pixels.
    private UnsafeList<int> _columns = new();

    private long _listSize;

    /// <summary>Gets the bytes needed for the largest row since the last call.</summary>
    public long TakeListSize()
    {
        var size = _listSize;
        _listSize = 0;
        return size;
    }

    /// <summary>Draws some rows of a pass.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="pass">The pass. It has a program.</param>
    /// <param name="first">The first picture that it reads, or null if it has no pixels.</param>
    /// <param name="second">The second one, or null.</param>
    /// <param name="target">Gets the rows. It has the pixels of the pass.</param>
    /// <param name="firstRow">The first row.</param>
    /// <param name="endRow">The end of the rows.</param>
    public void Draw(FilterPlan plan, in FilterPass pass, LightSurface? first, LightSurface? second, LightSurface target, int firstRow, int endRow)
    {
        var (width, left) = (target.Pixels.Width, target.Pixels.Left);
        var program = plan.Program.Slice(pass.FirstItem, pass.ItemCount);
        _columns.Clear();
        _source.Clear();
        _sourceCount = 0;
        _places.Clear();
        _secondPlaces.Clear();
        _linearPlaces.Clear();
        _secondLinearPlaces.Clear();
        _hasFirstPlaces = _hasSecondPlaces = _hasFirstLinear = _hasSecondLinear = false;
        _rowLeft = left;
        if (pass.Tile != ImageTile.None)
        {
            DrawTiled(plan, pass, program[1..], first, second, target, firstRow, endRow);
            return;
        }
        PreparePlaces(plan, pass, first, second, left, width);
        const int chunkPixels = 256;
        for (var y = firstRow; y < endRow; y++)
        {
            Cancellation?.Check();
            var row = target.GetRow(y);
            var x = 0;
            while (x + 4 <= width)
            {
                var count = Math.Min(chunkPixels, width - x) & ~3;
                ComputeInto(plan, pass, program, first, second, left + x, y, count, row.Slice(x, count));
                x += count;
            }
            if (x < width)
            {
                Compute(plan, pass, program, first, second, left + x, y, width - x).CopyTo(row[x..]);
            }
        }
    }

    // Each pixel gets the color of another one, which is in the area. The program has the area for a shader, but its numbers are not exact for a wide bitmap.
    private void DrawTiled(FilterPlan plan, in FilterPass pass, ReadOnlySpan<GpuGradientStop> program, LightSurface? first, LightSurface? second, LightSurface target, int firstRow, int endRow)
    {
        var (pixels, area) = (target.Pixels, FilterTiles.GetNearArea(pass.Step.Pixels, pass.TileArea, pass.Tile));
        var (start, end) = (area.Left, area.Right);
        _columns.UnsafeSetCount(pixels.Width);
        var columns = _columns.AsSpan();

        // Two pixels beside each other can stand for the ones at both ends of a large area. All between them would be read too, so each copy of the area is a part.
        var hasParts = pass.Tile != ImageTile.Clamp && end - (long)start > columns.Length;
        for (var from = 0; from < columns.Length;)
        {
            var to = hasParts ? (int)Math.Min(FilterTiles.GetEndOfCopy(pixels.Left + from, start, end) - pixels.Left, columns.Length) : columns.Length;
            var (left, right) = FilterTiles.GetPixels(pixels.Left + from, pixels.Left + to, start, end, pass.Tile);
            for (var x = from; x < to; x++)
            {
                columns[x] = FilterTiles.GetPixel(pixels.Left + x, start, end, pass.Tile) - left;
            }
            for (var y = firstRow; y < endRow; y++)
            {
                Cancellation?.Check();
                var colors = Compute(plan, pass, program, first, second, left, FilterTiles.GetPixel(y, area.Top, area.Bottom, pass.Tile), right - left);
                var row = target.GetRow(y);
                for (var x = from; x < to; x++)
                {
                    row[x] = colors[columns[x]];
                }
            }
            from = to;
        }
    }

    // Runs a program for a part of a row. The colors are there until the next call.
    private ReadOnlySpan<Vector4> Compute(FilterPlan plan, in FilterPass pass, ReadOnlySpan<GpuGradientStop> program, LightSurface? first, LightSurface? second, int left, int y, int width)
    {
        var length = (width + 3) & ~3;
        _colors.UnsafeSetCount(length);
        ComputeInto(plan, pass, program, first, second, left, y, width, _colors.AsSpan());
        return _colors.AsSpan()[..width];
    }

    // Runs a program for a part of a row directly into below (whose length is (width + 3) & ~3).
    // Whole unhalved reads stay zero-copy until an operation writes into below or top.
    private void ComputeInto(FilterPlan plan, in FilterPass pass, ReadOnlySpan<GpuGradientStop> program, LightSurface? first, LightSurface? second, int left, int y, int width, Span<Vector4> below)
    {
        var length = below.Length;
        _others.UnsafeSetCount(length);
        Span<Vector4> top = _others.AsSpan();
        ReadOnlySpan<Vector4> belowExternal = default, topExternal = default;
        bool hasBelowExternal = false, hasTopExternal = false;
        var (count, turn) = (0, default(Matrix3x2));
        var place = new Point32(left + pass.WayOfTile.Width - pass.Step.Pixels.Left, y + pass.WayOfTile.Height - pass.Step.Pixels.Top); // In the program
        for (var i = 0; i < program.Length; i++)
        {
            ref readonly var item = ref program[i];
            switch ((FilterOperation)item.Offset)
            {
                case FilterOperation.Read:
                {
                    Debug.Assert(count < 2);
                    var isTop = count++ == 1;
                    var pixels = isTop ? top : below;
                    var (surface, read) = item.Color.X == 0 ? (first, pass.First) : (second, pass.Second);
                    if (item.Color.X >= 2 || surface is null)
                    {
                        pixels.Clear();
                        if (isTop) { hasTopExternal = false; topExternal = default; } else { hasBelowExternal = false; belowExternal = default; }
                    }
                    else if (!pass.IsTurned && width == length && TryGetDirectRow(surface, plan.Passes[read.Pass].Step, read, left, y, width, out var direct))
                    {
                        if (isTop) { hasTopExternal = true; topExternal = direct; } else { hasBelowExternal = true; belowExternal = direct; }
                    }
                    else if (pass.IsTurned)
                    {
                        ReadTurned(surface, plan.Passes[read.Pass].Step.RepeatsEdge, turn, left, y, pixels[..width]);
                        pixels[width..].Clear();
                        if (isTop) { hasTopExternal = false; topExternal = default; } else { hasBelowExternal = false; belowExternal = default; }
                    }
                    else
                    {
                        Read(surface, plan.Passes[read.Pass].Step, read, isSecond: item.Color.X != 0, left, y, pixels[..width]);
                        pixels[width..].Clear();
                        if (isTop) { hasTopExternal = false; topExternal = default; } else { hasBelowExternal = false; belowExternal = default; }
                    }
                    break;
                }
                case FilterOperation.Matrix:
                    if (count == 2)
                    {
                        ApplyMatrix(program.Slice(i, 5), hasTopExternal ? topExternal : top, top);
                        hasTopExternal = false;
                    }
                    else
                    {
                        ApplyMatrix(program.Slice(i, 5), hasBelowExternal ? belowExternal : below, below);
                        hasBelowExternal = false;
                    }
                    i += 4;
                    break;
                case FilterOperation.Encode:
                    if (count == 2)
                    {
                        Encode(hasTopExternal ? topExternal : top, top);
                        hasTopExternal = false;
                    }
                    else
                    {
                        Encode(hasBelowExternal ? belowExternal : below, below);
                        hasBelowExternal = false;
                    }
                    break;
                case FilterOperation.Decode:
                    if (count == 2)
                    {
                        Decode(hasTopExternal ? topExternal : top, top);
                        hasTopExternal = false;
                    }
                    else
                    {
                        Decode(hasBelowExternal ? belowExternal : below, below);
                        hasBelowExternal = false;
                    }
                    break;
                case FilterOperation.EncodeDisplayP3:
                    if (count == 2)
                    {
                        if (hasTopExternal) { topExternal.CopyTo(top); hasTopExternal = false; }
                        EncodeDisplayP3(top);
                    }
                    else
                    {
                        if (hasBelowExternal) { belowExternal.CopyTo(below); hasBelowExternal = false; }
                        EncodeDisplayP3(below);
                    }
                    break;
                case FilterOperation.DecodeDisplayP3:
                    if (count == 2)
                    {
                        if (hasTopExternal) { topExternal.CopyTo(top); hasTopExternal = false; }
                        DecodeDisplayP3(top);
                    }
                    else
                    {
                        if (hasBelowExternal) { belowExternal.CopyTo(below); hasBelowExternal = false; }
                        DecodeDisplayP3(below);
                    }
                    break;
                case FilterOperation.CutColor:
                {
                    var dst = count == 2 ? top : below;
                    var src = count == 2 ? (hasTopExternal ? topExternal : top) : (hasBelowExternal ? belowExternal : below);
                    for (var x = 0; x < dst.Length; x++)
                    {
                        dst[x] = CutColor(src[x]);
                    }
                    if (count == 2) hasTopExternal = false; else hasBelowExternal = false;
                    break;
                }
                case FilterOperation.Tint:
                {
                    var dst = count == 2 ? top : below;
                    var src = count == 2 ? (hasTopExternal ? topExternal : top) : (hasBelowExternal ? belowExternal : below);
                    var tint = item.Color;
                    for (var x = 0; x < dst.Length; x++)
                    {
                        dst[x] = tint * src[x].W;
                    }
                    if (count == 2) hasTopExternal = false; else hasBelowExternal = false;
                    break;
                }
                case FilterOperation.Flood:
                {
                    var floodTop = count++ == 1;
                    (floodTop ? top : below).Fill(item.Color);
                    if (floodTop) { hasTopExternal = false; topExternal = default; } else { hasBelowExternal = false; belowExternal = default; }
                    break;
                }
                case FilterOperation.Cut:
                    if (count == 2)
                    {
                        if (hasTopExternal)
                        {
                            hasTopExternal = TryCutExternal(item.Color, place.X, place.Y, topExternal, top);
                        }
                        else
                        {
                            Cut(item.Color, place.X, place.Y, top);
                        }
                    }
                    else
                    {
                        if (hasBelowExternal)
                        {
                            hasBelowExternal = TryCutExternal(item.Color, place.X, place.Y, belowExternal, below);
                        }
                        else
                        {
                            Cut(item.Color, place.X, place.Y, below);
                        }
                    }
                    break;
                case FilterOperation.Curves:
                {
                    var itemCount = (int)item.Color.X;
                    Span<Vector4> curveTarget;
                    if (count == 2)
                    {
                        if (hasTopExternal) { topExternal.CopyTo(top); hasTopExternal = false; }
                        curveTarget = top;
                    }
                    else
                    {
                        if (hasBelowExternal) { belowExternal.CopyTo(below); hasBelowExternal = false; }
                        curveTarget = below;
                    }
                    ApplyCurves(program.Slice(i, itemCount), curveTarget);
                    i += itemCount - 1;
                    break;
                }
                case FilterOperation.Blend:
                    count--;
                    LayerKernels.Blend((BlendMode)item.Color.X, hasBelowExternal ? belowExternal : below, hasTopExternal ? topExternal : top, below);
                    hasBelowExternal = false;
                    hasTopExternal = false;
                    break;
                case FilterOperation.Arithmetic:
                    count--;
                    MixWithFactors(item.Color, hasBelowExternal ? belowExternal : below, hasTopExternal ? topExternal : top, below);
                    hasBelowExternal = false;
                    hasTopExternal = false;
                    break;
                case FilterOperation.Turn:
                    var move = program[++i].Color;
                    turn = new(item.Color.X, item.Color.Y, item.Color.Z, item.Color.W, move.X, move.Y);
                    break;
                case FilterOperation.Over:
                {
                    count--;
                    ReadOnlySpan<Vector4> b = hasBelowExternal ? belowExternal : below;
                    ReadOnlySpan<Vector4> t = hasTopExternal ? topExternal : top;
                    for (var x = 0; x < below.Length; x++)
                    {
                        var topPixel = t[x];
                        below[x] = topPixel + b[x] * (1 - topPixel.W);
                    }
                    hasBelowExternal = false;
                    hasTopExternal = false;
                    break;
                }
                case >= FilterOperation.Largest:
                {
                    Debug.Assert(count < 2);
                    var neighborTop = count++ == 1;
                    if (neighborTop) { hasTopExternal = false; topExternal = default; } else { hasBelowExternal = false; belowExternal = default; }
                    i += ReadNeighbors(program[i..], first, second, left, y, place, neighborTop ? top : below) - 1;
                    break;
                }
                default:
                    throw new UnreachableException();
            }
        }
        Debug.Assert(count == 1);
        if (hasBelowExternal)
        {
            belowExternal[..width].CopyTo(below[..width]);
        }
        _listSize = Math.Max(_listSize, (long)Unsafe.SizeOf<Vector4>() * (_colors.Count + length + _sourceCount) + (long)Unsafe.SizeOf<BlurKernels.SplinePlace>() * (_places.Count + _secondPlaces.Count)
            + (long)Unsafe.SizeOf<BlurKernels.LinearPlace>() * (_linearPlaces.Count + _secondLinearPlaces.Count) + (long)sizeof(int) * _columns.Count);
    }

    private static bool TryGetDirectRow(LightSurface surface, scoped in FilterStep step, scoped in FilterRead read, int left, int y, int width, out ReadOnlySpan<Vector4> row)
    {
        if (step.HalvingsX == 0 && step.HalvingsY == 0 && read.IsWhole)
        {
            var area = surface.Pixels;
            var srcY = y - (long)read.ShiftY;
            var srcLeft = left - (long)read.ShiftX;
            if (srcY < area.Top || srcY >= area.Bottom)
            {
                if (!step.RepeatsEdge)
                {
                    row = default;
                    return false;
                }
                srcY = srcY < area.Top ? area.Top : area.Bottom - 1;
            }
            if (srcLeft >= area.Left && srcLeft + width <= area.Right)
            {
                row = surface.GetRow((int)srcY).Slice((int)(srcLeft - area.Left), width);
                return true;
            }
        }
        row = default;
        return false;
    }

    private static bool TryCutExternal(Vector4 rectangle, int left, int y, ReadOnlySpan<Vector4> source, Span<Vector4> destination)
    {
        if (y < rectangle.Y || y >= rectangle.W)
        {
            destination.Clear();
            return false;
        }
        var clearLeft = Math.Clamp((int)rectangle.X - left, 0, destination.Length);
        var clearRight = Math.Clamp((int)rectangle.Z - left, 0, destination.Length);
        if (clearLeft == 0 && clearRight == destination.Length)
        {
            return true;
        }
        destination[..clearLeft].Clear();
        if (clearRight > clearLeft)
        {
            source[clearLeft..clearRight].CopyTo(destination[clearLeft..clearRight]);
        }
        destination[clearRight..].Clear();
        return false;
    }

    private void PreparePlaces(FilterPlan plan, in FilterPass pass, LightSurface? first, LightSurface? second, int left, int width)
    {
        if (pass.IsTurned || width <= 0)
        {
            return;
        }
        if (first is not null && pass.First.Pass >= 0)
        {
            ref readonly var step = ref plan.Passes[pass.First.Pass].Step;
            if (step.HalvingsX > 0 || step.HalvingsY > 0 || !pass.First.IsWhole)
            {
                if (step.IsFast && (step.HalvingsX > 0 || step.HalvingsY > 0))
                {
                    if (step.HalvingsX > 0 || pass.First.ShiftX != Math.Floor(pass.First.ShiftX))
                    {
                        _linearPlaces.UnsafeSetCount(width);
                        (_firstLinearColumn, _) = BlurKernels.GetLinearPlaces(left, step.HalvingsX, pass.First.ShiftX, _linearPlaces.AsSpan());
                        _hasFirstLinear = true;
                    }
                }
                else
                {
                    _places.UnsafeSetCount(width);
                    (_firstPlacesColumn, _) = BlurKernels.GetPlaces(left, step.HalvingsX, pass.First.ShiftX, _places.AsSpan());
                    _hasFirstPlaces = true;
                }
            }
        }
        if (second is not null && pass.Second.Pass >= 0)
        {
            ref readonly var step = ref plan.Passes[pass.Second.Pass].Step;
            if (step.HalvingsX > 0 || step.HalvingsY > 0 || !pass.Second.IsWhole)
            {
                if (step.IsFast && (step.HalvingsX > 0 || step.HalvingsY > 0))
                {
                    if (step.HalvingsX > 0 || pass.Second.ShiftX != Math.Floor(pass.Second.ShiftX))
                    {
                        _secondLinearPlaces.UnsafeSetCount(width);
                        (_secondLinearColumn, _) = BlurKernels.GetLinearPlaces(left, step.HalvingsX, pass.Second.ShiftX, _secondLinearPlaces.AsSpan());
                        _hasSecondLinear = true;
                    }
                }
                else
                {
                    _secondPlaces.UnsafeSetCount(width);
                    (_secondPlacesColumn, _) = BlurKernels.GetPlaces(left, step.HalvingsX, pass.Second.ShiftX, _secondPlaces.AsSpan());
                    _hasSecondPlaces = true;
                }
            }
        }
    }

    // Reads a row of a picture that can be halved and moved.
    private void Read(LightSurface surface, in FilterStep step, in FilterRead read, bool isSecond, int left, int y, Span<Vector4> pixels)
    {
        if (step.HalvingsX == 0 && step.HalvingsY == 0 && read.IsWhole)
        {
            ReadRow(surface, step.RepeatsEdge, left - (long)read.ShiftX, y - (long)read.ShiftY, pixels);
            return;
        }
        if (step.IsFast && (step.HalvingsX > 0 || step.HalvingsY > 0))
        {
            ReadLinear(surface, step, read, isSecond, left, y, pixels);
            return;
        }

        // Its rows are mixed first, because these are fewer pixels.
        ReadOnlySpan<BlurKernels.SplinePlace> places;
        long firstColumn;
        int columnCount;
        int placeBase;
        var hasCached = isSecond ? _hasSecondPlaces : _hasFirstPlaces;
        if (hasCached)
        {
            var allPlaces = (isSecond ? _secondPlaces : _places).AsSpan();
            places = allPlaces.Slice(left - _rowLeft, pixels.Length);
            placeBase = places[0].First;
            firstColumn = (isSecond ? _secondPlacesColumn : _firstPlacesColumn) + (long)placeBase;
            columnCount = places[^1].First - placeBase + 4;
        }
        else
        {
            _places.UnsafeSetCount(pixels.Length);
            var span = _places.AsSpan();
            (firstColumn, columnCount) = BlurKernels.GetPlaces(left, step.HalvingsX, read.ShiftX, span);
            places = span;
            placeBase = 0;
        }
        BlurKernels.SplinePlace rowPlace = default;
        var (firstRow, _) = BlurKernels.GetPlaces(y, step.HalvingsY, read.ShiftY, new Span<BlurKernels.SplinePlace>(ref rowPlace));
        var area = surface.Pixels;
        if (firstColumn >= area.Left && firstColumn + columnCount <= area.Right
            && (step.RepeatsEdge || (firstRow >= area.Top && firstRow + 3L < area.Bottom)))
        {
            var colOffset = (int)(firstColumn - area.Left);
            var r0 = surface.GetRow(Math.Clamp(firstRow, area.Top, area.Bottom - 1)).Slice(colOffset, columnCount);
            var r1 = surface.GetRow(Math.Clamp(firstRow + 1, area.Top, area.Bottom - 1)).Slice(colOffset, columnCount);
            var r2 = surface.GetRow(Math.Clamp(firstRow + 2, area.Top, area.Bottom - 1)).Slice(colOffset, columnCount);
            var r3 = surface.GetRow(Math.Clamp(firstRow + 3, area.Top, area.Bottom - 1)).Slice(colOffset, columnCount);
            var mixed = GetSource(columnCount);
            for (var x = 0; x < columnCount; x++)
            {
                mixed[x] = BlurKernels.Mix(rowPlace, r0[x], r1[x], r2[x], r3[x]);
            }
            for (var x = 0; x < pixels.Length; x++)
            {
                ref readonly var place = ref places[x];
                var idx = place.First - placeBase;
                pixels[x] = BlurKernels.Mix(place, mixed[idx], mixed[idx + 1], mixed[idx + 2], mixed[idx + 3]);
            }
            return;
        }
        var rows = GetSource(5 * columnCount);
        Span<Vector4> first = rows[..columnCount], second = rows.Slice(columnCount, columnCount), third = rows.Slice(2 * columnCount, columnCount), fourth = rows.Slice(3 * columnCount, columnCount);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow, first);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 1L, second);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 2L, third);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 3L, fourth);
        var mixedFallback = rows.Slice(4 * columnCount, columnCount);
        for (var x = 0; x < mixedFallback.Length; x++)
        {
            mixedFallback[x] = BlurKernels.Mix(rowPlace, first[x], second[x], third[x], fourth[x]);
        }
        for (var x = 0; x < pixels.Length; x++)
        {
            ref readonly var place = ref places[x];
            var idx = place.First - placeBase;
            pixels[x] = BlurKernels.Mix(place, mixedFallback[idx], mixedFallback[idx + 1], mixedFallback[idx + 2], mixedFallback[idx + 3]);
        }
    }

    // Bilinear upsampling for fast blurs, matching GPU ReadPicture in FilterProgram.glsl.
    private void ReadLinear(LightSurface surface, in FilterStep step, in FilterRead read, bool isSecond, int left, int y, Span<Vector4> pixels)
    {
        var mixX = step.HalvingsX > 0 || read.ShiftX != Math.Floor(read.ShiftX);
        var mixY = step.HalvingsY > 0 || read.ShiftY != Math.Floor(read.ShiftY);
        long firstColumn;
        int columnCount;
        int placeBase = 0;
        ReadOnlySpan<BlurKernels.LinearPlace> places = default;
        if (mixX)
        {
            var hasCached = isSecond ? _hasSecondLinear : _hasFirstLinear;
            if (hasCached)
            {
                var allPlaces = (isSecond ? _secondLinearPlaces : _linearPlaces).AsSpan();
                places = allPlaces.Slice(left - _rowLeft, pixels.Length);
                placeBase = places[0].First;
                firstColumn = (isSecond ? _secondLinearColumn : _firstLinearColumn) + (long)placeBase;
                columnCount = places[^1].First - placeBase + 2;
            }
            else
            {
                _linearPlaces.UnsafeSetCount(pixels.Length);
                var span = _linearPlaces.AsSpan();
                (firstColumn, columnCount) = BlurKernels.GetLinearPlaces(left, step.HalvingsX, read.ShiftX, span);
                places = span;
            }
        }
        else
        {
            (firstColumn, columnCount) = (left - (long)read.ShiftX, pixels.Length);
        }
        if (mixY)
        {
            BlurKernels.LinearPlace rowPlace = default;
            var (firstRow, _) = BlurKernels.GetLinearPlaces(y, step.HalvingsY, read.ShiftY, new Span<BlurKernels.LinearPlace>(ref rowPlace));
            var rows = GetSource(3 * columnCount);
            Span<Vector4> first = rows[..columnCount], second = rows.Slice(columnCount, columnCount), mixed = rows.Slice(2 * columnCount, columnCount);
            ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow, first);
            ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 1L, second);
            var shareY = rowPlace.Share;
            for (var x = 0; x < columnCount; x++)
            {
                mixed[x] = first[x] + (second[x] - first[x]) * shareY;
            }
            if (!mixX)
            {
                mixed.CopyTo(pixels);
                return;
            }
            for (var x = 0; x < pixels.Length; x++)
            {
                ref readonly var place = ref places[x];
                var idx = place.First - placeBase;
                var p0 = mixed[idx];
                pixels[x] = p0 + (mixed[idx + 1] - p0) * place.Share;
            }
        }
        else
        {
            var row = GetSource(columnCount);
            ReadRow(surface, step.RepeatsEdge, firstColumn, y - (long)read.ShiftY, row);
            for (var x = 0; x < pixels.Length; x++)
            {
                ref readonly var place = ref places[x];
                var idx = place.First - placeBase;
                var p0 = row[idx];
                pixels[x] = p0 + (row[idx + 1] - p0) * place.Share;
            }
        }
    }

    // Reads the places that a matrix gives for the pixels of a row. Each one is between four pixels.
    private static void ReadTurned(LightSurface surface, bool repeatsEdge, in Matrix3x2 matrix, int left, int y, Span<Vector4> pixels)
    {
        var (area, lastRow) = (surface.Pixels, int.MinValue);
        ReadOnlySpan<Vector4> above = GetRow(lastRow), below = GetRow(lastRow + 1);
        for (var x = 0; x < pixels.Length; x++)
        {
            var place = Vector2.Transform(new(left + x + 0.5f, y + 0.5f), matrix) - new Vector2(area.Left + 0.5f, area.Top + 0.5f);
            place = Vector2.Round(place * PlacesPerPixel) / PlacesPerPixel;
            var (first, share) = (new Vector2(MathF.Floor(place.X), MathF.Floor(place.Y)), place - new Vector2(MathF.Floor(place.X), MathF.Floor(place.Y)));
            var (column, row) = ((int)first.X, (int)first.Y);
            if (row != lastRow)
            {
                above = GetRow(row);
                below = GetRow(row + 1);
                lastRow = row;
            }
            pixels[x] = Vector4.Lerp(Vector4.Lerp(Get(above, column), Get(above, column + 1), share.X), Vector4.Lerp(Get(below, column), Get(below, column + 1), share.X), share.Y);
        }

        // An empty row is beyond the picture.
        ReadOnlySpan<Vector4> GetRow(int row) => repeatsEdge || (uint)row < (uint)area.Height ? surface.GetRow(area.Top + Math.Clamp(row, 0, area.Height - 1)) : default;

        Vector4 Get(ReadOnlySpan<Vector4> row, int column)
            => row.IsEmpty || (!repeatsEdge && (uint)column >= (uint)area.Width) ? default : row[Math.Clamp(column, 0, area.Width - 1)];
    }

    // What is beyond the picture is transparent, or as its last pixel.
    private static void ReadRow(LightSurface surface, bool repeatsEdge, long left, long y, Span<Vector4> pixels)
    {
        var area = surface.Pixels;
        if (y < area.Top || y >= area.Bottom)
        {
            if (!repeatsEdge)
            {
                pixels.Clear();
                return;
            }
            y = y < area.Top ? area.Top : area.Bottom - 1;
        }
        BlurKernels.ReadRow(surface.GetRow((int)y), left - area.Left, repeatsEdge, pixels);
    }

    private static void ApplyMatrix(ReadOnlySpan<GpuGradientStop> rows, ReadOnlySpan<Vector4> source, Span<Vector4> destination)
    {
        if (rows[0].Color == Vector4.Zero && rows[1].Color == Vector4.Zero && rows[2].Color == Vector4.Zero
            && rows[3].Color == new Vector4(0, 0, 0, 1) && rows[4].Color == Vector4.Zero)
        {
            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = new Vector4(0, 0, 0, Math.Clamp(source[i].W, 0, 1));
            }
            return;
        }
        var matrix = new ColorMatrix(rows[0].Color, rows[1].Color, rows[2].Color, rows[3].Color, rows[4].Color);
        ref var src = ref MemoryMarshal.GetReference(source[..destination.Length]);
        ref var dst = ref MemoryMarshal.GetReference(destination);
        for (nint i = 0; i < destination.Length; i += 4)
        {
            LayerKernels.ApplyMatrix(matrix, Load(ref src, i), isClipped: true).CopyTo(ref Unsafe.Add(ref dst, i));
        }
    }

    // Leaves nothing beside a rectangle. All numbers begin at the first pixel of the pass.
    private static void Cut(Vector4 rectangle, int left, int y, Span<Vector4> pixels)
    {
        if (y < rectangle.Y || y >= rectangle.W)
        {
            pixels.Clear();
            return;
        }
        pixels[..Math.Clamp((int)rectangle.X - left, 0, pixels.Length)].Clear();
        pixels[Math.Clamp((int)rectangle.Z - left, 0, pixels.Length)..].Clear();
    }

    // Each of the four numbers has its curve. As with a matrix, the color of a pixel below one step of 8 bits counts in proportion if the curves show it.
    private static void ApplyCurves(ReadOnlySpan<GpuGradientStop> items, Span<Vector4> pixels)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        var fullShare = Vector128.Create(items[0].Color.Y != 0 ? 0 : 1f);
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            var light = Divide(Load(ref first, i), out _, out var hasColor);
            var share = VectorHelper.Max(VectorHelper.Min(light.Alpha * 255, Vector128<float>.One), fullShare) & hasColor;
            new PixelColors(light.Red * share, light.Green * share, light.Blue * share, light.Alpha).CopyTo(ref Unsafe.Add(ref first, i));
        }
        var numbers = MemoryMarshal.Cast<Vector4, float>(pixels);
        for (var channel = 0; channel < 4; channel++)
        {
            ApplyCurve(items, items[channel + 1].Color, numbers[channel..]);
        }
        foreach (ref var pixel in pixels)
        {
            pixel = pixel with { W = 1 } * pixel.W;
        }
    }

    // Changes each fourth number.
    private static void ApplyCurve(ReadOnlySpan<GpuGradientStop> items, Vector4 curve, Span<float> numbers)
    {
        switch ((ColorCurveKind)curve.X)
        {
            case ColorCurveKind.Power:
                const int stride = 16; // Four pixels
                for (var i = 0; i < numbers.Length; i += stride)
                {
                    var number = Vector128.Create(numbers[i], numbers[i + 4], numbers[i + 8], numbers[i + 12]);
                    var isPositive = Vector128.GreaterThan(number, Vector128<float>.Zero);
                    var power = Vector128.ConditionalSelect(isPositive, VectorMath.Pow(VectorHelper.Min(number, Vector128<float>.One), curve.Z), Vector128.Create(curve.Z > 0 ? 0 : ColorCurve.LargestPower));
                    power = VectorHelper.Min(power, Vector128.Create(ColorCurve.LargestPower)); // An infinite one times 0 is no number
                    var value = VectorHelper.Min(VectorHelper.Max(power * curve.Y + Vector128.Create(curve.W), Vector128<float>.Zero), Vector128<float>.One);
                    (numbers[i], numbers[i + 4], numbers[i + 8], numbers[i + 12]) = (value[0], value[1], value[2], value[3]);
                }
                break;
            case ColorCurveKind.Table or ColorCurveKind.Steps:
                var values = MemoryMarshal.Cast<GpuGradientStop, float>(items[(int)curve.Z..]);
                var (last, isTable) = ((int)curve.Y - 1, (ColorCurveKind)curve.X == ColorCurveKind.Table);
                for (var i = 0; i < numbers.Length; i += 4)
                {
                    var number = Math.Clamp(numbers[i], 0, 1);
                    numbers[i] = Math.Clamp(isTable ? GetFromTable(values, last, number) : Get(values, Math.Min((int)((number + (float)ColorCurve.NearStep) * curve.Y), last)), 0, 1);
                }
                break;
            default:
                for (var i = 0; i < numbers.Length; i += 4)
                {
                    numbers[i] = Math.Clamp(Math.Clamp(numbers[i], 0, 1) * curve.Y + curve.Z, 0, 1);
                }
                break;
        }

        static float GetFromTable(ReadOnlySpan<float> values, int last, float number)
        {
            var place = number * last;
            var index = Math.Min((int)place, Math.Max(last - 1, 0));
            var share = place - index;
            return Get(values, index) * (1 - share) + Get(values, Math.Min(index + 1, last)) * share; // Exact at both ends, however large the other value is
        }

        // An item has four values, and a number that says what it is.
        static float Get(ReadOnlySpan<float> values, int index) => values[index / 4 * (Unsafe.SizeOf<GpuGradientStop>() / sizeof(float)) + index % 4];
    }

    private static void MixWithFactors(Vector4 factors, ReadOnlySpan<Vector4> below, ReadOnlySpan<Vector4> top, Span<Vector4> destination)
    {
        for (var x = 0; x < destination.Length; x++)
        {
            var b = below[x];
            var t = top[x];
            destination[x] = CutColor(t * b * factors.X + t * factors.Y + b * factors.Z + new Vector4(factors.W));
        }
    }

    // What a step calculates is cut to what a color can be.
    private static Vector4 CutColor(Vector4 color) => Vector4.Clamp(color, Vector4.Zero, new(Math.Clamp(color.W, 0, 1)));

    // Numbers below 0 and above 1 keep their meaning, and take no more time than others.
    private static void Encode(ReadOnlySpan<Vector4> source, Span<Vector4> destination)
    {
        ref var src = ref MemoryMarshal.GetReference(source[..destination.Length]);
        ref var dst = ref MemoryMarshal.GetReference(destination);
        ref var lines = ref SrgbLines.Reference;
        for (nint i = 0; i < destination.Length; i += 4)
        {
            var light = Divide(Load(ref src, i), out var alpha, out var hasColor);
            light = new(SrgbLines.EncodeSigned(light.Red, ref lines), SrgbLines.EncodeSigned(light.Green, ref lines), SrgbLines.EncodeSigned(light.Blue, ref lines), light.Alpha);
            Multiply(light, alpha, hasColor).CopyTo(ref Unsafe.Add(ref dst, i));
        }
    }

    private static void Decode(ReadOnlySpan<Vector4> source, Span<Vector4> destination)
    {
        ref var src = ref MemoryMarshal.GetReference(source[..destination.Length]);
        ref var dst = ref MemoryMarshal.GetReference(destination);
        ref var lines = ref SrgbLines.DecodeReference;
        for (nint i = 0; i < destination.Length; i += 4)
        {
            var numbers = Divide(Load(ref src, i), out var alpha, out var hasColor);
            numbers = new(SrgbLines.DecodeSigned(numbers.Red, ref lines), SrgbLines.DecodeSigned(numbers.Green, ref lines), SrgbLines.DecodeSigned(numbers.Blue, ref lines), numbers.Alpha);
            Multiply(numbers, alpha, hasColor).CopyTo(ref Unsafe.Add(ref dst, i));
        }
    }

    /// <summary>Changes the numbers of four colors to the ones of another <see cref="BlendSpace"/>, as the shader of the last step of a filter.</summary>
    /// <param name="colors">The colors, multiplied by their alpha.</param>
    /// <param name="steps">What <see cref="ColorMixing.GetConversionFrom"/> gives.</param>
    public static PixelColors Convert(in PixelColors colors, GpuFilterColors steps)
    {
        if ((colors.Red | colors.Green | colors.Blue | colors.Alpha).AsInt32() == Vector128<int>.Zero)
        {
            return colors; // Much of a large layer can be empty
        }
        var light = Divide(colors, out var alpha, out var hasColor);
        if ((steps & (GpuFilterColors.DecodeSrgb | GpuFilterColors.DecodeDisplayP3)) != 0)
        {
            light = new(VectorMath.DecodeSrgb(light.Red), VectorMath.DecodeSrgb(light.Green), VectorMath.DecodeSrgb(light.Blue), light.Alpha);
        }
        if ((steps & (GpuFilterColors.DecodeDisplayP3 | GpuFilterColors.EncodeDisplayP3)) != 0)
        {
            light = (steps & GpuFilterColors.DecodeDisplayP3) != 0 ? ColorKernels.FromDisplayP3(light) : ColorKernels.ToDisplayP3(light);
        }
        if ((steps & (GpuFilterColors.EncodeSrgb | GpuFilterColors.EncodeDisplayP3)) != 0)
        {
            ref var lines = ref SrgbLines.Reference;
            light = new(SrgbLines.EncodeSigned(light.Red, ref lines), SrgbLines.EncodeSigned(light.Green, ref lines), SrgbLines.EncodeSigned(light.Blue, ref lines), light.Alpha);
        }
        var isCut = (steps & GpuFilterColors.Cut) != 0;
        Vector128<float> smallest = Vector128.Create(isCut ? 0 : -LayerKernels.MaxLight), largest = Vector128.Create(isCut ? 1 : LayerKernels.MaxLight);
        light = new(Clamp(light.Red), Clamp(light.Green), Clamp(light.Blue), light.Alpha);
        return Multiply(light, alpha, hasColor);

        Vector128<float> Clamp(Vector128<float> value) => VectorHelper.Min(VectorHelper.Max(value, smallest), largest);
    }

    private static void EncodeDisplayP3(Span<Vector4> pixels)
    {
        ColorKernels.ToDisplayP3(MemoryMarshal.Cast<Vector4, Vector128<float>>(pixels));
        Encode(pixels, pixels);
    }

    private static void DecodeDisplayP3(Span<Vector4> pixels)
    {
        Decode(pixels, pixels);
        ColorKernels.FromDisplayP3(MemoryMarshal.Cast<Vector4, Vector128<float>>(pixels));
    }

    /// <summary>Decodes a row of premultiplied encoded pixels into premultiplied linear sRGB light in place.</summary>
    internal static void DecodeRow(Span<Vector4> pixels, BlendSpace blendSpace = BlendSpace.EncodedSrgb)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        nint i = 0;
        for (; i + 4 <= pixels.Length; i += 4)
        {
            var numbers = Divide(Load(ref first, i), out var alpha, out var hasColor);
            numbers = new(VectorMath.DecodeSrgb(numbers.Red), VectorMath.DecodeSrgb(numbers.Green), VectorMath.DecodeSrgb(numbers.Blue), numbers.Alpha);
            Multiply(numbers, alpha, hasColor).CopyTo(ref Unsafe.Add(ref first, i));
        }
        for (; i < pixels.Length; i++)
        {
            ref var pixel = ref Unsafe.Add(ref first, i);
            var alpha = pixel.W;
            if (alpha >= Paint.MinAlpha)
            {
                var straight = pixel.AsVector128() / alpha;
                var linear = VectorMath.DecodeSrgb(straight) * alpha;
                pixel = linear.WithElement(3, alpha).AsVector4();
            }
            else
            {
                pixel = default;
            }
        }
        if (blendSpace.IsDisplayP3())
        {
            ColorKernels.FromDisplayP3(MemoryMarshal.Cast<Vector4, Vector128<float>>(pixels));
        }
    }

    // Takes the alpha out of the colors. A pixel without one has nothing to divide.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors Divide(PixelColors colors, out Vector128<float> alpha, out Vector128<float> hasColor)
    {
        hasColor = Vector128.GreaterThanOrEqual(colors.Alpha, Vector128.Create(Paint.MinAlpha));
        alpha = Vector128.ConditionalSelect(hasColor, colors.Alpha, Vector128<float>.One);
        return new(colors.Red / alpha, colors.Green / alpha, colors.Blue / alpha, colors.Alpha);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors Multiply(PixelColors colors, Vector128<float> alpha, Vector128<float> hasColor)
    {
        colors = new(colors.Red * alpha, colors.Green * alpha, colors.Blue * alpha, colors.Alpha);
        colors.Keep(hasColor);
        return colors;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PixelColors Load(ref Vector4 first, nint index)
    {
        ref var pixels = ref Unsafe.Add(ref first, index);
        return PixelColors.FromPixels(pixels, Unsafe.Add(ref pixels, 1), Unsafe.Add(ref pixels, 2), Unsafe.Add(ref pixels, 3));
    }
}
