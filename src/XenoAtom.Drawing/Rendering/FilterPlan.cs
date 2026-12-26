// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What the program of a <see cref="FilterStepKind.Points"/> does with a pixel. The shaders have the same numbers.</summary>
internal enum FilterOperation
{
    /// <summary>Puts a pixel of a picture on the stack: the first one with 0, the second one with 1, and nothing with 2.</summary>
    Read,

    /// <summary>Changes the color with the matrix in this item and the next four, and cuts it to 0 to 1.</summary>
    Matrix,

    /// <summary>Turns linear light into the numbers of sRGB.</summary>
    Encode,

    /// <summary>Turns the numbers of sRGB into linear light.</summary>
    Decode,

    /// <summary>Multiplies the color in this item by the alpha of the pixel.</summary>
    Tint,

    /// <summary>Puts the last color over the one before it. One is left.</summary>
    Over,
}

/// <summary>How a pass, or the target, reads the picture of another one.</summary>
/// <param name="Pass">The index of the pass, or -1 for none.</param>
/// <param name="ShiftX">How far the picture is moved to the right, in pixels of the filter: a multiple of 1/256 of its own pixels.</param>
/// <param name="ShiftY">How far it is moved down.</param>
internal readonly record struct FilterRead(int Pass, double ShiftX, double ShiftY)
{
    public static FilterRead None => new(-1, 0, 0);

    /// <summary>Gets whether pixels are read as they are, if the picture is not halved.</summary>
    public bool IsWhole => ShiftX == Math.Floor(ShiftX) && ShiftY == Math.Floor(ShiftY);
}

/// <summary>A picture on the way to the result of a <see cref="FilterGraph"/>.</summary>
internal struct FilterPass
{
    /// <summary>What makes it, and its pixels. If nobody can see something in it, it has none, and is not drawn.</summary>
    public FilterStep Step;

    /// <summary>What it reads. Only <see cref="FilterStepKind.Points"/> can have a second picture.</summary>
    public FilterRead First;
    public FilterRead Second;

    /// <summary>For <see cref="FilterStepKind.Points"/>, its program among <see cref="FilterPlan.Program"/>.</summary>
    public int FirstItem;
    public int ItemCount;

    /// <summary>The last pass that reads it, or the number of passes if this is the target.</summary>
    public int LastReader;

    /// <summary>The operation that gives its pixels.</summary>
    internal int Operation;

    /// <summary>Whether all of its pixels can have a color, also where the layer is empty.</summary>
    internal bool FillsEmpty;

    /// <summary>The pixels that are read.</summary>
    internal Rect32 Needed;
}

/// <summary>
/// Finds the passes that draw a <see cref="FilterGraph"/>, and the pixels of each one. Both renderers have the same passes. It knows no object of the GPU.
/// </summary>
/// <remarks>
/// <para>
/// A step that only changes single colors has no pass of its own. It is an operation, and so is the change from linear light to the numbers of sRGB. Operations
/// become the program of one pass as soon as somebody needs their pixels with the neighbors, or at the end.
/// </para>
/// <para>
/// It goes over the passes three times: from the content on to find them, from the target back to find which pixels each one needs, and from the content on
/// again, because outside of what a pass can give a color, nothing needs to be drawn.
/// </para>
/// </remarks>
internal sealed class FilterPlan
{
    /// <summary>The least number of pixels that a renderer lets the content of a layer have, however small its target is.</summary>
    public const long MinMaxPixels = 1 << 20;

    /// <summary>The length that a texture can have on all devices.</summary>
    public const int MinMaxLength = 4096;

    // What is drawn sharp is in the content too, so it is halved later than the one of a layer that is only blurred.
    private const int TimesMaxPixels = 2;

    // A pass with a longer program becomes two. So no chain of steps makes a single draw call long.
    private const int MaxOperations = 32;

    // Farther away than this, there is nothing.
    private const int MaxPlace = 1 << 29;

    // With this many, all that a graph can read has room.
    private const int MaxHalvings = 30;

    // Where the target reads a halved picture, the spline reads two and a half of the larger pixels, and the place is in one of them.
    private const double ReachOfSpline = 3.5;

    // A GPU knows 2^8 places between two pixels.
    private const int BitsOfPlace = 8;

    // A product with the numbers of a layer stays finite in a shader.
    private const float MaxFactor = 1e20f;

