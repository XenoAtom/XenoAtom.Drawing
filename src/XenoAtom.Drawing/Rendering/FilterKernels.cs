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
    private UnsafeList<BlurKernels.LinearPlace> _linearPlaces = new();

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
        _linearPlaces.Clear();
        if (pass.Tile != ImageTile.None)
        {
            DrawTiled(plan, pass, program[1..], first, second, target, firstRow, endRow);
            return;
        }
        for (var y = firstRow; y < endRow; y++)
        {
            Cancellation?.Check();
            Compute(plan, pass, program, first, second, left, y, width).CopyTo(target.GetRow(y));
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
        _others.UnsafeSetCount(length);
        Span<Vector4> below = _colors.AsSpan(), top = _others.AsSpan();
        var (count, turn) = (0, default(Matrix3x2));
        var place = new Point32(left + pass.WayOfTile.Width - pass.Step.Pixels.Left, y + pass.WayOfTile.Height - pass.Step.Pixels.Top); // In the program
        for (var i = 0; i < program.Length; i++)
        {
            ref readonly var item = ref program[i];
            var pixels = count == 2 ? top : below; // Of the last color of the stack
            switch ((FilterOperation)item.Offset)
            {
                case FilterOperation.Read:
                    Debug.Assert(count < 2);
                    pixels = count++ == 0 ? below : top;
                    var (surface, read) = item.Color.X == 0 ? (first, pass.First) : (second, pass.Second);
                    if (item.Color.X >= 2 || surface is null)
                    {
                        pixels.Clear();
                    }
                    else if (pass.IsTurned)
                    {
                        ReadTurned(surface, plan.Passes[read.Pass].Step.RepeatsEdge, turn, left, y, pixels[..width]);
                        pixels[width..].Clear();
                    }
                    else
                    {
                        Read(surface, plan.Passes[read.Pass].Step, read, left, y, pixels[..width]);
                        pixels[width..].Clear();
                    }
                    break;
                case FilterOperation.Matrix:
                    ApplyMatrix(program.Slice(i, 5), pixels);
                    i += 4;
                    break;
                case FilterOperation.Encode:
                    Encode(pixels);
                    break;
                case FilterOperation.Decode:
                    Decode(pixels);
                    break;
                case FilterOperation.EncodeDisplayP3:
                    EncodeDisplayP3(pixels);
                    break;
                case FilterOperation.DecodeDisplayP3:
                    DecodeDisplayP3(pixels);
                    break;
                case FilterOperation.CutColor:
                    foreach (ref var pixel in pixels)
                    {
                        pixel = CutColor(pixel);
                    }
                    break;
                case FilterOperation.Tint:
                    foreach (ref var pixel in pixels)
                    {
                        pixel = item.Color * pixel.W;
                    }
                    break;
                case FilterOperation.Flood:
                    (count++ == 0 ? below : top).Fill(item.Color);
                    break;
                case FilterOperation.Cut:
                    Cut(item.Color, place.X, place.Y, pixels);
                    break;
                case FilterOperation.Curves:
                    var itemCount = (int)item.Color.X;
                    ApplyCurves(program.Slice(i, itemCount), pixels);
                    i += itemCount - 1;
                    break;
                case FilterOperation.Blend:
                    count--;
                    LayerKernels.Blend((BlendMode)item.Color.X, below, top);
                    break;
                case FilterOperation.Arithmetic:
                    count--;
                    MixWithFactors(item.Color, below, top);
                    break;
                case FilterOperation.Turn:
                    var move = program[++i].Color;
                    turn = new(item.Color.X, item.Color.Y, item.Color.Z, item.Color.W, move.X, move.Y);
                    break;
                case FilterOperation.Over:
                    count--;
                    for (var x = 0; x < below.Length; x++)
                    {
                        below[x] = top[x] + below[x] * (1 - top[x].W);
                    }
                    break;
                case >= FilterOperation.Largest:
                    Debug.Assert(count < 2);
                    i += ReadNeighbors(program[i..], first, second, left, y, place, count++ == 0 ? below : top) - 1;
                    break;
                default:
                    throw new UnreachableException();
            }
        }
        Debug.Assert(count == 1);
        _listSize = Math.Max(_listSize, (long)Unsafe.SizeOf<Vector4>() * (2 * length + _sourceCount) + (long)Unsafe.SizeOf<BlurKernels.SplinePlace>() * _places.Count
            + (long)Unsafe.SizeOf<BlurKernels.LinearPlace>() * _linearPlaces.Count + (long)sizeof(int) * _columns.Count);
        return below[..width];
    }

    // Reads a row of a picture that can be halved and moved.
    private void Read(LightSurface surface, in FilterStep step, in FilterRead read, int left, int y, Span<Vector4> pixels)
    {
        if (step.HalvingsX == 0 && step.HalvingsY == 0 && read.IsWhole)
        {
            ReadRow(surface, step.RepeatsEdge, left - (long)read.ShiftX, y - (long)read.ShiftY, pixels);
            return;
        }
        if (step.IsFast && (step.HalvingsX > 0 || step.HalvingsY > 0))
        {
            ReadLinear(surface, step, read, left, y, pixels);
            return;
        }

        // Its rows are mixed first, because these are fewer pixels.
        _places.UnsafeSetCount(pixels.Length);
        var places = _places.AsSpan();
        var (firstColumn, columnCount) = BlurKernels.GetPlaces(left, step.HalvingsX, read.ShiftX, places);
        BlurKernels.SplinePlace rowPlace = default;
        var (firstRow, _) = BlurKernels.GetPlaces(y, step.HalvingsY, read.ShiftY, new Span<BlurKernels.SplinePlace>(ref rowPlace));
        var rows = GetSource(5 * columnCount);
        Span<Vector4> first = rows[..columnCount], second = rows.Slice(columnCount, columnCount), third = rows.Slice(2 * columnCount, columnCount), fourth = rows.Slice(3 * columnCount, columnCount);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow, first);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 1L, second);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 2L, third);
        ReadRow(surface, step.RepeatsEdge, firstColumn, firstRow + 3L, fourth);
        var mixed = rows.Slice(4 * columnCount, columnCount);
        for (var x = 0; x < mixed.Length; x++)
        {
            mixed[x] = BlurKernels.Mix(rowPlace, first[x], second[x], third[x], fourth[x]);
        }
        for (var x = 0; x < pixels.Length; x++)
        {
            ref readonly var place = ref places[x];
            var four = mixed.Slice(place.First, 4);
            pixels[x] = BlurKernels.Mix(place, four[0], four[1], four[2], four[3]);
        }
    }

    // Bilinear upsampling for fast blurs, matching GPU ReadPicture in FilterProgram.glsl.
    private void ReadLinear(LightSurface surface, in FilterStep step, in FilterRead read, int left, int y, Span<Vector4> pixels)
    {
        var mixX = step.HalvingsX > 0 || read.ShiftX != Math.Floor(read.ShiftX);
        var mixY = step.HalvingsY > 0 || read.ShiftY != Math.Floor(read.ShiftY);
        long firstColumn;
        int columnCount;
        Span<BlurKernels.LinearPlace> places = default;
        if (mixX)
        {
            _linearPlaces.UnsafeSetCount(pixels.Length);
            places = _linearPlaces.AsSpan();
            (firstColumn, columnCount) = BlurKernels.GetLinearPlaces(left, step.HalvingsX, read.ShiftX, places);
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
                var p0 = mixed[place.First];
                pixels[x] = p0 + (mixed[place.First + 1] - p0) * place.Share;
            }
        }
        else
        {
            var row = GetSource(columnCount);
            ReadRow(surface, step.RepeatsEdge, firstColumn, y - (long)read.ShiftY, row);
            for (var x = 0; x < pixels.Length; x++)
            {
                ref readonly var place = ref places[x];
                var p0 = row[place.First];
                pixels[x] = p0 + (row[place.First + 1] - p0) * place.Share;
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

    private static void ApplyMatrix(ReadOnlySpan<GpuGradientStop> rows, Span<Vector4> pixels)
    {
        var matrix = new ColorMatrix(rows[0].Color, rows[1].Color, rows[2].Color, rows[3].Color, rows[4].Color);
        ref var first = ref MemoryMarshal.GetReference(pixels);
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            LayerKernels.ApplyMatrix(matrix, Load(ref first, i), isClipped: true).CopyTo(ref Unsafe.Add(ref first, i));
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

    private static void MixWithFactors(Vector4 factors, Span<Vector4> below, ReadOnlySpan<Vector4> top)
    {
        for (var x = 0; x < below.Length; x++)
        {
            below[x] = CutColor(top[x] * below[x] * factors.X + top[x] * factors.Y + below[x] * factors.Z + new Vector4(factors.W));
        }
    }

    // What a step calculates is cut to what a color can be.
    private static Vector4 CutColor(Vector4 color) => Vector4.Clamp(color, Vector4.Zero, new(Math.Clamp(color.W, 0, 1)));

    // Numbers below 0 and above 1 keep their meaning, and take no more time than others.
    private static void Encode(Span<Vector4> pixels)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        ref var lines = ref SrgbLines.Reference;
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            var light = Divide(Load(ref first, i), out var alpha, out var hasColor);
            light = new(SrgbLines.EncodeSigned(light.Red, ref lines), SrgbLines.EncodeSigned(light.Green, ref lines), SrgbLines.EncodeSigned(light.Blue, ref lines), light.Alpha);
            Multiply(light, alpha, hasColor).CopyTo(ref Unsafe.Add(ref first, i));
        }
    }

    private static void Decode(Span<Vector4> pixels)
    {
        ref var first = ref MemoryMarshal.GetReference(pixels);
        for (nint i = 0; i < pixels.Length; i += 4)
        {
            var numbers = Divide(Load(ref first, i), out var alpha, out var hasColor);
            numbers = new(VectorMath.DecodeSrgb(numbers.Red), VectorMath.DecodeSrgb(numbers.Green), VectorMath.DecodeSrgb(numbers.Blue), numbers.Alpha);
            Multiply(numbers, alpha, hasColor).CopyTo(ref Unsafe.Add(ref first, i));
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
        Encode(pixels);
    }

    private static void DecodeDisplayP3(Span<Vector4> pixels)
    {
        Decode(pixels);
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