    private UnsafeList<FilterPass> _passes = new();
    private UnsafeList<Operation> _operations = new();
    private UnsafeList<GpuGradientStop> _program = new();
    private bool _isClipped;

    /// <summary>Gets the bytes of the lists in this plan.</summary>
    public long ListSize => (long)Unsafe.SizeOf<FilterPass>() * _passes.Count + (long)Unsafe.SizeOf<Operation>() * _operations.Count
        + (long)Unsafe.SizeOf<GpuGradientStop>() * _program.Count;

    /// <summary>Gets the passes. Each one comes after what it reads, and the first one is the content of the layer.</summary>
    public Span<FilterPass> Passes => _passes.AsSpan();

    /// <summary>Gets the programs of all passes: an operation is in <see cref="GpuGradientStop.Offset"/>, and its numbers are in the color.</summary>
    public ReadOnlySpan<GpuGradientStop> Program => _program.AsSpan();

    /// <summary>Gets the index of the pass that has the result.</summary>
    public int Result { get; private set; }

    /// <summary>
    /// Gets how often the whole filter is halved, because the layer would have too many pixels. The pixels of all passes are so much larger than the ones of the
    /// target, and the content is drawn with them.
    /// </summary>
    public int Halvings { get; private set; }

    /// <summary>Gets how many pixels of the content can be visible in a complete frame, with the halvings.</summary>
    public Size32 ContentView { get; private set; }

    /// <summary>Gets whether a step mixes pixels that are beside each other, so that a hard edge becomes a slow change.</summary>
    public bool HasBlur { get; private set; }

    /// <summary>Gets the step of the content, as the ones of a <see cref="BlurPlan"/>: with the halvings from the target on.</summary>
    public FilterStep FirstStep => GetStep(0);

    /// <summary>Gets the step whose picture the target reads.</summary>
    public FilterStep LastStep => GetStep(Result);

    /// <summary>Finds the passes.</summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers. All are finite.</param>
    /// <param name="content">What the content can cover, in pixels of the target.</param>
    /// <param name="hasMargin">Whether one more pixel on each side of the content is needed, for a backdrop that has to see that nothing is there.</param>
    /// <param name="visible">The pixels of the target that are needed. There is at least one.</param>
    /// <param name="matrix">Moves the layer to pixels of the target.</param>
    /// <param name="limits">How large the pictures can be.</param>
    /// <param name="isEncoded">Whether the frame mixes the numbers of sRGB, and not linear light.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <returns>Whether something can be seen.</returns>
    public bool TryBuild(FilterGraph graph, ReadOnlySpan<double> numbers, RectF64 content, bool hasMargin, Rect32 visible, in Matrix3x2F64 matrix, in FilterLimits limits, bool isEncoded, bool isClipped)
    {
        (_isClipped, HasBlur) = (isClipped, false);
        Halvings = GetHalvings(graph, numbers, matrix, content.Size, limits);
        ContentView = GetContentView(limits.View, GetReach(graph, numbers, matrix, Halvings));
        _passes.Clear();
        _operations.Clear();
        _program.Clear();
        AddPasses(graph, numbers, matrix, isEncoded);
        SetNeeded(visible);
        return TrySetPixels(Scale(content, Halvings), hasMargin, limits.MaxLength);
    }

    /// <summary>
    /// Gets how many pixels beside a pixel a renderer can read for it: to the left and to the right, and up and down. A change of a pixel can be seen as far away.
    /// </summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers.</param>
    /// <param name="matrix">Moves the layer to pixels of the target.</param>
    /// <param name="content">The size of the content in these pixels, without a clip. For a large one, a renderer can halve the whole filter.</param>
    public static Size32 GetReach(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, SizeF64 content)
    {
        content = new(Math.Min(content.Width, 4.0 * MaxPlace), Math.Min(content.Height, 4.0 * MaxPlace));
        var (width, height) = (0.0, 0.0);
        for (var halvings = 0; ; halvings++)
        {
            var (reach, spline) = (GetReach(graph, numbers, matrix, halvings), halvings == 0 ? 0 : ReachOfSpline);
            (width, height) = (Math.Max(width, Math.ScaleB(reach.Width + spline, halvings)), Math.Max(height, Math.ScaleB(reach.Height + spline, halvings)));
            if (halvings == MaxHalvings || HasRoom(GetSize(content, reach, halvings), new(default, MinMaxPixels, MinMaxLength)))
            {
                return new((int)Math.Min(width, MaxPlace), (int)Math.Min(height, MaxPlace));
            }
        }
    }

    // With some halvings of the whole filter, and in its pixels.
    private static (long Width, long Height, bool FillsEmpty) GetReach(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, int halvings)
    {
        var (width, height, fillsEmpty) = (0L, 0L, false);
        foreach (ref readonly var node in graph.Nodes)
        {
            if (node.Kind == FilterNodeKind.ColorMatrix)
            {
                fillsEmpty |= numbers[node.FirstNumber + ColorMatrix.Length - 1] >= Paint.MinAlpha;
            }
            else if (node.Kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow)
            {
                var blur = BlurFormula.GetReach(GetEllipse(node, numbers, matrix, halvings));
                var (x, y) = node.Kind == FilterNodeKind.DropShadow ? GetShift(node, numbers, matrix, halvings) : default;
                (width, height) = (width + blur.Width + (long)Math.Ceiling(Math.Abs(x)), height + blur.Height + (long)Math.Ceiling(Math.Abs(y)));
            }
        }
        return (width, height, fillsEmpty);
    }

    // A matrix that gives a color to empty pixels can fill a whole pass, even far from the content, as in the shadow of such a matrix.
    private static SizeF64 GetSize(SizeF64 content, (long Width, long Height, bool FillsEmpty) reach, int halvings)
    {
        var size = Scale(content, halvings);
        return reach.FillsEmpty ? new(size.Width + 2 * reach.Width, size.Height + 2 * reach.Height) : size;
    }

    // This must not depend on what is visible now, or a part of a frame would get other colors than the whole one.
    private static int GetHalvings(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, SizeF64 content, in FilterLimits limits)
    {
        for (var halvings = 0; ; halvings++)
        {
            var reach = GetReach(graph, numbers, matrix, halvings);
            var (size, view) = (GetSize(content, reach, halvings), Scale(new SizeF64(limits.View.Width, limits.View.Height), halvings));
            if (halvings == MaxHalvings || HasRoom(new(Math.Min(size.Width, view.Width + 2.0 * reach.Width), Math.Min(size.Height, view.Height + 2.0 * reach.Height)), limits))
            {
                return halvings;
            }
        }
    }

    // This is less than with the reach that is known before the plan. That one has to be right for each number of halvings, and for a content without an end it is
    // thousands of times as large as the target. Filters in the content would then have larger pixels than they need.
    private Size32 GetContentView(Size32 view, (long Width, long Height, bool FillsEmpty) reach)
    {
        var spline = Halvings == 0 ? 0 : Math.Ceiling(ReachOfSpline);
        return new(GetLength(view.Width, reach.Width), GetLength(view.Height, reach.Height));

        int GetLength(int length, long reach) => (int)Math.Min(Math.Ceiling(Math.ScaleB(length, -Halvings)) + 2 * (reach + spline), MaxPlace);
    }

    private static bool HasRoom(SizeF64 content, in FilterLimits limits)
    {
        // On each side, the content can cover a part of a pixel, and one more is the margin.
        const int sides = 4;
        var (width, height) = (content.Width + sides, content.Height + sides);
        return width * height <= (double)limits.MaxPixels * TimesMaxPixels && Math.Max(width, height) <= limits.MaxLength - 2 * BlurPlan.Border;
    }

    private static SizeF64 Scale(SizeF64 size, int halvings) => new(Math.ScaleB(size.Width, -halvings), Math.ScaleB(size.Height, -halvings));

    private static RectF64 Scale(RectF64 rect, int halvings)
        => new(Math.ScaleB(rect.Left, -halvings), Math.ScaleB(rect.Top, -halvings), Math.ScaleB(rect.Right, -halvings), Math.ScaleB(rect.Bottom, -halvings));

    // The blur of a step. A huge one has its limit in pixels of the target. So each halving makes it smaller, and at some point there is room for what it reads.
    private static BlurEllipse GetEllipse(in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, int halvings)
    {
        var ellipse = BlurEllipse.Create(FilterGraph.GetDeviations(node, numbers), matrix);
        return halvings == 0 ? ellipse : new(Math.ScaleB(ellipse.X, -halvings), Math.ScaleB(ellipse.Y, -halvings), ellipse.Correlation);
    }

    // How far the shadow of a step is from what has it. The limit is one in pixels of the target too.
    private static (double X, double Y) GetShift(in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, int halvings)
    {
        double x = numbers[node.FirstNumber], y = numbers[node.FirstNumber + 1];
        return (Get(matrix.M11, matrix.M21), Get(matrix.M12, matrix.M22));

        double Get(double a, double b)
        {
            var shift = x * a + y * b;
            if (double.IsNaN(shift))
            {
                // Both products overflowed, with opposite signs. Scale the offset first so they can still cancel.
                shift = Math.ScaleB(Math.ScaleB(x, -1025) * a + Math.ScaleB(y, -1025) * b, 1025);
            }
            return Math.ScaleB(Math.Clamp(shift, -MaxPlace, MaxPlace), -halvings);
        }
    }

    // Moves a picture by a multiple of 1/256 of its own pixels, so that a shader has the exact place of each one. A whole number of pixels stays one.
    private FilterRead CreateRead(int pass, (double X, double Y) shift)
    {
        ref readonly var step = ref _passes.UnsafeGetRefAt(pass).Step;
        return new(pass, Round(shift.X, step.HalvingsX), Round(shift.Y, step.HalvingsY));

        static double Round(double shift, int halvings)
        {
            var bits = Math.Max(BitsOfPlace - halvings, 0);
            return Math.ScaleB(Math.Round(Math.ScaleB(shift, bits)), -bits);
        }
    }

    private void AddPasses(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, bool isEncoded)
    {
        AddPass(new() { Step = new() { Kind = FilterStepKind.Content }, First = FilterRead.None, Second = FilterRead.None, Operation = -1 });
        var value = AddRead(new(0, 0, 0), isEncoded, fillsEmpty: false);
        foreach (ref readonly var node in graph.Nodes)
        {
            var isStepEncoded = node.Space is { } space ? space == BlendSpace.EncodedSrgb : isEncoded;
            switch (node.Kind)
            {
                case FilterNodeKind.ColorMatrix:
                    value = AddMatrix(Convert(value, isStepEncoded), new(FilterGraph.GetNumbers(node, numbers)[..ColorMatrix.Length]));
                    break;
                case FilterNodeKind.Blur:
                    var ellipse = GetEllipse(node, numbers, matrix, Halvings);
                    if (BlurFormula.GetReach(ellipse) != Size32.Zero)
                    {
                        value = Draw(Convert(value, isStepEncoded));
                        value = AddRead(new(AddBlur(GetPass(value), ellipse), 0, 0), value.IsEncoded, value.FillsEmpty);
                    }
                    break;
                case FilterNodeKind.DropShadow:
                    value = AddShadow(value, node, numbers, matrix, isStepEncoded);
                    break;
            }
        }
        value = Convert(value, isEncoded);
        ref readonly var last = ref _operations.UnsafeGetRefAt(value.Operation);
        value = last.Kind == FilterOperation.Read ? value : Draw(value); // The target can read a picture that is halved
        Result = GetPass(value);
    }

    // The alpha is the same number for linear light and for sRGB. So the picture is blurred as it is, and what is above the shadow needs no pass of its own.
    private Value AddShadow(Value value, in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, bool isEncoded)
    {
        var values = FilterGraph.GetNumbers(node, numbers);
        var color = new Vector4((float)values[4], (float)values[5], (float)values[6], (float)Math.Min(values[7], 1));
        if (!(color.W >= Paint.MinAlpha))
        {
            return Convert(value, isEncoded);
        }
        value = Draw(value);
        var blurred = AddBlur(GetPass(value), GetEllipse(node, numbers, matrix, Halvings));
        var shadow = AddRead(CreateRead(blurred, GetShift(node, numbers, matrix, Halvings)), isEncoded, value.FillsEmpty);
        shadow = Add(shadow, new() { Kind = FilterOperation.Tint, Color = CellFrame.GetValues(Color.FromLinear(color), isEncoded, _isClipped) });
        value = Convert(value, isEncoded);
        _operations.Add(new() { Kind = FilterOperation.Over, First = shadow.Operation, Second = value.Operation });
        return value with { Operation = _operations.Count - 1, Count = value.Count + shadow.Count + 1 };
    }

    // The passes of a blur. Returns the last one, or the one before it if there is nothing to do.
    private int AddBlur(int pass, in BlurEllipse ellipse)
    {
        var (halvingsX, halvingsY) = BlurFormula.GetHalvings(ellipse);
        var last = Math.Max(halvingsX, halvingsY);
        for (var i = 1; i <= last; i++)
        {
            Add(FilterStepKind.Halve, i, default);
        }
        var (rows, columns) = BlurFormula.GetPasses(ellipse, halvingsX, halvingsY, first: 0);
        if (rows.GetReach(isRow: true) != Size32.Zero)
        {
            Add(FilterStepKind.BlurRows, last, rows);
        }
        if (columns.GetReach(isRow: false) != Size32.Zero)
        {
            Add(FilterStepKind.BlurColumns, last, columns);
        }
        return pass;

        void Add(FilterStepKind kind, int copy, BlurPass blur)
        {
            HasBlur = true;
            pass = AddPass(new()
            {
                Step = new() { Kind = kind, HalvingsX = Math.Min(copy, halvingsX), HalvingsY = Math.Min(copy, halvingsY), Blur = blur },
                First = new(pass, 0, 0), Second = FilterRead.None, Operation = -1, FillsEmpty = _passes[pass].FillsEmpty,
            });
        }
    }

    private int AddPass(in FilterPass pass)
    {
        _passes.AddByRef(pass);
        return _passes.Count - 1;
    }

    // Gives the pixels of a value a pass, unless there is one that has them.
    private Value Draw(Value value)
    {
        ref readonly var operation = ref _operations.UnsafeGetRefAt(value.Operation);
        if (operation.Kind == FilterOperation.Read && operation.Read is { ShiftX: 0, ShiftY: 0 } read && _passes[read.Pass].Step is { HalvingsX: 0, HalvingsY: 0 })
        {
            return value;
        }
        var pass = new FilterPass { Step = new() { Kind = FilterStepKind.Points }, First = FilterRead.None, Second = FilterRead.None, Operation = value.Operation, FillsEmpty = value.FillsEmpty };
        AddReads(value.Operation, ref pass);
        return AddRead(new(AddPass(pass), 0, 0), value.IsEncoded, value.FillsEmpty);
    }

    // The pictures of an operation: at most two.
    private void AddReads(int index, ref FilterPass pass)
    {
        while (index >= 0)
        {
            ref readonly var operation = ref _operations.UnsafeGetRefAt(index);
            if (operation.Kind == FilterOperation.Read)
            {
                if (pass.First.Pass < 0)
                {
                    pass.First = operation.Read;
                }
                else if (operation.Read != pass.First)
                {
                    pass.Second = operation.Read;
                }
                return;
            }
            AddReads(operation.Second, ref pass);
            index = operation.First;
        }
    }

    // The pass of a value that Draw has returned.
    private int GetPass(Value value) => _operations[value.Operation].Read.Pass;

    private Value AddRead(FilterRead read, bool isEncoded, bool fillsEmpty)
    {
        _operations.Add(new() { Kind = FilterOperation.Read, Read = read, First = -1, Second = -1 });
        return new(_operations.Count - 1, 1, isEncoded, fillsEmpty);
    }

    private Value Add(Value value, Operation operation)
    {
        value = value.Count < MaxOperations ? value : Draw(value);
        (operation.First, operation.Second) = (value.Operation, -1);
        _operations.Add(operation);
        return value with { Operation = _operations.Count - 1, Count = value.Count + 1 };
    }

    private Value Convert(Value value, bool isEncoded)
        => value.IsEncoded == isEncoded ? value : Add(value, new() { Kind = isEncoded ? FilterOperation.Encode : FilterOperation.Decode }) with { IsEncoded = isEncoded };

    private Value AddMatrix(Value value, in ColorMatrix matrix)
        => Add(value, new() { Kind = FilterOperation.Matrix, Matrix = matrix }) with { FillsEmpty = value.FillsEmpty || matrix.FillsEmpty };

    // From the target back to the content: each pass has all pixels that others read.
    private void SetNeeded(Rect32 visible)
    {
        var passes = Passes;
        ref var result = ref passes[Result];
        result.Needed = GetNeeded(visible, new(Result, 0, 0), result.Step.HalvingsX + Halvings, result.Step.HalvingsY + Halvings);
        result.LastReader = passes.Length;
        for (var i = passes.Length - 1; i > 0; i--)
        {
            ref readonly var pass = ref passes[i];
            if (pass.Needed.IsEmpty)
            {
                continue;
            }
            AddNeeded(pass, pass.First, i);
            if (pass.Second.Pass >= 0)
            {
                AddNeeded(pass, pass.Second, i);
            }
        }
    }

    private void AddNeeded(in FilterPass reader, FilterRead read, int index)
    {
        ref var pass = ref _passes.UnsafeGetRefAt(read.Pass);
        var pixels = reader.Needed;
        switch (reader.Step.Kind)
        {
            case FilterStepKind.Halve:
                var (isHalvedX, isHalvedY) = (reader.Step.HalvingsX > pass.Step.HalvingsX, reader.Step.HalvingsY > pass.Step.HalvingsY);
                pixels = Limit(isHalvedX ? 2L * pixels.Left - 1 : pixels.Left, isHalvedY ? 2L * pixels.Top - 1 : pixels.Top,
                    isHalvedX ? 2L * pixels.Right + 1 : pixels.Right, isHalvedY ? 2L * pixels.Bottom + 1 : pixels.Bottom);
                break;
            case FilterStepKind.BlurRows or FilterStepKind.BlurColumns:
                pixels = Inflate(pixels, reader.Step.Reach);
                break;
            case FilterStepKind.Points:
                pixels = GetNeeded(pixels, read, pass.Step.HalvingsX, pass.Step.HalvingsY);
                break;
        }
        pass.Needed = Rect32.Union(pass.Needed, pixels);
        pass.LastReader = Math.Max(pass.LastReader, index);
    }

    // The pixels of a picture that some pixels read, which can be halved and moved.
    private static Rect32 GetNeeded(Rect32 pixels, FilterRead read, int halvingsX, int halvingsY)
    {
        var (left, right) = Get(pixels.Left, pixels.Right, read.ShiftX, halvingsX);
        var (top, bottom) = Get(pixels.Top, pixels.Bottom, read.ShiftY, halvingsY);
        return Limit(left, top, right, bottom);

        // The spline reads four pixels. Without a halving, a place between two pixels reads both.
        static (long First, long End) Get(int first, int end, double shift, int halvings) => halvings == 0
            ? ((long)Math.Floor(first - shift), (long)Math.Ceiling(end - shift))
            : ((long)Math.Floor(Math.ScaleB(first + 0.5 - shift, -halvings) - 0.5) - 1, (long)Math.Floor(Math.ScaleB(end - 0.5 - shift, -halvings) - 0.5) + 3);
    }

    // The pixels that can get a color from a picture. This is the way back.
    private static Rect32 GetReached(Rect32 pixels, FilterRead read, int halvingsX, int halvingsY)
    {
        if (pixels.IsEmpty)
        {
            return default;
        }
        var (left, right) = Get(pixels.Left, pixels.Right, read.ShiftX, halvingsX);
        var (top, bottom) = Get(pixels.Top, pixels.Bottom, read.ShiftY, halvingsY);
        return Limit(left, top, right, bottom);

        static (long First, long End) Get(int first, int end, double shift, int halvings) => halvings == 0
            ? ((long)Math.Floor(first + shift), (long)Math.Ceiling(end + shift))
            : ((long)Math.Floor(Math.ScaleB(first - 1.5, halvings) - 0.5 + shift), (long)Math.Ceiling(Math.ScaleB(end + 1.5, halvings) + 0.5 + shift));
    }

    private static Rect32 Inflate(Rect32 pixels, Size32 reach)
        => pixels.IsEmpty ? default : Limit((long)pixels.Left - reach.Width, (long)pixels.Top - reach.Height, (long)pixels.Right + reach.Width, (long)pixels.Bottom + reach.Height);

    private static Rect32 Limit(long left, long top, long right, long bottom)
        => new((int)Math.Clamp(left, -MaxPlace, MaxPlace), (int)Math.Clamp(top, -MaxPlace, MaxPlace), (int)Math.Clamp(right, -MaxPlace, MaxPlace), (int)Math.Clamp(bottom, -MaxPlace, MaxPlace));

    // From the content on: outside of what a pass can give a color, nothing needs to be drawn.
    private bool TrySetPixels(RectF64 content, bool hasMargin, int maxLength)
    {
        var passes = Passes;
        for (var i = 0; i < passes.Length; i++)
        {
            ref var pass = ref passes[i];
            var pixels = pass.Needed;
            if (pass.Step.Kind == FilterStepKind.Content)
            {
                content = RectF64.Intersect(content, pixels);
                pixels = content.IsEmpty ? default : hasMargin ? Rect32.Intersect(content.RoundOut().Inflate(1), pixels) : content.RoundOut();
            }
            else if (!pass.FillsEmpty)
            {
                var second = pass.Second.Pass < 0 ? default : GetPixelsWithColor(pass, pass.Second);
                pixels = Rect32.Union(Rect32.Intersect(GetPixelsWithColor(pass, pass.First), pixels), Rect32.Intersect(second, pixels)); // Nothing is between both
            }

            // Nobody reads what is beyond the needed pixels, so they have no border, for which a target as large as a texture can be has no room. With one, the
            // last pixels beside such a target are missing.
            pass.Step.RepeatsEdge = pixels == pass.Needed;
            var length = maxLength - (pass.Step.RepeatsEdge ? 0 : 2 * BlurPlan.Border);
            pass.Step.Pixels = pixels.IsEmpty ? default : Rect32.Intersect(pixels, Rect32.FromSize(pixels.Left, pixels.Top, length, length));
            if (pass.Step.Kind == FilterStepKind.Points && !pass.Step.Pixels.IsEmpty)
            {
                pass.FirstItem = _program.Count;
                WriteOperation(pass, pass.Operation);
                pass.ItemCount = _program.Count - pass.FirstItem;
            }
        }
        return !passes[0].Step.Pixels.IsEmpty && !passes[Result].Step.Pixels.IsEmpty;
    }

    private FilterStep GetStep(int pass)
    {
        var step = _passes[pass].Step;
        (step.HalvingsX, step.HalvingsY) = (step.HalvingsX + Halvings, step.HalvingsY + Halvings);
        return step;
    }

    private Rect32 GetPixelsWithColor(in FilterPass pass, FilterRead read)
    {
        ref readonly var before = ref _passes.UnsafeGetRefAt(read.Pass);
        var pixels = before.Step.Pixels;
        switch (pass.Step.Kind)
        {
            case FilterStepKind.Halve:
                return pixels.IsEmpty ? default : BlurPlan.Halve(pixels, pass.Step.HalvingsX > before.Step.HalvingsX, pass.Step.HalvingsY > before.Step.HalvingsY);
            case FilterStepKind.Points:
                return GetReached(pixels, read, before.Step.HalvingsX, before.Step.HalvingsY);
            default:
                return Inflate(pixels, pass.Step.Reach);
        }
    }

    // What an operation reads comes before it. A value has at most as many operations as MaxOperations and the two of a shadow, so this is never deep.
    private void WriteOperation(in FilterPass pass, int index)
    {
        ref readonly var operation = ref _operations.UnsafeGetRefAt(index);
        if (operation.Kind == FilterOperation.Read)
        {
            var isFirst = operation.Read == pass.First;
            _program.Add(new(new(_passes[operation.Read.Pass].Step.Pixels.IsEmpty ? 2 : isFirst ? 0 : 1, 0, 0, 0), (float)FilterOperation.Read));
            return;
        }
        WriteOperation(pass, operation.First);
        if (operation.Second >= 0)
        {
            WriteOperation(pass, operation.Second);
        }
        if (operation.Kind != FilterOperation.Matrix)
        {
            _program.Add(new(operation.Color, (float)operation.Kind));
            return;
        }
        ref readonly var matrix = ref operation.Matrix;
        foreach (var row in (ReadOnlySpan<Vector4>)[matrix.Red, matrix.Green, matrix.Blue, matrix.Alpha, matrix.Constants])
        {
            _program.Add(new(Vector4.Clamp(row, new(-MaxFactor), new(MaxFactor)), (float)FilterOperation.Matrix));
        }
    }

    // The result of a step: an operation, how many there are up to it, what its numbers are, and whether it has a color where the layer is empty.
    private readonly record struct Value(int Operation, int Count, bool IsEncoded, bool FillsEmpty);

    private struct Operation
    {
        public FilterOperation Kind;

        /// <summary>The operations before it, or -1 for none.</summary>
        public int First;
        public int Second;
        public FilterRead Read;
        public Vector4 Color;
        public ColorMatrix Matrix;
    }
}
