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

    /// <summary>
    /// Only as the first one: all that follows is done for another pixel, the last one of the area in this item. It stands for the pixels beyond the edge. These
    /// three are in the order of <see cref="ImageTile"/>.
    /// </summary>
    Clamp,

    /// <summary>The same, but the area is repeated.</summary>
    Repeat,

    /// <summary>The same, but the area is repeated, and each second one is reversed.</summary>
    Mirror,

    /// <summary>Puts the color in this item on the stack.</summary>
    Flood,

    /// <summary>Leaves nothing of the last color if the pixel is beside the rectangle in this item.</summary>
    Cut,

    /// <summary>
    /// Changes red, green, blue and alpha with curves. This item has the number of all items of the operation, and whether empty pixels get a color. The next
    /// four have the curves: a <see cref="ColorCurveKind"/>, and then the factor and the start of a line, the factor, the exponent and the start of a power, or
    /// the number of values and the first item with four of them. The values are behind the four curves.
    /// </summary>
    Curves,

    /// <summary>Mixes the last color with the one before it, after the <see cref="BlendMode"/> in this item. One is left.</summary>
    Blend,

    /// <summary>Mixes the last color with the one before it, after the four factors in this item. One is left.</summary>
    Arithmetic,

    /// <summary>
    /// What follows reads the place that a matrix gives, between pixels. Its four numbers are in this item. The next one has how far it moves, and the way to the
    /// place of the pass in its page, which the matrix does not know.
    /// </summary>
    Turn,

    /// <summary>Turns linear sRGB light into the encoded numbers of Display P3.</summary>
    EncodeDisplayP3,

    /// <summary>Turns the encoded numbers of Display P3 into linear sRGB light.</summary>
    DecodeDisplayP3,

    /// <summary>Cuts a premultiplied color to 0 to alpha, with alpha in 0 to 1.</summary>
    CutColor,

    /// <summary>
    /// Puts the largest numbers of some pixels of a picture on the stack, all in the same row or column. The item has how far away the first and the last one are, how
    /// many pixels are from one to the next, and twice the picture, as <see cref="Read"/>, with 1 more if they are in a column. If the last step is shorter, nothing is
    /// left out. This one and all that follow are only in the program of a pass with <see cref="FilterPass.HasNeighbors"/>.
    /// </summary>
    Largest,

    /// <summary>The same for the smallest numbers.</summary>
    Smallest,

    /// <summary>
    /// Puts the sum of some pixels of a picture on the stack, each one with its factor. This item has the number of all items of the operation, the columns and the
    /// rows, and whether the alpha stays. The next one has how far away the upper left pixel is, what is added, and the picture. The factors are behind it, row by row.
    /// </summary>
    Kernel,

    /// <summary>
    /// Puts the light on the stack that the alpha of a picture gives, as the height of a surface. The eight items have: the area whose edges count, the matrix
    /// from pixels to the layer, a pixel, how much the slopes of the pixels are in the layer, the way from that pixel to the light and its
    /// <see cref="LightSourceKind"/>, its axis and its cone, its color and the height of the surface, and the strength with the two exponents and the picture. The
    /// second exponent is below 0 for a <see cref="DiffuseLightFilter"/>.
    /// </summary>
    Light,

    /// <summary>
    /// Puts a place between the pixels of a picture on the stack. This item has the matrix that gives it from two numbers of a map. The next one has the picture and the
    /// map, as <see cref="Read"/>, and these two numbers: 0 is red, and 3 the alpha.
    /// </summary>
    Displace,

    /// <summary>
    /// Puts a noise on the stack. This item has the number of all items of the operation, the number of octaves, and whether it is a fractal one. The next one has the
    /// pixel from which the places count. Then each octave has three: how many cells a pixel to the right and one down has, where this pixel is in its cell and which
    /// one this is, and for a noise that repeats, the first cell and the number of cells. At the end is the <see cref="NoiseFilter.Table"/>.
    /// </summary>
    Noise,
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

    /// <summary>For <see cref="FilterStepKind.Picture"/>, the index of its step in the graph.</summary>
    public int Node;

    /// <summary>The last pass that reads it, or the number of passes if this is the target.</summary>
    public int LastReader;

    /// <summary>The operation that gives its pixels.</summary>
    internal int Operation;

    /// <summary>What is beyond an area, for a pass that also has the pixels there.</summary>
    internal ImageTile Tile;

    /// <summary>This area: the one of a backdrop, or the region of a step.</summary>
    internal Rect32 TileArea;

    /// <summary>How far the area, what the program reads and all of its places are moved to be beside the pixels of the pass.</summary>
    public Size32 WayOfTile;

    /// <summary>Whether it turns the picture that it reads. Only the last pass can do this.</summary>
    internal bool IsTurned;

    /// <summary>Whether its program has an operation from <see cref="FilterOperation.Largest"/> on, for which the GPU has a shader of its own.</summary>
    public bool HasNeighbors;

    /// <summary>How many pixels the table of a <see cref="ConvolutionFilter"/> reads for each one, or 0 without a table.</summary>
    public int Reads;

    /// <summary>All that it can have a color in, whoever reads it.</summary>
    internal Rect32 Area;

    /// <summary>The pixels that are read.</summary>
    internal Rect32 Needed;
}

/// <summary>
/// Finds the passes that draw a <see cref="FilterGraph"/>, and the pixels of each one. Both renderers have the same passes. It knows no object of the GPU.
/// </summary>
/// <remarks>
/// <para>
/// A step that only changes or mixes single pixels has no pass of its own. It is an operation, and so is the change from linear light to the numbers of sRGB.
/// Operations become the program of one pass as soon as somebody needs their pixels with the neighbors, or if several steps read them, or at the end. A
/// program reads at most two pictures, and never has more than two colors at once.
/// </para>
/// <para>
/// What reads neighbors, but is no blur, is an operation too: it reads a picture that has its pixels, and others can follow it in the same program.
/// </para>
/// <para>
/// It goes over the passes three times: from the content on to find them, from the target back to find which pixels each one needs, and from the content on
/// again, because outside of what a pass can give a color, nothing needs to be drawn.
/// </para>
/// <para>
/// An area has whole pixels: all that its rectangle touches. The result of a step ends at its region. In a backdrop, all of them end at the area of the backdrop
/// too. The pixels beside an area are transparent, or stand for some in it if a blur has edges.
/// </para>
/// <para>
/// Such an area is upright. So if the layer is turned or slanted, its content and all steps are upright too, and one more pass turns the result.
/// </para>
/// </remarks>
internal sealed class FilterPlan
{
    /// <summary>The least number of pixels that a renderer lets the content of a layer have, however small its target is.</summary>
    public const long MinMaxPixels = 1 << 20;

    /// <summary>The length that a texture can have on all devices.</summary>
    public const int MinMaxLength = 4096;

    // A pixel with a larger table counts more than once for the limit of all pixels: once for so many reads. All other passes read fewer.
    private const int ReadsOfPixel = 64;

    // What is drawn sharp is in the content too, so it is halved later than the one of a layer that is only blurred.
    private const int TimesMaxPixels = 2;

    // A pass with a longer program becomes two. So no chain of steps makes a single draw call long.
    private const int MaxOperations = 32;

    // Curves are slower than the other operations.
    private const int OperationsOfCurves = 4;

    // And what reads many pixels, or computes a noise, is slower than these. So it is never computed twice for two readers.
    private const int OperationsOfNeighbors = 16;

    // How many pixels a pass reads at most for the largest or the smallest numbers. So a window of any size needs a few passes.
    private const int MaxPixelsOfWindow = 17;

    // The items of FilterOperation.Light.
    private const int ItemsOfLight = 8;

    // How much a place can be before a whole number of pixels, and still counts as on it.
    private const double NearPixel = 1.0 / 1024;

    // Farther apart than this, the cells of a noise that repeats have no meaning any more, and a shader would have no numbers for them.
    private const double MaxCellsPerPixel = 4096;

    // What several steps read is only computed again for each of them if it has at most so many operations.
    private const int MaxSharedOperations = 2;

    // After so many steps that only change colors, or fewer, the program of a pass still has room to read the target itself.
    private const int MaxStepsFromTarget = 8;

    // Farther away than this, there is nothing.
    private const int MaxPlace = 1 << 29;

    // With this many, all that a graph can read has room.
    private const int MaxHalvings = 30;

    // Where the target reads a halved picture, the spline reads two and a half of the larger pixels, and the place is in one of them.
    private const double ReachOfSpline = 3.5;

    // It reads two whole pixels on each side of a place.
    private const int PixelsOfSpline = 2;

    // A turned pixel covers parts of others, and its place is between them.
    internal const int PixelsOfTurn = 3;

    // So many pixels beside the content, a turned result without an end has one. It is seldom needed as far: only if the axes of the layer are almost parallel, and
    // then a few pixels of the target would touch millions of them.
    private const int RoomOfTurn = 512;

    // A GPU knows 2^8 places between two pixels.
    private const int BitsOfPlace = 8;

    // A product with the numbers of a layer stays finite in a shader.
    private const float MaxFactor = 1e20f;

    private static readonly Rect32 s_everywhere = new(-MaxPlace, -MaxPlace, MaxPlace, MaxPlace);

    private static readonly RectF64 s_farthest = new(-2.0 * MaxPlace, -2.0 * MaxPlace, 2.0 * MaxPlace, 2.0 * MaxPlace);

    private static readonly RectF64 s_endless = new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);

    private UnsafeList<FilterPass> _passes = new();
    private UnsafeList<Operation> _operations = new();
    private UnsafeList<GpuGradientStop> _program = new();

    // The results of the steps.
    private UnsafeList<Value> _values = new();
    private bool _isDisplayP3;
    private bool _isClipped;
    private BlurQuality _blurQuality;

    // For each step, a pixel near all that can be seen of it in a complete frame.
    private UnsafeList<Point32> _origins = new();

    // Whether the first pass is what lies below a layer. It is there already, and nothing is transparent around it. The passes up to the last one below only halve it.
    private bool _isBackdrop;
    private int _lastBelow = -1;

    // The area of a backdrop, in pixels of the filter.
    private Rect32 _area;

    // What can be drawn in the content, and whether a backdrop in it needs a pixel around that. How long the pictures can be.
    private RectF64 _content;
    private bool _hasMargin;
    private int _maxLength;

    // Moves the layer to pixels of the filter.
    private Matrix3x2F64 _matrix;

    // Moves the pixels of upright steps to the ones of the target, both with the halvings of the filter, and back.
    private bool _isTurned;
    private Matrix3x2F64 _turn;
    private Matrix3x2F64 _turnBack;

    // The pixels before the turn beyond which nothing of the result is needed.
    private Rect32 _end;

    /// <summary>Gets the passes. Each one comes after what it reads, and the first one is the content of the layer, or what a backdrop reads.</summary>
    public Span<FilterPass> Passes => _passes.AsSpan();

    /// <summary>
    /// Gets the programs of all passes: an operation is in <see cref="GpuGradientStop.Offset"/>, and its numbers are in the color. A rectangle begins at the first
    /// pixel of its pass.
    /// </summary>
    public ReadOnlySpan<GpuGradientStop> Program => _program.AsSpan();

    /// <summary>Gets the bytes of the lists in this plan.</summary>
    public long ListSize => (long)Unsafe.SizeOf<FilterPass>() * _passes.Count + (long)Unsafe.SizeOf<Operation>() * _operations.Count
        + (long)Unsafe.SizeOf<GpuGradientStop>() * _program.Count + (long)Unsafe.SizeOf<Value>() * _values.Count + (long)Unsafe.SizeOf<Point32>() * _origins.Count;

    /// <summary>Gets the index of the pass that has the result.</summary>
    public int Result { get; private set; }

    /// <summary>
    /// Gets how often the whole filter is halved, because the layer would have too many pixels. The pixels of all passes are so much larger than the ones of the
    /// target, and the content is drawn with them.
    /// </summary>
    public int Halvings { get; private set; }

    /// <summary>Gets what moves the layer to the pixels in which its content is drawn, without the halvings. If the filter is upright, but the layer is not, these are not the ones of the target.</summary>
    public Matrix3x2F64 ContentMatrix { get; private set; }

    /// <summary>Gets what moves the layer to the pixels of the passes, with the halvings of the filter. A <see cref="FilterStepKind.Picture"/> is drawn with it.</summary>
    public Matrix3x2F64 Matrix => _matrix;

    /// <summary>Gets the unhalved turn matrix such that <c>ContentMatrix * UnscaledTurn == matrix</c> (identity when not turned).</summary>
    public Matrix3x2F64 UnscaledTurn => _isTurned
        ? new(_turn.M11, _turn.M12, _turn.M21, _turn.M22, Math.ScaleB(_turn.M31, Halvings), Math.ScaleB(_turn.M32, Halvings))
        : Matrix3x2F64.Identity;

    /// <summary>Gets the inverse of <see cref="UnscaledTurn"/> (identity when not turned).</summary>
    public Matrix3x2F64 UnscaledTurnBack => _isTurned
        ? new(_turnBack.M11, _turnBack.M12, _turnBack.M21, _turnBack.M22, Math.ScaleB(_turnBack.M31, Halvings), Math.ScaleB(_turnBack.M32, Halvings))
        : Matrix3x2F64.Identity;

    /// <summary>Gets what can be visible of the content, and of the pictures that steps draw, in a complete frame, with the halvings.</summary>
    public FilterView ContentView { get; private set; }

    /// <summary>Gets whether a step mixes pixels that are beside each other, so that a hard edge becomes a slow change.</summary>
    public bool HasBlur { get; private set; }

    /// <summary>
    /// Gets whether something that can be seen depends on the content, or on what a backdrop reads. If not, all that can be seen is a color that a step makes itself.
    /// </summary>
    public bool ReadsContent => !_passes[0].Step.Pixels.IsEmpty;

    /// <summary>Gets the step of the content, as the ones of a <see cref="BlurPlan"/>: with the halvings from the target on.</summary>
    public FilterStep FirstStep => GetStep(0);

    /// <summary>Gets the step whose picture the target reads.</summary>
    public FilterStep LastStep => GetStep(Result);

    /// <summary>Gets how many pixels the passes count beyond the ones that they have, because of their tables.</summary>
    public long MorePixels
    {
        get
        {
            var count = 0L;
            foreach (ref readonly var pass in _passes.AsSpan())
            {
                var pixels = (long)pass.Step.Pixels.Width * pass.Step.Pixels.Height;
                count += CountPixels(pixels, pass.Reads) - pixels;
            }
            return count;
        }
    }

    /// <summary>Gets how much some pixels count for <see cref="RenderLimitKinds.LayerPixels"/>.</summary>
    /// <param name="pixels">Their number.</param>
    /// <param name="reads">The <see cref="FilterPass.Reads"/> for each of them.</param>
    public static long CountPixels(long pixels, int reads) => reads <= ReadsOfPixel ? pixels : (pixels * reads + ReadsOfPixel - 1) / ReadsOfPixel;

    /// <summary>Finds the passes.</summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers. All are finite.</param>
    /// <param name="bounds">What the content can cover, in the space of the layer.</param>
    /// <param name="clipReach">How far outside of it the pixels of the content can be.</param>
    /// <param name="effects">What is in the content. A backdrop needs one more pixel on each side of it, to see that nothing is there.</param>
    /// <param name="visible">The pixels of the target that are needed. There is at least one.</param>
    /// <param name="seen">The pixels of the target that a backdrop in the content can see, also if a region then cuts them from the result. The visible ones are in them.</param>
    /// <param name="matrix">Moves the layer to pixels of the target.</param>
    /// <param name="canTurn">Whether the content can be drawn with another matrix. One that shows what is below the layer must have the pixels of that.</param>
    /// <param name="limits">How large the pictures can be.</param>
    /// <param name="blendSpace">What the frame mixes.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <param name="blurQuality">How blurs balance speed against exactness when a filter step does not specify one.</param>
    /// <returns>Whether something can be seen.</returns>
    public bool TryBuild(
        FilterGraph graph, ReadOnlySpan<double> numbers, RectF64 bounds, ClipReach clipReach, PictureEffects effects, Rect32 visible, Rect32 seen, in Matrix3x2F64 matrix, bool canTurn, FilterLimits limits, BlendSpace blendSpace, bool isClipped, BlurQuality blurQuality = BlurQuality.Exact)
    {
        (_isClipped, _blurQuality, _isBackdrop, _lastBelow, _isTurned, ContentMatrix) = (isClipped, blurQuality.Normalize(), false, -1, false, matrix);
        if (canTurn && TryMakeUpright(graph, matrix, out var upright, out _turn, out _turnBack))
        {
            (_isTurned, ContentMatrix) = (true, upright);
        }
        Halvings = GetHalvings(graph, numbers, ContentMatrix, RectF64.Intersect(clipReach.GetPixels(bounds, ContentMatrix), s_farthest), effects, isArea: false, limits, out var reach);
        SetContentView(reach);
        var content = RectF64.Intersect(clipReach.GetPixels(bounds, ContentMatrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -Halvings))), Scale(s_farthest, Halvings));
        _end = !_isTurned || graph.GetBounds(bounds, s_endless, numbers).IsFinite ? s_everywhere : Inflate(RoundOut(content), new(RoomOfTurn, RoomOfTurn));
        content = effects.GetPixels(content);
        (_turn, _turnBack) = (Scale(_turn, Halvings), Scale(_turnBack, Halvings));
        Clear();
        var (pixels, hasMargin) = (RoundOut(content), (effects & PictureEffects.HasBackdrop) != 0);
        AddPass(new() { Step = new() { Kind = FilterStepKind.Content } }, hasMargin ? Inflate(pixels, new(1, 1)) : pixels);

        // A backdrop in the content can see all of it, so no step cuts it.
        AddPasses(graph, numbers, AddRead(new(0, 0, 0), blendSpace) with { IsOwn = !hasMargin }, ContentMatrix, blendSpace);
        SetNeeded(visible);
        SetNeededOfContents(graph, effects, seen, reach);
        (_content, _hasMargin, _maxLength) = (content, hasMargin, limits.MaxLength);
        return TrySetPixels(graph, numbers);
    }

    // The view of the content is less than with the reach that is known before the plan. That one has to be right for each number of halvings, and for a content
    // without an end it is thousands of times as large as the target. Filters in the content would then have larger pixels than they need.
    private void SetContentView(in GraphReach reach)
    {
        // The target reads some more of a halved result than what is visible.
        var (pixels, more) = (reach.ContentPixels, Halvings == 0 ? default : GetView(default, Halvings));
        pixels = pixels.IsEmpty ? pixels : pixels.Inflate(new InsetsF64(more.Width / 2, more.Height / 2));
        ContentView = new(new(GetLength(reach.ContentView.Width), GetLength(reach.ContentView.Height)), RoundOut(pixels));

        static int GetLength(double length) => (int)Math.Min(Math.Ceiling(length), MaxPlace);
    }

    // A backdrop in the content, or in a picture that a step draws, can see what a region then cuts from the result. One without a backdrop only has what is shown.
    private void SetNeededOfContents(FilterGraph graph, PictureEffects effects, Rect32 seen, in GraphReach reach)
    {
        if (!_isBackdrop && !graph.HasRegions)
        {
            return;
        }
        seen = GetNeeded(seen, FilterRead.None, Halvings, Halvings);
        seen = RoundOut(((RectF64)(_isTurned ? GetTurned(seen, _turnBack) : seen)).Inflate(reach.ContentMargin));
        foreach (ref var pass in Passes)
        {
            if (!pass.Needed.IsEmpty && pass.Step.Kind is FilterStepKind.Content or FilterStepKind.Picture && NeedsAll(graph, GetEffects(graph.Nodes[pass.Node], effects), _isBackdrop))
            {
                // Beside pixels that are read wherever the visible ones are, nobody knows here what a backdrop needs. So each part of a frame has the same ones.
                pass.Needed = reach.HasFarContent ? ContentView.Pixels : Rect32.Union(pass.Needed, seen);
            }
        }
    }

    // What is in the picture of a step, or in the content for the source.
    private static PictureEffects GetEffects(in FilterNode node, PictureEffects effects)
        => node.Kind == FilterNodeKind.Picture ? ((PictureFilter)node.Step).Picture.Effects : effects;

    /// <summary>
    /// Gets whether the regions of a graph do not count for its content, or for a picture that one of its steps draws, because there is a backdrop in it that can read
    /// what is beside a region. The area of a backdrop is one too.
    /// </summary>
    /// <param name="graph">The steps.</param>
    /// <param name="effects">What is in the content or in the picture.</param>
    /// <param name="isBackdrop">Whether the steps change what lies below a layer.</param>
    public static bool NeedsAll(FilterGraph graph, PictureEffects effects, bool isBackdrop)
        => (isBackdrop || graph.HasRegions) && (effects & PictureEffects.HasBackdrop) != 0;

    /// <summary>
    /// Finds the passes for what lies below a layer. The first one is not drawn: it is a part of the target. The ones that only halve it for the whole filter come
    /// next. The result is never one of these.
    /// </summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers. All are finite.</param>
    /// <param name="area">The pixels that the steps can see, from <see cref="GetAreaOfBackdrop"/>.</param>
    /// <param name="drawn">The pixels of the target that are there. In the area beyond them, the ones at the edge are repeated.</param>
    /// <param name="visible">The pixels of the target that are needed.</param>
    /// <param name="halvings">How often the columns and the rows of what shows the result are halved. The result then has no smaller pixels.</param>
    /// <param name="matrix">Moves the layer to pixels of the target.</param>
    /// <param name="limits">How large the pictures can be. The view is the one of what shows the result, in pixels of the target: all that is ever visible is in it.</param>
    /// <param name="blendSpace">What the frame mixes.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <param name="blurQuality">How blurs balance speed against exactness when a filter step does not specify one.</param>
    /// <returns>Whether something can be seen.</returns>
    public bool TryBuildBackdrop(FilterGraph graph, ReadOnlySpan<double> numbers, Rect32 area, Rect32 drawn, Rect32 visible, (int X, int Y) halvings, in Matrix3x2F64 matrix, in FilterLimits limits, BlendSpace blendSpace, bool isClipped, BlurQuality blurQuality = BlurQuality.Exact)
    {
        // Without a result there are no passes either: the ones of the last graph have other pictures.
        Clear();
        (_isClipped, _blurQuality, _isBackdrop, _isTurned) = (isClipped, blurQuality.Normalize(), true, false);

        // A pixel of what shows the result can be partly in the area.
        var shown = GetArea(area, halvings.X, halvings.Y);
        visible = Rect32.Intersect(visible, new(shown.Left << halvings.X, shown.Top << halvings.Y, shown.Right << halvings.X, shown.Bottom << halvings.Y));
        if (visible.IsEmpty)
        {
            return false;
        }
        Halvings = GetHalvings(graph, numbers, matrix, area, PictureEffects.None, isArea: true, limits, out var reach);
        SetContentView(reach);
        _area = GetArea(area, Halvings, Halvings);

        // What is in the target has its pixels. They are only halved after that.
        var pass = AddPass(new() { Step = new() { Kind = FilterStepKind.Content, HalvingsX = -Halvings, HalvingsY = -Halvings } }, s_everywhere);
        for (var i = 1 - Halvings; i <= 0; i++)
        {
            pass = AddPass(new() { Step = new() { Kind = FilterStepKind.Halve, HalvingsX = i, HalvingsY = i }, First = new(pass, 0, 0) }, GetArea(area, Halvings + i, Halvings + i));
        }
        _lastBelow = pass;
        AddPasses(graph, numbers, AddRead(new(pass, 0, 0), blendSpace) with { IsOwn = false }, matrix, blendSpace);
        while (_passes[Result].Step is var step && (step.HalvingsX + Halvings < halvings.X || step.HalvingsY + Halvings < halvings.Y))
        {
            step = new() { Kind = FilterStepKind.Halve, HalvingsX = step.HalvingsX + (step.HalvingsX + Halvings < halvings.X ? 1 : 0), HalvingsY = step.HalvingsY + (step.HalvingsY + Halvings < halvings.Y ? 1 : 0) };
            Result = AddPass(new() { Step = step, First = new(Result, 0, 0) }, GetAreaOfPass(step.HalvingsX, step.HalvingsY));
        }
        SetNeeded(visible);
        SetNeededOfContents(graph, PictureEffects.None, limits.View.Pixels, reach);

        // An area beyond the target has nothing of it. Then the place says which pixel is there for a filter that still has a color.
        var source = Rect32.Intersect(area, drawn);
        (_content, _hasMargin, _maxLength) = (source.IsEmpty ? new(drawn.Left, drawn.Top, drawn.Left, drawn.Top) : source, false, limits.MaxLength);
        return TrySetPixels(graph, numbers);
    }

    /// <summary>Changes the passes for a content in which nothing was drawn, or for a backdrop with nothing below it. Then only what steps make themselves is left.</summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers.</param>
    /// <returns>Whether something can be seen.</returns>
    public bool TryLeaveOutContent(FilterGraph graph, ReadOnlySpan<double> numbers)
    {
        (_content, _hasMargin) = (default, false);
        return TryChangePixels(graph, numbers);
    }

    /// <summary>Says that nothing was drawn in the picture of a step. After the last one, <see cref="TryChangePixels"/> changes the passes that read them.</summary>
    /// <param name="pass">The index of its pass.</param>
    public void LeaveOutPicture(int pass) => _passes.UnsafeGetRefAt(pass).Area = default;

    /// <summary>Finds the pixels of all passes again. The ones that were drawn with something in them keep theirs.</summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers.</param>
    /// <returns>Whether something can be seen.</returns>
    public bool TryChangePixels(FilterGraph graph, ReadOnlySpan<double> numbers)
    {
        _program.Clear();
        return TrySetPixels(graph, numbers);
    }

    /// <summary>Gets the pixels that the steps for what lies below a layer can see, also the ones beyond the target.</summary>
    /// <param name="bounds">The bounds of the area of the backdrop, in pixels of the target.</param>
    public static Rect32 GetAreaOfBackdrop(RectF64 bounds)
    {
        // An edge that a matrix moves to a side of a pixel can be a little beside it. Then the pixels behind it must not count.
        const double unitsPerPixel = 1 << 10;
        bounds = RectF64.Intersect(bounds, s_everywhere);
        return bounds.IsEmpty ? default : new RectF64(Round(bounds.Left), Round(bounds.Top), Round(bounds.Right), Round(bounds.Bottom)).RoundOut();

        static double Round(double value) => Math.Round(value * unitsPerPixel) / unitsPerPixel;
    }

    /// <summary>Moves all rectangles of a program to the place of its pass in a page.</summary>
    /// <param name="program">The program.</param>
    /// <param name="pixels">The pixels of the pass.</param>
    /// <param name="way">How far they are moved.</param>
    public static void MoveProgram(Span<GpuGradientStop> program, Rect32 pixels, Size32 way)
    {
        var (left, top) = (pixels.Left + way.Width, pixels.Top + way.Height);
        for (var i = 0; i < program.Length; i++)
        {
            ref var item = ref program[i];
            switch ((FilterOperation)item.Offset)
            {
                case FilterOperation.Clamp or FilterOperation.Repeat or FilterOperation.Mirror or FilterOperation.Cut:
                    item = new(item.Color + new Vector4(left, top, left, top), item.Offset);
                    break;
                case FilterOperation.Matrix:
                    i += 4;
                    break;
                case FilterOperation.Curves or FilterOperation.Kernel:
                    i += (int)item.Color.X - 1;
                    break;
                case FilterOperation.Displace:
                    i++;
                    break;
                case FilterOperation.Light:
                    // The area, and the pixel in the third item
                    item = new(item.Color + new Vector4(left, top, left, top), item.Offset);
                    Move(ref program[i + 2], left, top);
                    i += ItemsOfLight - 1;
                    break;
                case FilterOperation.Noise:
                    Move(ref program[i + 1], left, top);
                    i += (int)item.Color.X - 1;
                    break;
                case FilterOperation.Turn:
                    // The matrix keeps its numbers, so that the places are rounded in the same way wherever the pass is.
                    ref var next = ref program[++i];
                    next = new(next.Color + new Vector4(0, 0, way.Width, way.Height), next.Offset);
                    break;
            }
        }

        // The first two numbers are a pixel.
        static void Move(ref GpuGradientStop item, int left, int top) => item = new(item.Color + new Vector4(left, top, 0, 0), item.Offset);
    }

    // The same for the steps of a graph: they only need a matrix that stretches if one of them has a rectangle. If not, the finished picture stays as it is.
    private static bool TryMakeUpright(FilterGraph graph, in Matrix3x2F64 matrix, out Matrix3x2F64 upright, out Matrix3x2F64 turn, out Matrix3x2F64 back)
    {
        if (graph.HasRectangles && TrySplit(matrix, graph.CountsPixels, out upright, out turn, out back))
        {
            return true;
        }
        (upright, turn, back) = (matrix, Matrix3x2F64.Identity, Matrix3x2F64.Identity);
        return false;
    }

    // Divides a matrix that turns or slants into one that only stretches, for the content and all steps, and one for the finished picture. Other matrices need this
    // not: with them, a rectangle stays one. Only for what counts pixels in an order, a mirrored layer or a quarter turn is not upright either.
    private static bool TrySplit(in Matrix3x2F64 matrix, bool countsPixels, out Matrix3x2F64 upright, out Matrix3x2F64 turn, out Matrix3x2F64 back)
    {
        // This is less than a hundredth of a pixel in the largest texture.
        const double tolerance = 1.0 / (1 << 21);
        (upright, turn, back) = (matrix, Matrix3x2F64.Identity, Matrix3x2F64.Identity);
        var (width, height) = (double.Hypot(matrix.M11, matrix.M12), double.Hypot(matrix.M21, matrix.M22));
        if ((Math.Abs(matrix.M12) <= tolerance * width && Math.Abs(matrix.M21) <= tolerance * height && (!countsPixels || (matrix.M11 > 0 && matrix.M22 > 0)))
            || (Math.Abs(matrix.M11) <= tolerance * width && Math.Abs(matrix.M22) <= tolerance * height && !countsPixels)
            || !(Math.Abs(matrix.M11 / width * (matrix.M22 / height) - matrix.M12 / width * (matrix.M21 / height)) > tolerance)
            || !matrix.TryInvert(out var inverse))
        {
            return false;
        }

        // The upper left pixel of the target stays near the upper left one of the steps. So a shader has small numbers, wherever the layer is.
        var (left, top) = (Math.Round(-inverse.M31 * width), Math.Round(-inverse.M32 * height));
        if (!(Math.Abs(left) <= MaxPlace && Math.Abs(top) <= MaxPlace))
        {
            return false;
        }
        upright = new(width, 0, 0, height, left, top);
        turn = new Matrix3x2F64(1 / width, 0, 0, 1 / height, -left / width, -top / height) * matrix;
        return turn.TryInvert(out back);
    }

    private void Clear()
    {
        HasBlur = false;
        _passes.Clear();
        _operations.Clear();
        _program.Clear();
        _values.Clear();
    }

    /// <summary>
    /// Gets how many pixels beside a pixel a renderer can read for it: to the left and to the right, and up and down. A change of a pixel can be seen as far away.
    /// </summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers.</param>
    /// <param name="matrix">Moves the layer to pixels of the target.</param>
    /// <param name="bounds">The bounds of the content in the space of the layer, without a clip. For a large one, a renderer can halve the whole filter.</param>
    /// <param name="clipReach">How far outside of them the pixels of the content can be.</param>
    /// <param name="effects">What is in the content.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public static Size32 GetReach(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, RectF64 bounds, ClipReach clipReach, PictureEffects effects, BlurQuality? blurQuality = BlurQuality.Exact)
    {
        var reach = GetReach(graph, numbers, matrix, clipReach.GetPixels(bounds, matrix), effects, isArea: false, Matrix3x2F64.Identity, 0, blurQuality);
        if (!TryMakeUpright(graph, matrix, out var upright, out var turn, out _))
        {
            return reach;
        }

        // A layer that shows what is below it has the reach without the turn.
        var turned = GetReach(graph, numbers, upright, clipReach.GetPixels(bounds, upright), effects, isArea: false, turn, PixelsOfTurn, blurQuality);
        return new(Math.Max(reach.Width, turned.Width), Math.Max(reach.Height, turned.Height));
    }

    /// <summary>Gets the same for what lies below a layer. Nothing beyond the area is read.</summary>
    /// <param name="graph">The steps.</param>
    /// <param name="numbers">Their numbers.</param>
    /// <param name="matrix">Moves the layer to pixels of the target.</param>
    /// <param name="bounds">The bounds of the area in these pixels.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public static Size32 GetReachOfBackdrop(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, RectF64 bounds, BlurQuality? blurQuality = BlurQuality.Exact)
        => GetReach(graph, numbers, matrix, GetAreaOfBackdrop(bounds), PictureEffects.None, isArea: true, Matrix3x2F64.Identity, 0, blurQuality);

    // The turn moves the pixels of the steps to the ones of the target, and reads some more of them.
    private static Size32 GetReach(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, RectF64 content, PictureEffects effects, bool isArea, in Matrix3x2F64 turn, int pixelsOfTurn, BlurQuality? blurQuality)
    {
        content = RectF64.Intersect(content, s_farthest);
        var (width, height) = (0.0, 0.0);
        for (var halvings = 0; ; halvings++)
        {
            var reach = GetReach(graph, numbers, matrix, content, effects, isArea, isTurned: pixelsOfTurn != 0, halvings, new(double.PositiveInfinity, double.PositiveInfinity), s_endless, default, blurQuality);
            var (x, y, spline) = (reach.Width + pixelsOfTurn, reach.Height + pixelsOfTurn, halvings == 0 ? 0 : ReachOfSpline);
            width = Math.Max(width, Math.ScaleB(Math.Ceiling(Math.Abs(turn.M11) * x + Math.Abs(turn.M21) * y) + spline, halvings));
            height = Math.Max(height, Math.ScaleB(Math.Ceiling(Math.Abs(turn.M12) * x + Math.Abs(turn.M22) * y) + spline, halvings));
            if (halvings == MaxHalvings || HasRoom(reach.Size, new(default, MinMaxPixels, MinMaxLength)))
            {
                return new((int)Math.Min(width, MaxPlace), (int)Math.Min(height, MaxPlace));
            }
        }
    }

    // What all steps read together, with some halvings of the whole filter and in its pixels. The view is how many pixels of the result can be visible at once, and
    // the visible ones are where all of these can be. The origins are a pixel for each step, near the ones that are visible of it, unless nobody needs them.
    private static GraphReach GetReach(
        FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, RectF64 content, PictureEffects effects, bool isArea, bool isTurned, int halvings, SizeF64 view, RectF64 visible, Span<Point32> origins, BlurQuality? blurQuality)
    {
        // As in TryBuild, the extra pixels beside the content are in the pixels of the halved picture.
        content = effects.GetPixels(Scale(content, halvings));
        var hasEndlessTile = false;
        Span<NodeReach> nodes = stackalloc NodeReach[graph.Nodes.Length];
        for (var i = 0; i < nodes.Length; i++)
        {
            ref readonly var node = ref graph.Nodes[i];
            ref var result = ref nodes[i];
            var inputs = graph.GetInputs(node);
            var isTarget = node.Kind == FilterNodeKind.Source && isArea;
            result = new() { Bounds = node.Kind == FilterNodeKind.Source ? content : default, Whole = content, StepsFromTarget = isTarget ? 0 : -1, After = new(double.NegativeInfinity) };
            foreach (var input in inputs)
            {
                ref readonly var before = ref nodes[input];
                (result.Width, result.Height) = (Math.Max(result.Width, before.Width), Math.Max(result.Height, before.Height));
                result.Bounds = RectF64.Union(result.Bounds, before.Bounds);
            }
            var hasArea = false;
            if (inputs.Length == 1)
            {
                (hasArea, result.Area) = (nodes[inputs[0]].HasArea, nodes[inputs[0]].Area);
            }
            switch (node.Kind)
            {
                case FilterNodeKind.Blur or FilterNodeKind.DropShadow or FilterNodeKind.Convolution:
                    SizeF64 reach;
                    if (node.Kind == FilterNodeKind.Convolution)
                    {
                        reach = GetReachOfKernel((ConvolutionFilter)node.Step);
                    }
                    else
                    {
                        var ellipse = GetEllipse(node, numbers, matrix, halvings);
                        reach = (node.Quality ?? blurQuality) is { } q
                            ? (SizeF64)BlurFormula.GetReach(ellipse, q == BlurQuality.Fast)
                            : (SizeF64)MaxSize(BlurFormula.GetReach(ellipse, isFast: false), BlurFormula.GetReach(ellipse, isFast: true));
                    }
                    var (x, y) = node.Kind == FilterNodeKind.DropShadow ? GetShift(node, numbers, matrix, halvings) : default;
                    var (width, height) = (reach.Width + Math.Ceiling(Math.Abs(x)), reach.Height + Math.Ceiling(Math.Abs(y)));
                    var (farWidth, farHeight) = (width, height);
                    var around = GetWayBack(x, y) + new InsetsF64(reach.Width, reach.Height); // A shadow is below the picture itself
                    around = Max(around, default);
                    if (node.Edges != ImageTile.None && hasArea)
                    {
                        // The pass before the blur also has what stands for the pixels beside the area. The first ones can be read for the last ones, and a region
                        // that is larger than the area shows more of them.
                        var region = node.HasRegion ? (RectF64)GetRegion(node, numbers, matrix, halvings) : default;
                        result.Bounds = RectF64.Union(result.Area, isArea ? RectF64.Intersect(region, content) : region);
                        (result.SizeWithEdges, result.Edges) = (new(result.Bounds.Width + 2 * width, result.Bounds.Height + 2 * height), new(width, height));
                        if (result.Bounds != result.Area || node.Edges == ImageTile.Repeat)
                        {
                            (farWidth, farHeight) = (Math.Max(width, result.Bounds.Width + 1), Math.Max(height, result.Bounds.Height + 1));
                            result.AreaOfInput = nodes[inputs[0]].StepsFromTarget >= 0 ? null : result.Area;
                        }
                    }
                    else
                    {
                        hasArea = false;
                        result.Bounds = result.Bounds.IsEmpty ? default : result.Bounds.Inflate(new InsetsF64(around.Right, around.Bottom, around.Left, around.Top));
                    }
                    Add(ref result, around, farWidth, farHeight);
                    if (node.Kind == FilterNodeKind.Convolution && FilterGraph.FillsEmpty((ConvolutionFilter)node.Step))
                    {
                        result.Bounds = s_endless;
                    }
                    break;
                case FilterNodeKind.Tile when hasArea:
                    // As for a blur that repeats its edges. Where one without a region can be seen is only known at the end.
                    var repeated = isArea ? content : node.HasRegion ? RectF64.Union(result.Area, GetRegion(node, numbers, matrix, halvings)) : result.Area;
                    hasEndlessTile |= !isArea && !node.HasRegion;
                    Add(ref result, default, repeated.Width + 1, repeated.Height + 1);
                    result.AreaOfInput = nodes[inputs[0]].StepsFromTarget >= 0 ? null : result.Area;
                    (result.Bounds, hasArea) = (result.Bounds.IsEmpty ? default : s_endless, false);
                    break;
                case FilterNodeKind.Morphology or FilterNodeKind.Displacement:
                    var (moreX, moreY) = node.Kind == FilterNodeKind.Displacement ? GetReachOfMap(numbers[node.FirstNumber], matrix, halvings)
                        : GetRadius(node, numbers, matrix, halvings, isArea ? RoundOut(content).Size : new(MaxPlace, MaxPlace));
                    Add(ref result, new(moreX, moreY), moreX, moreY);
                    result.Bounds = nodes[inputs[^1]].Bounds; // The map only says where the colors come from
                    (result.Bounds, hasArea) = (result.Bounds.IsEmpty ? default : result.Bounds.Inflate(new InsetsF64(moreX, moreY)), false);
                    if (node.Kind == FilterNodeKind.Morphology && 2L * Math.Max(moreX, moreY) + 1 > MaxPixelsOfWindow)
                    {
                        (result.SizeWithEdges, result.Edges) = (result.Bounds.Size, new(moreX, moreY)); // The first passes of a large window have a color as far away
                    }
                    break;
                case FilterNodeKind.Light:
                    Add(ref result, new(1), 1, 1);
                    (result.Bounds, hasArea) = (s_endless, false);
                    break;
                case FilterNodeKind.Offset:
                    (x, y) = GetShift(node, numbers, matrix, halvings);
                    Add(ref result, GetWayBack(x, y), Math.Ceiling(Math.Abs(x)), Math.Ceiling(Math.Abs(y)));
                    (result.Bounds, hasArea) = (result.Bounds.IsEmpty ? default : result.Bounds.Offset(new(x, y)), false);
                    break;
                case FilterNodeKind.Picture:
                    result.Bounds = Scale(RectF64.Intersect(((PictureFilter)node.Step).Picture.GetBoundsInPixels(matrix), s_farthest), halvings);
                    result.Whole = result.Bounds;
                    break;
                case FilterNodeKind.Flood when FilterGraph.GetNumbers(node, numbers)[3] >= Paint.MinAlpha:
                case FilterNodeKind.Noise:
                case FilterNodeKind.ColorMatrix when new ColorMatrix(FilterGraph.GetNumbers(node, numbers)[..ColorMatrix.Length]).FillsEmpty:
                case FilterNodeKind.Curves when FilterGraph.FillsEmpty(node):
                    result.Bounds = s_endless;
                    break;
                case FilterNodeKind.Blend or FilterNodeKind.Arithmetic:
                    result.Bounds = FilterGraph.GetBounds(FilterGraph.GetExtent(node, numbers), nodes[inputs[0]].Bounds, nodes[inputs[1]].Bounds);
                    break;
                case FilterNodeKind.Crop or FilterNodeKind.ColorMatrix when !node.IsShared && nodes[inputs[0]].StepsFromTarget is >= 0 and < MaxStepsFromTarget and var steps:
                    result.StepsFromTarget = steps + 1;
                    break;
            }
            result.HasArea = hasArea;
            if (node.HasRegion)
            {
                result.Area = GetRegion(node, numbers, matrix, halvings);
                (result.Bounds, result.HasArea) = (RectF64.Intersect(result.Bounds, result.Area), true);
            }
            if (isArea)
            {
                result.Area = result.HasArea ? RectF64.Intersect(result.Area, content) : content;
                (result.Bounds, result.HasArea) = (RectF64.Intersect(result.Bounds, content), true);
            }
        }

        // The recorder makes the content cover all that can be seen of a result without an end.
        ref var last = ref nodes[^1];
        var shown = last.Bounds.IsFinite ? last.Bounds : isTurned ? content.Inflate(RoomOfTurn) : content;
        var all = new GraphReach { Width = last.Width, Height = last.Height };
        if (hasEndlessTile)
        {
            // No pixel of the result is farther away from one of the content than both are together.
            var both = RectF64.Union(content, shown);
            (all.Width, all.Height) = (Math.Max(all.Width, (long)Math.Ceiling(both.Width) + 1), Math.Max(all.Height, (long)Math.Ceiling(both.Height) + 1));
        }

        // From the result to the content. What is needed of a picture is near the visible pixels, or the area of a step that repeats it, which can be far away from them.
        var viewOfResult = new SizeF64(Math.Min(view.Width, shown.Width), Math.Min(view.Height, shown.Height));
        last.After = default;
        var isRead = false;
        for (var i = nodes.Length - 1; i >= 0; i--)
        {
            ref readonly var node = ref nodes[i];
            var (isNear, isFar) = (node.After.Left != double.NegativeInfinity, !node.Far.IsEmpty);
            if (i < origins.Length)
            {
                var first = isNear || !isFar ? visible.Inflate(isNear ? node.After : default) : node.Far;
                origins[i] = new((int)Math.Clamp(Math.Floor(first.Left), -MaxPlace, MaxPlace), (int)Math.Clamp(Math.Floor(first.Top), -MaxPlace, MaxPlace));
            }
            var isContent = IsContent(graph.Nodes[i].Kind, isArea);
            var needsAll = isContent && NeedsAll(graph, GetEffects(graph.Nodes[i], effects), isArea);
            if (isContent && (isNear || isFar)) // Often nobody reads the source beside a picture
            {
                var margin = isNear ? node.After : default;
                var near = isNear ? visible.Inflate(margin) : default;
                (all.HasFarContent, all.ContentMargin) = (all.HasFarContent || isFar, isRead ? Max(all.ContentMargin, margin) : margin);
                all.ContentPixels = RectF64.Union(all.ContentPixels, RectF64.Union(near, node.Far));
                all.ContentView = near.IsEmpty ? all.ContentView : MaxSize(all.ContentView, new(view.Width + margin.Size.Width, view.Height + margin.Size.Height));
                all.ContentView = isFar && !needsAll ? MaxSize(all.ContentView, GetNeeded(node, default, viewOfResult, RectF64.Intersect(visible, shown))) : all.ContentView;
                isRead = true;
            }
            if (!needsAll)
            {
                AddPicture(ref all.Size, node.Bounds.Size, GetNeeded(node, default, viewOfResult, RectF64.Intersect(visible, shown)));
            }
            AddPicture(ref all.Size, node.SizeWithEdges, GetNeeded(node, node.Edges, viewOfResult, RectF64.Intersect(visible, shown)));
            foreach (var input in graph.GetInputs(graph.Nodes[i]))
            {
                ref var before = ref nodes[input];
                if (node.AreaOfInput is { } area)
                {
                    before.Far = RectF64.Union(before.Far, area);
                    continue;
                }
                var after = node.After + node.Step;
                before.After = Max(before.After, after);
                before.Far = isFar ? RectF64.Union(before.Far, node.Far.Inflate(node.Step)) : before.Far;
            }
        }
        for (var i = 0; (isArea || graph.HasRegions) && i < nodes.Length; i++)
        {
            // A backdrop in the picture can see beyond the regions, so it has all pixels that are needed of any of them.
            if (IsContent(graph.Nodes[i].Kind, isArea) && NeedsAll(graph, GetEffects(graph.Nodes[i], effects), isArea) && (nodes[i].After.Left != double.NegativeInfinity || !nodes[i].Far.IsEmpty))
            {
                var needed = all.HasFarContent ? RectF64.Intersect(all.ContentPixels, nodes[i].Whole).Size : new(view.Width + all.ContentMargin.Size.Width, view.Height + all.ContentMargin.Size.Height);
                all.ContentView = MaxSize(all.ContentView, needed);
                AddPicture(ref all.Size, nodes[i].Whole.Size, needed);
            }
        }
        return all;

        // Whether it is drawn with the commands of a picture. What lies below a layer is there already.
        static bool IsContent(FilterNodeKind kind, bool isArea) => kind == FilterNodeKind.Picture || (kind == FilterNodeKind.Source && !isArea);

        static void AddPicture(ref SizeF64 size, SizeF64 picture, SizeF64 needed)
            => size = new(Math.Max(size.Width, Math.Min(picture.Width, needed.Width)), Math.Max(size.Height, Math.Min(picture.Height, needed.Height)));

        // How many pixels of a picture are needed at once, with some more around them. Only for both kinds together, it counts how far away they are from each other.
        static SizeF64 GetNeeded(in NodeReach node, InsetsF64 more, SizeF64 view, RectF64 visible)
        {
            var after = node.After + more;
            if (node.Far.IsEmpty)
            {
                return new(view.Width + after.Size.Width, view.Height + after.Size.Height); // Less than nothing if nobody reads it
            }
            var far = node.Far.Inflate(more);
            return after.Left == double.NegativeInfinity ? far.Size : RectF64.Union(far, visible.Inflate(after + new InsetsF64(ReachOfSpline))).Size;
        }

        static void Add(ref NodeReach result, InsetsF64 step, double farWidth, double farHeight)
        {
            (result.Width, result.Height) = (result.Width + (long)farWidth, result.Height + (long)farHeight);
            result.Step = step;
        }

        static SizeF64 MaxSize(SizeF64 first, SizeF64 second) => new(Math.Max(first.Width, second.Width), Math.Max(first.Height, second.Height));

        static InsetsF64 Max(InsetsF64 first, InsetsF64 second)
            => new(Math.Max(first.Left, second.Left), Math.Max(first.Top, second.Top), Math.Max(first.Right, second.Right), Math.Max(first.Bottom, second.Bottom));

        // A moved picture is as large as before. Its pixels are read at the other side of the way.
        static InsetsF64 GetWayBack(double x, double y) => new(Math.Ceiling(x), Math.Ceiling(y), Math.Ceiling(-x), Math.Ceiling(-y));
    }

    // The area of a backdrop with pixels that are 2^n times as large. A part of one counts.
    private static Rect32 GetArea(Rect32 area, int halvingsX, int halvingsY)
        => area.IsEmpty ? default : new(area.Left >> halvingsX, area.Top >> halvingsY, ((area.Right - 1) >> halvingsX) + 1, ((area.Bottom - 1) >> halvingsY) + 1);

    // The region of a step, in pixels of the filter.
    private static Rect32 GetRegion(in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, int halvings)
    {
        // The bounds of a line that is slanted are not empty
        var region = FilterGraph.GetRegion(node, numbers);
        return region.IsEmpty ? default : GetArea(GetAreaOfBackdrop(matrix.TransformBounds(region)), halvings, halvings);
    }

    // This must not depend on what is visible now, or a part of a frame would get other colors than the whole one.
    private int GetHalvings(FilterGraph graph, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, RectF64 content, PictureEffects effects, bool isArea, in FilterLimits limits, out GraphReach reach)
    {
        _origins.UnsafeSetCount(graph.Nodes.Length);
        RectF64 visible = limits.View.Pixels;
        visible = _isTurned ? _turnBack.TransformBounds(visible).Inflate(PixelsOfTurn) : visible;
        for (var halvings = 0; ; halvings++)
        {
            reach = GetReach(graph, numbers, matrix, content, effects, isArea, _isTurned, halvings, GetView(limits.View.Size, halvings), Scale(visible, halvings), _origins.AsSpan(), _blurQuality);
            if (halvings == MaxHalvings || HasRoom(reach.Size, limits))
            {
                return halvings;
            }
        }
    }

    // How many pixels of the finished steps a complete frame can read, with some halvings of the whole filter. If the matrix slants a lot, one pixel of the target
    // touches a long row of them.
    private SizeF64 GetView(Size32 view, int halvings)
    {
        var more = halvings == 0 ? 0 : 2 * ReachOfSpline;
        var size = new SizeF64(Math.ScaleB(view.Width, -halvings) + more, Math.ScaleB(view.Height, -halvings) + more);
        return !_isTurned ? size : new(
            Math.Abs(_turnBack.M11) * size.Width + Math.Abs(_turnBack.M21) * size.Height + 2 * PixelsOfTurn,
            Math.Abs(_turnBack.M12) * size.Width + Math.Abs(_turnBack.M22) * size.Height + 2 * PixelsOfTurn);
    }

    private static bool HasRoom(SizeF64 content, in FilterLimits limits)
    {
        // On each side, the content can cover a part of a pixel, and one more is the margin.
        const int sides = 4;
        var (width, height) = (content.Width + sides, content.Height + sides);
        return width * height <= Math.Min((double)limits.MaxPixels * TimesMaxPixels, limits.MaxPixelsOfOne) && Math.Max(width, height) <= limits.MaxLength - 2 * BlurPlan.Border;
    }

    private static RectF64 Scale(RectF64 rect, int halvings)
        => new(Math.ScaleB(rect.Left, -halvings), Math.ScaleB(rect.Top, -halvings), Math.ScaleB(rect.Right, -halvings), Math.ScaleB(rect.Bottom, -halvings));

    // The same way between pixels that are 2^n times as large.
    private static Matrix3x2F64 Scale(in Matrix3x2F64 matrix, int halvings)
        => new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, Math.ScaleB(matrix.M31, -halvings), Math.ScaleB(matrix.M32, -halvings));

    private static Rect32 RoundOut(RectF64 rect)
    {
        rect = RectF64.Intersect(rect, s_everywhere);
        return rect.IsEmpty ? default : rect.RoundOut();
    }

    // The blur of a step. A huge one has its limit in pixels of the target. So each halving makes it smaller, and at some point there is room for what it reads.
    private static BlurEllipse GetEllipse(in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, int halvings)
    {
        var ellipse = BlurEllipse.Create(FilterGraph.GetDeviations(node, numbers), matrix);
        return halvings == 0 ? ellipse : new(Math.ScaleB(ellipse.X, -halvings), Math.ScaleB(ellipse.Y, -halvings), ellipse.Correlation);
    }

    // How many pixels count beside a pixel for the smallest or the largest number. If the axes of the layer change places, so do these numbers. A layer that is slanted
    // has been made upright before, unless it shows what is below it. Nothing is beyond the area of a backdrop, so no window needs more pixels than its size.
    private static (int X, int Y) GetRadius(in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, int halvings, Size32 most)
    {
        var radius = FilterGraph.GetRadius(node, numbers);
        return (Get(radius.Width * matrix.M11, radius.Height * matrix.M21, most.Width), Get(radius.Width * matrix.M12, radius.Height * matrix.M22, most.Height));

        int Get(double x, double y, int most) => (int)Math.Min(Math.Floor(Math.ScaleB(double.Hypot(x, y), -halvings) + NearPixel), most);
    }

    // How many pixels a table of factors reads on each side: the most of both.
    private static Size32 GetReachOfKernel(ConvolutionFilter step)
        => new(Math.Max(step.Center.X, step.Columns - 1 - step.Center.X), Math.Max(step.Center.Y, step.Rows - 1 - step.Center.Y));

    // How far the numbers of a map can move a pixel, with one more for the place between two pixels.
    private static (int X, int Y) GetReachOfMap(double scale, in Matrix3x2F64 matrix, int halvings)
    {
        scale = Math.Abs(scale) / 2;
        return (Get(matrix.M11, matrix.M21), Get(matrix.M12, matrix.M22));

        int Get(double x, double y) => (int)Math.Min(Math.Ceiling(Math.ScaleB((Math.Abs(x) + Math.Abs(y)) * scale, -halvings)) + 1, MaxPlace);
    }

    // How far a step moves a picture, or the shadow of it. The limit is one in pixels of the target too.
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
    private FilterRead CreateRead(int pass, double x, double y)
    {
        ref readonly var step = ref _passes.UnsafeGetRefAt(pass).Step;
        return new(pass, Round(x, step.HalvingsX), Round(y, step.HalvingsY));

        static double Round(double shift, int halvings)
        {
            var bits = Math.Max(BitsOfPlace - halvings, 0);
            return Math.ScaleB(Math.Round(Math.ScaleB(shift, bits)), -bits);
        }
    }

    private bool CutsColors(BlendSpace space) => _isClipped && space.IsDisplayP3() == _isDisplayP3;

    private void AddPasses(FilterGraph graph, ReadOnlySpan<double> numbers, Value source, in Matrix3x2F64 matrix, BlendSpace blendSpace)
    {
        _isDisplayP3 = blendSpace.IsDisplayP3();
        var hasOtherGamut = false;
        _matrix = matrix * Matrix3x2F64.CreateScale(Math.ScaleB(1, -Halvings));
        foreach (ref readonly var node in graph.Nodes)
        {
            hasOtherGamut |= node.Space is { } space && space.IsDisplayP3() != _isDisplayP3;
            var value = AddStep(graph, node, numbers, source, matrix, blendSpace);
            if (node.HasRegion)
            {
                value = Cut(value, GetRegion(node, numbers, matrix, Halvings));
            }
            if (node.IsShared)
            {
                // Without a pass, a chain of steps that read the one before them twice would compute it 2^n times.
                value = value.Count > MaxSharedOperations || value.IsMixed ? Draw(value) : value;
                value.IsOwn = false;
            }
            _values.Add(value);
        }
        var last = Convert(_values[_values.Count - 1], blendSpace);
        if (_isClipped && hasOtherGamut && !last.Bounds.IsEmpty)
        {
            last = Add(last, new() { Kind = FilterOperation.CutColor });
        }
        ref readonly var operation = ref _operations.UnsafeGetRefAt(last.Operation);

        if (_isTurned)
        {
            Result = AddTurn(Draw(last));
            return;
        }

        // The target can read a picture that is halved.
        last = operation is { Kind: FilterOperation.Read, Read: { ShiftX: 0, ShiftY: 0 } } && !IsBelow(operation.Read.Pass) ? last : Draw(last);
        Result = GetRead(last).Pass;
    }

    private Value AddStep(FilterGraph graph, in FilterNode node, ReadOnlySpan<double> numbers, Value source, in Matrix3x2F64 matrix, BlendSpace blendSpace)
    {
        blendSpace = node.Space ?? blendSpace;
        Rect32 area;
        var inputs = graph.GetInputs(node);
        var value = inputs.IsEmpty ? default : _values[inputs[0]];
        switch (node.Kind)
        {
            case FilterNodeKind.Source:
                return source;
            case FilterNodeKind.ColorMatrix:
                var matrixOfColors = new ColorMatrix(FilterGraph.GetNumbers(node, numbers)[..ColorMatrix.Length]);
                return Add(Convert(value, blendSpace), new() { Kind = FilterOperation.Matrix, Matrix = matrixOfColors }, matrixOfColors.FillsEmpty);
            case FilterNodeKind.Curves:
                return Add(Convert(value, blendSpace), new() { Kind = FilterOperation.Curves, Node = _values.Count }, FilterGraph.FillsEmpty(node), OperationsOfCurves);
            case FilterNodeKind.Blur:
                return AddBlur(value, node.Edges, GetEllipse(node, numbers, matrix, Halvings), blendSpace, node.HasRegion, node.Quality.IsFast(_blurQuality));
            case FilterNodeKind.DropShadow:
                return AddShadow(value, node, numbers, matrix, blendSpace);
            case FilterNodeKind.Offset:
                var (x, y) = GetShift(node, numbers, matrix, Halvings);
                return Move(value, x, y);
            case FilterNodeKind.Flood:
                var color = FilterGraph.GetNumbers(node, numbers);
                return AddFlood(GetValues(color, blendSpace), blendSpace);
            case FilterNodeKind.Merge:
                value = inputs.IsEmpty ? AddFlood(default, blendSpace) : Convert(value, blendSpace);
                for (var i = 1; i < inputs.Length; i++)
                {
                    value = Mix(value, Convert(_values[inputs[i]], blendSpace), new() { Kind = FilterOperation.Over }, FilterExtent.Any);
                }
                return inputs.Length == 1 ? value : WithoutArea(value);
            case FilterNodeKind.Blend:
                var mode = ((BlendFilter)node.Step).Mode;
                var (below, above) = (Convert(value, blendSpace), Convert(_values[inputs[1]], blendSpace));
                return WithoutArea(mode switch
                {
                    BlendMode.Clear => AddFlood(default, blendSpace),
                    BlendMode.Source => above,
                    BlendMode.Destination => below,
                    BlendMode.DestinationOver => Mix(above, below, new() { Kind = FilterOperation.Over }, FilterExtent.Any),
                    > BlendMode.DestinationOver and <= BlendMode.Luminosity => Mix(below, above, new() { Kind = FilterOperation.Blend, Color = new((int)mode, 0, 0, 0) }, FilterGraph.GetExtent(mode)),
                    _ => Mix(below, above, new() { Kind = FilterOperation.Over }, FilterExtent.Any),
                });
            case FilterNodeKind.Arithmetic:
                var factors = FilterGraph.GetNumbers(node, numbers);
                var limited = Vector4.Clamp(new((float)factors[0], (float)factors[1], (float)factors[2], (float)factors[3]), new(-MaxFactor), new(MaxFactor));
                return WithoutArea(Mix(Convert(value, blendSpace), Convert(_values[inputs[1]], blendSpace), new() { Kind = FilterOperation.Arithmetic, Color = limited }, FilterGraph.GetExtent(node, numbers)));
            case FilterNodeKind.Morphology:
                var (radiusX, radiusY) = GetRadius(node, numbers, matrix, Halvings, _isBackdrop ? _area.Size : new(MaxPlace, MaxPlace));
                var kind = ((MorphologyFilter)node.Step).IsDilation ? FilterOperation.Largest : FilterOperation.Smallest;
                value = radiusX == 0 && radiusY == 0 ? value : Convert(value, blendSpace);
                return WithoutArea(AddWindow(AddWindow(value, kind, radiusX, isColumn: false), kind, radiusY, isColumn: true));
            case FilterNodeKind.Convolution:
                return AddKernel(value, node, blendSpace);
            case FilterNodeKind.Tile:
                return !value.HasArea || value.Bounds.IsEmpty ? WithoutArea(value) : WithoutArea(DrawInPass(value, ImageTile.Repeat, value.TileArea));
            case FilterNodeKind.Displacement:
                return AddDisplacement(_values[inputs[1]], value, node, numbers, blendSpace);
            case FilterNodeKind.Noise:
                return AddNeighbors(new() { Kind = FilterOperation.Noise, Node = _values.Count, Read = FilterRead.None, Extent = FilterExtent.Everywhere }, FilterRead.None, blendSpace);
            case FilterNodeKind.Picture:
                return AddPicture(((PictureFilter)node.Step).Picture, source.Space);
            case FilterNodeKind.Light:
                // Only the alpha counts, and it is the same number for linear light and for sRGB.
                area = value.HasArea ? value.TileArea : s_everywhere;
                value = Draw(value);
                var light = node.Step is SpecularLightFilter specular ? specular.Color : ((DiffuseLightFilter)node.Step).Color;
                return AddNeighbors(
                    new()
                    {
                        Kind = FilterOperation.Light, Node = _values.Count, Read = GetRead(value), Reach = new(-1, -1, 1, 1), Area = area, Extent = FilterExtent.Everywhere,
                        Color = CellFrame.GetValues(light.WithAlpha(1), blendSpace, CutsColors(blendSpace)),
                    }, FilterRead.None, blendSpace);
            default:
                return value; // Its region cuts it
        }
    }

    // Whether a pass is a part of the target, or the same with larger pixels. Beyond its pixels, the ones at the edge are repeated. So a step that has nothing
    // beside the area cannot read it, and the target cannot show it: nobody can draw there while it is read.
    private bool IsBelow(int pass) => pass <= _lastBelow;

    // Only a step with a single input has the area of this one. In a backdrop, all have its area.
    private Value WithoutArea(Value value) => value with { HasArea = _isBackdrop, TileArea = _isBackdrop ? _area : default };

    // The color of a shadow or of a flood, multiplied by its alpha.
    private Vector4 GetValues(ReadOnlySpan<double> color, BlendSpace blendSpace)
    {
        var values = new Vector4((float)color[0], (float)color[1], (float)color[2], (float)Math.Min(color[3], 1));
        return values.W >= Paint.MinAlpha ? CellFrame.GetValues(Color.FromLinear(values), blendSpace, CutsColors(blendSpace)) : default;
    }

    // The alpha is the same number for linear light and for sRGB. So the picture is blurred as it is, and what is above the shadow needs no pass of its own.
    private Value AddShadow(Value value, in FilterNode node, ReadOnlySpan<double> numbers, in Matrix3x2F64 matrix, BlendSpace blendSpace)
    {
        var color = GetValues(FilterGraph.GetNumbers(node, numbers)[4..], blendSpace);
        if (color.W == 0)
        {
            return WithoutArea(Convert(value, blendSpace));
        }
        value = DrawMoved(value);
        var (read, (x, y)) = (GetRead(value), GetShift(node, numbers, matrix, Halvings));
        var blurred = AddBlur(read.Pass, GetEllipse(node, numbers, matrix, Halvings), node.Quality.IsFast(_blurQuality));
        var shadow = AddRead(CreateRead(blurred, x + read.ShiftX, y + read.ShiftY), blendSpace);
        return WithoutArea(Mix(Add(shadow, new() { Kind = FilterOperation.Tint, Color = color }), Convert(value, blendSpace), new() { Kind = FilterOperation.Over }, FilterExtent.Any));
    }

    // The largest or the smallest numbers of all pixels in a window. The first pass has them for a few pixels beside each other, the next one for as many of these
    // windows, and so on. The windows of the last pass can overlap.
    private Value AddWindow(Value value, FilterOperation kind, int radius, bool isColumn)
    {
        if (radius == 0 || value.Bounds.IsEmpty)
        {
            return value;
        }
        var (length, size) = (2L * radius + 1, 1L);
        value = Draw(value);
        for (; size * MaxPixelsOfWindow < length; size *= MaxPixelsOfWindow)
        {
            // Its pixels beside the area of a backdrop have a color of the area too, and the last pass reads them.
            var next = Add(0, (MaxPixelsOfWindow - 1) * size);
            value = Draw(next with { Bounds = GetReached(_passes[next.First.Pass].Area, _operations[next.Operation]) });
        }
        return Add(-radius, length - size - radius);

        Value Add(long first, long last)
        {
            var reach = isColumn ? new Rect32(0, (int)first, 0, (int)last) : new Rect32((int)first, 0, (int)last, 0);
            return AddNeighbors(new() { Kind = kind, Read = GetRead(value), Reach = reach, Color = new(first, last, size, isColumn ? 1 : 0) }, FilterRead.None, value.Space);
        }
    }

    private Value AddKernel(Value value, in FilterNode node, BlendSpace blendSpace)
    {
        var step = (ConvolutionFilter)node.Step;
        var (hasEdges, area, fillsEmpty) = (node.Edges != ImageTile.None && value.HasArea, value.TileArea, FilterGraph.FillsEmpty(step));
        if (value.Bounds.IsEmpty && !fillsEmpty)
        {
            return hasEdges ? Cut(value, area) : WithoutArea(value);
        }
        value = Convert(value, blendSpace);
        value = hasEdges && !value.Bounds.IsEmpty ? DrawInPass(value, node.Edges, area) : Draw(value);
        var center = step.Center;
        var result = AddNeighbors(
            new()
            {
                Kind = FilterOperation.Kernel, Node = _values.Count, Read = GetRead(value), Extent = fillsEmpty ? FilterExtent.Everywhere : FilterExtent.None,
                Reach = new(-center.X, -center.Y, step.Columns - 1 - center.X, step.Rows - 1 - center.Y),
            }, FilterRead.None, blendSpace) with { Reads = step.Columns * step.Rows };
        if (!hasEdges)
        {
            return result;
        }
        result = node.HasRegion ? result : Cut(result, area);
        return result with { TileArea = area, HasArea = true };
    }

    private Value AddDisplacement(Value value, Value map, in FilterNode node, ReadOnlySpan<double> numbers, BlendSpace blendSpace)
    {
        var scale = numbers[node.FirstNumber];
        if (scale == 0 || value.Bounds.IsEmpty)
        {
            return WithoutArea(value);
        }
        value = Draw(value);
        map = Draw(Convert(map, blendSpace));
        var (x, y) = GetReachOfMap(scale, _matrix, halvings: 0);

        // The map is an operation too, so that its pixels are there.
        return AddNeighbors(
            new()
            {
                Kind = FilterOperation.Displace, Node = _values.Count, Read = GetRead(value), Reach = new(-x, -y, x, y), First = map.Operation,
                Color = new(GetFactor(_matrix.M11 * scale), GetFactor(_matrix.M12 * scale), GetFactor(_matrix.M21 * scale), GetFactor(_matrix.M22 * scale)),
            }, GetRead(map), value.Space);
    }

    // Adds an operation that reads neighbors, or needs the shader of these.
    private Value AddNeighbors(Operation operation, FilterRead second, BlendSpace blendSpace)
    {
        (operation.First, operation.Second) = (operation.Kind == FilterOperation.Displace ? operation.First : -1, -1);
        _operations.Add(operation);
        var bounds = operation.Extent == FilterExtent.Everywhere ? s_everywhere : GetReached(_passes[operation.Read.Pass].Area, operation);
        return new()
        {
            Operation = _operations.Count - 1, Count = OperationsOfNeighbors, Space = blendSpace, HasNeighbors = true, First = operation.Read, Second = second == operation.Read ? FilterRead.None : second,
            Bounds = _isBackdrop ? Rect32.Intersect(bounds, _area) : bounds, HasArea = _isBackdrop, TileArea = _isBackdrop ? _area : default,
        };
    }

    // The pixels that get a color from some others with neighbors. The smallest numbers need all of them.
    private static Rect32 GetReached(Rect32 pixels, in Operation operation)
    {
        var reach = operation.Reach;
        return pixels.IsEmpty ? default
            : operation.Kind == FilterOperation.Smallest ? Limit((long)pixels.Left - reach.Left, (long)pixels.Top - reach.Top, (long)pixels.Right - reach.Right, (long)pixels.Bottom - reach.Bottom)
            : Limit((long)pixels.Left - reach.Right, (long)pixels.Top - reach.Bottom, (long)pixels.Right - reach.Left, (long)pixels.Bottom - reach.Top);
    }

    private Value AddBlur(Value value, ImageTile edges, in BlurEllipse ellipse, BlendSpace blendSpace, bool hasRegion, bool isFast)
    {
        var (hasEdges, area) = (edges != ImageTile.None && value.HasArea, value.TileArea);
        if (value.Bounds.IsEmpty || (BlurFormula.GetReach(ellipse, isFast) == Size32.Zero && !(hasEdges && hasRegion)))
        {
            return hasEdges ? Cut(value, area) : WithoutArea(value);
        }
        value = Convert(value, blendSpace);
        value = hasEdges ? DrawInPass(value, edges, area) : DrawMoved(value);
        var read = GetRead(value);
        var blurred = AddBlur(read.Pass, ellipse, isFast);
        if (_isBackdrop)
        {
            ref var pass = ref _passes.UnsafeGetRefAt(blurred);
            pass.Area = Rect32.Intersect(pass.Area, GetAreaOfPass(pass.Step.HalvingsX, pass.Step.HalvingsY));
        }
        var result = AddRead(CreateRead(blurred, read.ShiftX, read.ShiftY), blendSpace);
        result.IsOwn = blurred != read.Pass || value.IsOwn;
        if (!hasEdges)
        {
            return result;
        }
        result = hasRegion ? result : Cut(result, area); // What it would show beside the area has no end
        return result with { TileArea = area, HasArea = true };
    }

    // Where a result in a backdrop can have a color. One that is halved still needs the pixels at both sides of the edge, because the spline reads them. What reads
    // it ends there.
    private Rect32 GetAreaOfPass(int halvingsX, int halvingsY)
        => Inflate(GetArea(_area, halvingsX, halvingsY), new(halvingsX > 0 ? PixelsOfSpline : 0, halvingsY > 0 ? PixelsOfSpline : 0));

    // The passes of a blur. Returns the last one, or the one before it if there is nothing to do.
    private int AddBlur(int pass, in BlurEllipse ellipse, bool isFast)
    {
        var (halvingsX, halvingsY) = BlurFormula.GetHalvings(ellipse, isFast);
        var last = Math.Max(halvingsX, halvingsY);
        for (var i = 1; i <= last; i++)
        {
            Add(FilterStepKind.Halve, i, default);
        }
        var (rows, columns) = BlurFormula.GetPasses(ellipse, halvingsX, halvingsY, first: 0, isFast);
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
                Step = new() { Kind = kind, HalvingsX = Math.Min(copy, halvingsX), HalvingsY = Math.Min(copy, halvingsY), IsFast = isFast, Blur = blur },
                First = new(pass, 0, 0),
            }, s_everywhere);
        }
    }

    // Adds a pass without a program. It ends at the limit, and where nothing that it reads can give it a color.
    private int AddPass(FilterPass pass, Rect32 limit)
    {
        if (_passes.Count == 0)
        {
            (pass.First, pass.Area) = (FilterRead.None, limit);
        }
        else
        {
            pass.Area = Rect32.Intersect(limit, GetReached(pass, pass.First, _passes[pass.First.Pass].Area));
        }
        (pass.Second, pass.Operation, pass.Tile) = (FilterRead.None, -1, ImageTile.None);
        _passes.AddByRef(pass);
        return _passes.Count - 1;
    }

    // Gives the pixels of a value a pass, unless there is one that has them.
    private Value Draw(Value value)
    {
        ref readonly var operation = ref _operations.UnsafeGetRefAt(value.Operation);
        return operation is { Kind: FilterOperation.Read, Read: { ShiftX: 0, ShiftY: 0 } } && IsPicture(operation.Read.Pass) ? value : DrawInPass(value, ImageTile.None, default);
    }

    // The same, but the pass can be moved. What follows then has to move its result.
    private Value DrawMoved(Value value)
    {
        ref readonly var operation = ref _operations.UnsafeGetRefAt(value.Operation);
        return !_isBackdrop && operation.Kind == FilterOperation.Read && IsPicture(operation.Read.Pass) ? value : Draw(value);
    }

    // Whether a pass has the pixels of the filter.
    private bool IsPicture(int pass) => _passes[pass].Step is { HalvingsX: 0, HalvingsY: 0 } && !IsBelow(pass);

    // The same with a new pass, which can also have what is beside an area.
    private Value DrawInPass(Value value, ImageTile tile, Rect32 area)
    {
        var pass = new FilterPass
        {
            Step = new() { Kind = FilterStepKind.Points }, First = value.First, Second = value.Second, Operation = value.Operation, HasNeighbors = value.HasNeighbors, Reads = value.Reads, Tile = tile, TileArea = area,
            Area = tile == ImageTile.None || value.Bounds.IsEmpty ? value.Bounds : s_everywhere,
        };
        _passes.AddByRef(pass);
        return AddRead(new(_passes.Count - 1, 0, 0), value.Space) with { HasArea = value.HasArea, TileArea = value.TileArea };
    }

    // The last pass, for steps that were upright. The value has a picture.
    private int AddTurn(Value value)
    {
        _passes.Add(new()
        {
            Step = new() { Kind = FilterStepKind.Points }, First = value.First, Second = FilterRead.None, Operation = value.Operation, Tile = ImageTile.None, IsTurned = true,
            Area = GetTurned(value.Bounds, _turn),
        });
        return _passes.Count - 1;
    }

    // The pixels that some others get a color from, or that they read. Each place is between four pixels.
    private static Rect32 GetTurned(Rect32 pixels, in Matrix3x2F64 matrix) => pixels.IsEmpty ? default : RoundOut(matrix.TransformBounds(pixels).Inflate(1));

    // The picture of a value that Draw or DrawMoved has returned.
    private FilterRead GetRead(Value value) => _operations[value.Operation].Read;

    private Value AddRead(FilterRead read, BlendSpace blendSpace)
    {
        ref readonly var pass = ref _passes.UnsafeGetRefAt(read.Pass);
        _operations.Add(new() { Kind = FilterOperation.Read, Read = read, First = -1, Second = -1 });
        var bounds = GetReached(pass.Area, read, pass.Step.HalvingsX, pass.Step.HalvingsY);
        return new()
        {
            Operation = _operations.Count - 1, Count = 1, Space = blendSpace, IsOwn = true, First = read, Second = FilterRead.None,
            Bounds = _isBackdrop ? Rect32.Intersect(bounds, _area) : bounds, HasArea = _isBackdrop, TileArea = _isBackdrop ? _area : default,
        };
    }

    // A picture has the numbers of the frame, as the content. A backdrop in it can see all of it, so no step cuts it, and one more pixel says that nothing is there.
    // In a backdrop, it ends at the area before a step reads its neighbors.
    private Value AddPicture(Picture picture, BlendSpace blendSpace)
    {
        var (area, hasBackdrop) = (RoundOut(picture.GetBoundsInPixels(_matrix)), (picture.Effects & PictureEffects.HasBackdrop) != 0);
        if (picture.Depth == 0 || area.IsEmpty)
        {
            return AddFlood(default, blendSpace);
        }
        area = hasBackdrop ? Inflate(area, new(1, 1)) : area;
        _passes.Add(new()
        {
            Step = new() { Kind = FilterStepKind.Picture }, Node = _values.Count, First = FilterRead.None, Second = FilterRead.None, Operation = -1, Tile = ImageTile.None, Area = area,
        });
        var value = AddRead(new(_passes.Count - 1, 0, 0), blendSpace) with { IsOwn = !hasBackdrop, Bounds = area };
        return _isBackdrop ? Cut(value, _area) : value;
    }

    // One color everywhere, or nothing with an alpha of 0.
    private Value AddFlood(Vector4 color, BlendSpace blendSpace)
    {
        _operations.Add(new() { Kind = FilterOperation.Flood, Color = color, First = -1, Second = -1 });
        return new()
        {
            Operation = _operations.Count - 1, Count = 1, Space = blendSpace, First = FilterRead.None, Second = FilterRead.None,
            Bounds = color.W == 0 ? default : _isBackdrop ? _area : s_everywhere, HasArea = _isBackdrop, TileArea = _isBackdrop ? _area : default,
        };
    }

    // Changes the color of each pixel.
    private Value Add(Value value, Operation operation, bool fillsEmpty = false, int count = 1)
    {
        value = value.Count + count <= MaxOperations ? value : Draw(value);
        (operation.First, operation.Second, operation.Extent) = (value.Operation, -1, fillsEmpty ? FilterExtent.Everywhere : FilterExtent.None);
        _operations.Add(operation);
        return value with { Operation = _operations.Count - 1, Count = value.Count + count, IsOwn = false, Bounds = fillsEmpty ? _isBackdrop ? _area : s_everywhere : value.Bounds };
    }

    // Mixes two values. There is only one color beside the one that is computed, so the upper one is a picture if two are mixed for it too.
    private Value Mix(Value below, Value above, Operation operation, FilterExtent extent)
    {
        above = above.IsMixed || above.Count + 2 > MaxOperations ? Draw(above) : above;
        below = below.Count + above.Count + 1 > MaxOperations ? Draw(below) : below;
        if (GetPictures(below, above).Count > 2)
        {
            below = below.Second.Pass >= 0 ? Draw(below) : below;
            above = GetPictures(below, above).Count > 2 ? Draw(above) : above;
        }
        var (first, second, _) = GetPictures(below, above);
        (operation.First, operation.Second, operation.Extent) = (below.Operation, above.Operation, extent);
        _operations.Add(operation);
        return new()
        {
            Operation = _operations.Count - 1, Count = below.Count + above.Count + 1, Space = below.Space, IsMixed = true, HasNeighbors = below.HasNeighbors || above.HasNeighbors, Reads = below.Reads + above.Reads,
            First = first, Second = second,
            Bounds = GetExtent(extent, below.Bounds, above.Bounds, _isBackdrop ? _area : s_everywhere), HasArea = _isBackdrop, TileArea = _isBackdrop ? _area : default,
        };

        static (FilterRead First, FilterRead Second, int Count) GetPictures(in Value below, in Value above)
        {
            var (first, second, count) = (FilterRead.None, FilterRead.None, 0);
            foreach (var read in (ReadOnlySpan<FilterRead>)[below.First, below.Second, above.First, above.Second])
            {
                if (read.Pass >= 0 && read != first && read != second)
                {
                    (first, second) = count == 0 ? (read, second) : (first, read);
                    count++;
                }
            }
            return (first, second, count);
        }
    }

    // Leaves nothing beside a rectangle.
    private Value Cut(Value value, Rect32 region)
    {
        value.TileArea = _isBackdrop ? Rect32.Intersect(region, _area) : region;
        value.HasArea = !value.TileArea.IsEmpty;
        var bounds = Rect32.Intersect(value.Bounds, region);
        if (bounds == value.Bounds)
        {
            return value;
        }
        if (bounds.IsEmpty)
        {
            return AddFlood(default, value.Space) with { TileArea = value.TileArea, HasArea = value.HasArea };
        }
        ref readonly var operation = ref _operations.UnsafeGetRefAt(value.Operation);
        if (value.IsOwn && operation is { Kind: FilterOperation.Read, Read: { ShiftX: 0, ShiftY: 0 } } && IsPicture(operation.Read.Pass))
        {
            ref var pass = ref _passes.UnsafeGetRefAt(operation.Read.Pass);
            pass.Area = Rect32.Intersect(pass.Area, region);
            return value with { Bounds = bounds };
        }
        return Add(value, new() { Kind = FilterOperation.Cut, Area = region }) with { Bounds = bounds };
    }

    // Moves a value. With whole pixels, it needs no pass for that: what it reads moves, and what cuts it.
    private Value Move(Value value, double x, double y)
    {
        const double placesPerPixel = 1 << BitsOfPlace;
        (x, y) = (Math.Round(x * placesPerPixel) / placesPerPixel, Math.Round(y * placesPerPixel) / placesPerPixel);
        ref readonly var last = ref _operations.UnsafeGetRefAt(value.Operation);
        if ((x == 0 && y == 0) || value.Bounds.IsEmpty || (last.Kind == FilterOperation.Flood && !_isBackdrop))
        {
            return WithoutArea(value); // One color without an end stays where it is
        }
        if (last.Kind != FilterOperation.Read && !_isBackdrop && !value.HasNeighbors && x == Math.Floor(x) && y == Math.Floor(y))
        {
            var bounds = value.Bounds.IsEmpty || value.Bounds == s_everywhere ? value.Bounds
                : Limit(value.Bounds.Left + (long)x, value.Bounds.Top + (long)y, value.Bounds.Right + (long)x, value.Bounds.Bottom + (long)y);
            return value with
            {
                Operation = MoveOperation(value.Operation, x, y), First = MoveRead(value.First, x, y), Second = MoveRead(value.Second, x, y), Bounds = bounds, HasArea = false,
            };
        }

        // What moves in a backdrop has ended at its area before.
        value = _isBackdrop || last.Kind != FilterOperation.Read ? Draw(value) : value;
        return AddRead(MoveRead(GetRead(value), x, y), value.Space) with { IsOwn = value.IsOwn };
    }

    private FilterRead MoveRead(FilterRead read, double x, double y) => read.Pass < 0 ? read : CreateRead(read.Pass, read.ShiftX + x, read.ShiftY + y);

    // Copies the operations of a value: others can have it too. There are at most MaxOperations.
    private int MoveOperation(int index, double x, double y)
    {
        var operation = _operations[index];
        operation.First = operation.First < 0 ? -1 : MoveOperation(operation.First, x, y);
        operation.Second = operation.Second < 0 ? -1 : MoveOperation(operation.Second, x, y);
        operation.Read = operation.Kind == FilterOperation.Read ? MoveRead(operation.Read, x, y) : operation.Read;
        operation.Area = operation.Kind != FilterOperation.Cut ? operation.Area
            : Limit(operation.Area.Left + (long)x, operation.Area.Top + (long)y, operation.Area.Right + (long)x, operation.Area.Bottom + (long)y);
        _operations.Add(operation);
        return _operations.Count - 1;
    }

    private Value Convert(Value value, BlendSpace blendSpace)
    {
        if (value.Space == blendSpace)
        {
            return value;
        }
        if (value.Space.IsEncoded())
        {
            value = Add(value, new() { Kind = value.Space.IsDisplayP3() ? FilterOperation.DecodeDisplayP3 : FilterOperation.Decode }) with { Space = BlendSpace.Linear };
        }
        if (blendSpace.IsEncoded())
        {
            value = Add(value, new() { Kind = blendSpace.IsDisplayP3() ? FilterOperation.EncodeDisplayP3 : FilterOperation.Encode }) with { Space = blendSpace };
        }
        return value;
    }

    private static Rect32 GetExtent(FilterExtent extent, Rect32 below, Rect32 above, Rect32 everywhere) => extent switch
    {
        FilterExtent.None => default,
        FilterExtent.Above => above,
        FilterExtent.Below => below,
        FilterExtent.Any => Rect32.Union(below, above), // If one of them is far away, nothing is between both. TrySetPixels knows this
        FilterExtent.Both => Rect32.Intersect(below, above),
        _ => everywhere,
    };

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
            var needed = Rect32.Intersect(pass.Needed, pass.Area);
            if (needed.IsEmpty || pass.Step.Kind == FilterStepKind.Picture)
            {
                continue;
            }
            if (pass.Step.Kind == FilterStepKind.Points)
            {
                AddNeededOfOperation(pass, pass.Operation, GetPixelsOfProgram(pass, needed), i);
            }
            else
            {
                AddNeeded(pass, needed, pass.First, i);
            }
        }
    }

    // The pixels for which the program of a pass runs.
    private static Rect32 GetPixelsOfProgram(in FilterPass pass, Rect32 pixels) => pass.Tile == ImageTile.None || pixels.IsEmpty ? pixels : FilterTiles.GetPixels(pixels, pass.TileArea, pass.Tile);

    // A picture has to be there as long as an operation reads it, also if a cut leaves nothing of it.
    private void AddNeededOfOperation(in FilterPass reader, int operation, Rect32 pixels, int index)
    {
        while (operation >= 0)
        {
            ref readonly var item = ref _operations.UnsafeGetRefAt(operation);
            if (item.HasPicture)
            {
                var reach = item.Reach;
                var needed = pixels.IsEmpty ? default : Limit((long)pixels.Left + reach.Left, (long)pixels.Top + reach.Top, (long)pixels.Right + reach.Right, (long)pixels.Bottom + reach.Bottom);
                AddNeeded(reader, needed, item.Read, index);
            }
            pixels = item.Kind == FilterOperation.Cut ? Rect32.Intersect(pixels, item.Area) : pixels;
            AddNeededOfOperation(reader, item.Second, pixels, index);
            operation = item.First;
        }
    }

    private void AddNeeded(in FilterPass reader, Rect32 pixels, FilterRead read, int index)
    {
        ref var pass = ref _passes.UnsafeGetRefAt(read.Pass);
        pass.LastReader = Math.Max(pass.LastReader, index);
        if (pixels.IsEmpty)
        {
            return;
        }
        switch (reader.Step.Kind)
        {
            case FilterStepKind.Halve:
                var (isHalvedX, isHalvedY) = (reader.Step.HalvingsX > pass.Step.HalvingsX, reader.Step.HalvingsY > pass.Step.HalvingsY);
                var pad = reader.Step.IsFast ? 0 : 1;
                pixels = Limit(isHalvedX ? 2L * pixels.Left - pad : pixels.Left, isHalvedY ? 2L * pixels.Top - pad : pixels.Top,
                    isHalvedX ? 2L * pixels.Right + pad : pixels.Right, isHalvedY ? 2L * pixels.Bottom + pad : pixels.Bottom);
                break;
            case FilterStepKind.BlurRows or FilterStepKind.BlurColumns:
                pixels = Inflate(pixels, reader.Step.Reach);
                break;
            case FilterStepKind.Points:
                pixels = reader.IsTurned ? Rect32.Intersect(GetTurned(pixels, _turnBack), _end) : GetNeeded(pixels, read, pass.Step.HalvingsX, pass.Step.HalvingsY);
                break;
        }
        pass.Needed = Rect32.Union(pass.Needed, pixels);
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

    // The same for some pixels of a picture that a pass reads.
    private Rect32 GetReached(in FilterPass pass, FilterRead read, Rect32 pixels)
    {
        ref readonly var step = ref _passes.UnsafeGetRefAt(read.Pass).Step;
        return pixels.IsEmpty ? default : pass.Step.Kind switch
        {
            _ when IsBelow(read.Pass) => s_everywhere, // The pixels at the edge go on beyond it
            FilterStepKind.Halve => BlurPlan.Halve(pixels, pass.Step.HalvingsX > step.HalvingsX, pass.Step.HalvingsY > step.HalvingsY, pass.Step.IsFast),
            FilterStepKind.Points => pass.IsTurned ? GetTurned(pixels, _turn) : GetReached(pixels, read, step.HalvingsX, step.HalvingsY),
            _ => Inflate(pixels, pass.Step.Reach),
        };
    }

    private static Rect32 Inflate(Rect32 pixels, Size32 reach)
        => pixels.IsEmpty ? default : Limit((long)pixels.Left - reach.Width, (long)pixels.Top - reach.Height, (long)pixels.Right + reach.Width, (long)pixels.Bottom + reach.Height);

    private static Size32 MaxSize(Size32 first, Size32 second) => new(Math.Max(first.Width, second.Width), Math.Max(first.Height, second.Height));

    private static Rect32 Limit(long left, long top, long right, long bottom)
        => new((int)Math.Clamp(left, -MaxPlace, MaxPlace), (int)Math.Clamp(top, -MaxPlace, MaxPlace), (int)Math.Clamp(right, -MaxPlace, MaxPlace), (int)Math.Clamp(bottom, -MaxPlace, MaxPlace));

    // The pixels of a picture that some pixels read, if the ones at its edge go on beyond it. There is always one.
    private static Rect32 GetNearest(Rect32 pixels, Rect32 picture)
    {
        if (pixels.IsEmpty || picture.IsEmpty)
        {
            return default;
        }
        var (left, top) = (Math.Clamp(pixels.Left, picture.Left, picture.Right - 1), Math.Clamp(pixels.Top, picture.Top, picture.Bottom - 1));
        return new(left, top, Math.Clamp(pixels.Right, left + 1, picture.Right), Math.Clamp(pixels.Bottom, top + 1, picture.Bottom));
    }

    // From the content on: outside of what a pass can give a color, nothing needs to be drawn.
    private bool TrySetPixels(FilterGraph graph, ReadOnlySpan<double> numbers)
    {
        var passes = Passes;
        var content = _content;
        for (var i = 0; i < passes.Length; i++)
        {
            ref var pass = ref passes[i];
            var pixels = Rect32.Intersect(pass.Needed, pass.Area);
            switch (pass.Step.Kind)
            {
                case FilterStepKind.Content or FilterStepKind.Halve when IsBelow(i):
                    // All larger pixels are the same from the second one beyond the target on, however far away the area ends.
                    pixels = GetNearest(pixels, i == 0 || content.IsEmpty ? content.RoundOut() : Rect32.Intersect(Inflate(GetArea(content.RoundOut(), i, i), new(2, 2)), pass.Area));
                    break;
                case FilterStepKind.Content:
                    var visible = RectF64.Intersect(content, pixels);
                    pixels = visible.IsEmpty ? default : _hasMargin ? Rect32.Intersect(visible.RoundOut().Inflate(1), pixels) : visible.RoundOut();
                    break;
                case FilterStepKind.Picture:
                    break; // All that others need of it, or nothing if it is left out
                case FilterStepKind.Points:
                    var colored = GetPixelsWithColor(pass, pass.Operation, GetPixelsOfProgram(pass, pixels));
                    pixels = pass.Tile == ImageTile.None || colored.IsEmpty ? colored : pixels;
                    break;
                default:
                    pixels = Rect32.Intersect(pixels, GetReached(pass, pass.First, passes[pass.First.Pass].Step.Pixels));
                    break;
            }

            // Nobody reads what is beyond the needed pixels, so they have no border, for which a target as large as a texture can be has no room. With one, the
            // last pixels beside such a target are missing. Around what is below a layer, there is no border either.
            pass.Step.RepeatsEdge = pixels == pass.Needed || IsBelow(i);
            var length = _maxLength - (pass.Step.RepeatsEdge ? 0 : 2 * BlurPlan.Border);
            pass.Step.Pixels = pixels.IsEmpty ? default : Rect32.Intersect(pixels, Rect32.FromSize(pixels.Left, pixels.Top, length, length));
            if (pass.Step.Kind == FilterStepKind.Points && !pass.Step.Pixels.IsEmpty)
            {
                pass.FirstItem = _program.Count;
                var place = GetPixelsOfProgram(pass, pass.Step.Pixels);
                if (pass.Tile != ImageTile.None)
                {
                    pass.WayOfTile = FilterTiles.GetWayTo(pass.Step.Pixels, pass.TileArea, pass.Tile);
                    var near = FilterTiles.GetNearArea(pass.Step.Pixels, pass.TileArea.Offset(pass.WayOfTile), pass.Tile);
                    AddRectangle(pass, FilterOperation.Clamp + (int)pass.Tile, near.Offset(new(-pass.WayOfTile.Width, -pass.WayOfTile.Height)));
                }
                if (pass.IsTurned)
                {
                    _program.Add(new(new((float)_turnBack.M11, (float)_turnBack.M12, (float)_turnBack.M21, (float)_turnBack.M22), (float)FilterOperation.Turn));
                    _program.Add(new(new((float)_turnBack.M31, (float)_turnBack.M32, 0, 0), (float)FilterOperation.Turn));
                }
                WriteOperation(graph, numbers, pass, pass.Operation, place);
                pass.ItemCount = _program.Count - pass.FirstItem;
            }
        }
        return !passes[Result].Step.Pixels.IsEmpty;
    }

    /// <summary>Gets the step of a pass, with the halvings from the target on.</summary>
    /// <param name="pass">The index of the pass.</param>
    public FilterStep GetStep(int pass)
    {
        var step = _passes[pass].Step;
        (step.HalvingsX, step.HalvingsY) = (step.HalvingsX + Halvings, step.HalvingsY + Halvings);
        return step;
    }

    // Which of some pixels an operation can give a color. Two pictures that are mixed can be far away from each other, and nothing is between them.
    private Rect32 GetPixelsWithColor(in FilterPass pass, int index, Rect32 pixels)
    {
        if (pixels.IsEmpty)
        {
            return default;
        }
        ref readonly var operation = ref _operations.UnsafeGetRefAt(index);
        switch (operation.Kind)
        {
            case FilterOperation.Read:
                return Rect32.Intersect(pixels, GetReached(pass, operation.Read, _passes[operation.Read.Pass].Step.Pixels));
            case >= FilterOperation.Largest when operation.Extent != FilterExtent.Everywhere:
                return Rect32.Intersect(pixels, GetReached(_passes[operation.Read.Pass].Step.Pixels, operation));
            case FilterOperation.Flood:
                return operation.Color.W == 0 ? default : pixels;
            case FilterOperation.Cut:
                return GetPixelsWithColor(pass, operation.First, Rect32.Intersect(pixels, operation.Area));
        }
        if (operation.Extent == FilterExtent.Everywhere)
        {
            return pixels;
        }
        var first = GetPixelsWithColor(pass, operation.First, pixels);
        return operation.Second < 0 ? first : GetExtent(operation.Extent, first, GetPixelsWithColor(pass, operation.Second, pixels), pixels);
    }

    // Its numbers begin at the pixels of the pass. So they are exact, also if the pass is far away from the target.
    private void AddRectangle(in FilterPass pass, FilterOperation operation, Rect32 rectangle)
    {
        var (first, end) = (GetPlace(pass, rectangle.TopLeft), GetPlace(pass, new(rectangle.Right, rectangle.Bottom)));
        _program.Add(new(new(first.X, first.Y, end.X, end.Y), (float)operation));
    }

    // The place of a pixel in the program of a pass.
    private static Vector2 GetPlace(in FilterPass pass, Point32 pixel)
        => new(pixel.X + (long)pass.WayOfTile.Width - pass.Step.Pixels.Left, pixel.Y + (long)pass.WayOfTile.Height - pass.Step.Pixels.Top);

    // What an operation reads comes before it. A value has at most MaxOperations, so this is never deep.
    private void WriteOperation(FilterGraph graph, ReadOnlySpan<double> numbers, in FilterPass pass, int index, Rect32 pixels)
    {
        ref readonly var operation = ref _operations.UnsafeGetRefAt(index);
        if (operation.Kind == FilterOperation.Read)
        {
            _program.Add(new(new(GetPicture(pass, operation.Read), 0, 0, 0), (float)FilterOperation.Read));
            return;
        }
        if (operation.Kind >= FilterOperation.Largest)
        {
            WriteNeighbors(graph, numbers, pass, operation, pixels);
            return;
        }
        if (operation.First >= 0)
        {
            WriteOperation(graph, numbers, pass, operation.First, pixels);
        }
        if (operation.Second >= 0)
        {
            WriteOperation(graph, numbers, pass, operation.Second, pixels);
        }
        switch (operation.Kind)
        {
            case FilterOperation.Cut:
                // An edge can be far away from all that can be seen, and a shader has no exact numbers for that.
                if (Rect32.Intersect(pixels, operation.Area) != pixels)
                {
                    AddRectangle(pass, FilterOperation.Cut, Rect32.Intersect(operation.Area, Inflate(pixels, new(1, 1))));
                }
                break;
            case FilterOperation.Matrix:
                ref readonly var matrix = ref operation.Matrix;
                foreach (var row in (ReadOnlySpan<Vector4>)[matrix.Red, matrix.Green, matrix.Blue, matrix.Alpha, matrix.Constants])
                {
                    _program.Add(new(Vector4.Clamp(row, new(-MaxFactor), new(MaxFactor)), (float)FilterOperation.Matrix));
                }
                break;
            case FilterOperation.Curves:
                WriteCurves((ColorCurveFilter)graph.Nodes[operation.Node].Step);
                break;
            default:
                _program.Add(new(operation.Color, (float)operation.Kind));
                break;
        }
    }

    // Which picture of a pass an operation reads. One in which nobody sees something is not there.
    private int GetPicture(in FilterPass pass, FilterRead read) => _passes[read.Pass].Step.Pixels.IsEmpty ? 2 : read == pass.First ? 0 : 1;

    private void WriteNeighbors(FilterGraph graph, ReadOnlySpan<double> numbers, in FilterPass pass, in Operation operation, Rect32 pixels)
    {
        switch (operation.Kind)
        {
            case FilterOperation.Kernel:
                WriteKernel((ConvolutionFilter)graph.Nodes[operation.Node].Step, GetPicture(pass, operation.Read));
                break;
            case FilterOperation.Displace:
                var step = (DisplacementFilter)graph.Nodes[operation.Node].Step;
                Write(FilterOperation.Displace, operation.Color);
                Write(FilterOperation.Displace, new(GetPicture(pass, operation.Read), GetPicture(pass, _operations[operation.First].Read), GetChannel(step.ChannelX), GetChannel(step.ChannelY)));
                break;
            case FilterOperation.Light:
                WriteLight(graph.Nodes[operation.Node].Step, FilterGraph.GetNumbers(graph.Nodes[operation.Node], numbers), pass, operation, pixels, GetStart(pixels, _origins[operation.Node]));
                break;
            case FilterOperation.Noise:
                WriteNoise(graph.Nodes[operation.Node], numbers, pass, GetStart(pixels, _origins[operation.Node]));
                break;
            default:
                Write(operation.Kind, operation.Color + new Vector4(0, 0, 0, 2 * GetPicture(pass, operation.Read)));
                break;
        }

        static int GetChannel(ColorChannel channel) => channel is >= ColorChannel.Red and < ColorChannel.Alpha ? (int)channel : (int)ColorChannel.Alpha;
    }

    private void Write(FilterOperation operation, Vector4 numbers) => _program.Add(new(numbers, (float)operation));

    // The table of SVG begins with the last pixel.
    private void WriteKernel(ConvolutionFilter step, int picture)
    {
        const int valuesPerItem = 4;
        var kernel = step.Kernel;
        var factor = step.Factor;
        Write(FilterOperation.Kernel, new(2 + (kernel.Length + valuesPerItem - 1) / valuesPerItem, step.Columns, step.Rows, step.PreservesAlpha ? 1 : 0));
        Write(FilterOperation.Kernel, new(-step.Center.X, -step.Center.Y, GetFactor(step.Bias), picture));
        for (var i = kernel.Length - 1; i >= 0; i -= valuesPerItem)
        {
            Write(FilterOperation.Kernel, new(Get(i), Get(i - 1), Get(i - 2), Get(i - 3)));
        }

        float Get(int index) => index >= 0 ? GetFactor(step.Kernel[index] * factor) : 0;
    }

    // The surface and the light are in the space of the layer. So nothing depends on the size of the pixels, but how fine the surface is. The light has its place from
    // the first pixel, so its numbers stay exact far away from the origin of the layer.
    private void WriteLight(LayerFilter step, ReadOnlySpan<double> numbers, in FilterPass pass, in Operation operation, Rect32 pixels, Point32 start)
    {
        var (height, strength, exponent) = step switch
        {
            SpecularLightFilter specular => (specular.SurfaceScale, specular.Strength, Math.Max(specular.Exponent, 0)),
            DiffuseLightFilter diffuse => (diffuse.SurfaceScale, diffuse.Strength, -1.0),
            _ => default,
        };
        var light = LightSource.GetNumbers(numbers);
        _matrix.TryInvert(out var back);
        var place = light.Kind == LightSourceKind.Distant ? default : back.Transform(new PointF64(start.X + 0.5, start.Y + 0.5));

        // An edge that is not beside one of the pixels does not count, and can be anywhere.
        var area = Rect32.Intersect(operation.Area, Inflate(pixels, new(2, 2)));
        AddRectangle(pass, FilterOperation.Light, area);
        Write(FilterOperation.Light, new(GetFactor(back.M11), GetFactor(back.M12), GetFactor(back.M21), GetFactor(back.M22)));
        Write(FilterOperation.Light, new(GetPlace(pass, start), 0, 0));
        Write(FilterOperation.Light, new(GetFactor(_matrix.M11 * height), GetFactor(_matrix.M12 * height), GetFactor(_matrix.M21 * height), GetFactor(_matrix.M22 * height)));
        Write(FilterOperation.Light, new(GetFactor(light.X - place.X), GetFactor(light.Y - place.Y), GetFactor(light.Z), (int)light.Kind));
        Write(FilterOperation.Light, new((float)light.AxisX, (float)light.AxisY, (float)light.AxisZ, (float)light.Cone));
        Write(FilterOperation.Light, operation.Color with { W = GetFactor(height) });
        Write(FilterOperation.Light, new(GetFactor(strength), GetFactor(light.Exponent), GetFactor(exponent), GetPicture(pass, operation.Read)));
    }

    // Each octave begins at a pixel whose cell is known exactly. The noise is the same after 256 cells. So of a high frequency, only what is beyond them counts, and a
    // shader has exact numbers for it. One that repeats has its cells once.
    private void WriteNoise(in FilterNode node, ReadOnlySpan<double> numbers, in FilterPass pass, Point32 start)
    {
        // The products of such numbers are still finite. A noise with more cells in a pixel is only a random number for each one.
        const double most = 1e100;
        var step = (NoiseFilter)node.Step;
        var (x, y) = (Math.Clamp(numbers[node.FirstNumber], 0, most), Math.Clamp(numbers[node.FirstNumber + 1], 0, most));
        var octaves = Math.Clamp(step.OctaveCount, 0, NoiseFilter.MaxOctaves);
        var region = step.IsStitched && node.HasRegion ? RectF64.Intersect(FilterGraph.GetRegion(node, numbers), new(-most, -most, most, most)) : default;
        (x, y) = region.IsEmpty ? (x, y) : (NoiseFilter.FitFrequency(x, region.Width), NoiseFilter.FitFrequency(y, region.Height));

        // The corner of a pixel, as in browsers
        _matrix.TryInvert(out var back);
        var cells = back * Matrix3x2F64.CreateScale(x, y);
        cells = new(Limit(cells.M11), Limit(cells.M12), Limit(cells.M21), Limit(cells.M22), Limit(cells.M31), Limit(cells.M32));
        var place = cells.Transform(new PointF64(start.X, start.Y));
        Write(FilterOperation.Noise, new(2 + 3 * octaves + NoiseFilter.TableLength, octaves, step.IsFractal ? 1 : 0, 0));
        Write(FilterOperation.Noise, new(GetPlace(pass, start), 0, 0));
        for (var i = 0; i < octaves; i++)
        {
            var (left, top) = (Math.ScaleB(place.X, i), Math.ScaleB(place.Y, i));
            var (column, row) = (Math.Floor(left), Math.Floor(top));
            Write(FilterOperation.Noise, new(GetStep(cells.M11), GetStep(cells.M12), GetStep(cells.M21), GetStep(cells.M22)));
            var (firstX, firstY, width, height) = (0.0, 0.0, 0.0, 0.0);
            if (!region.IsEmpty)
            {
                // As in the program of the specification: the cells behind the end of the region are the ones at its beginning.
                (width, height) = (Math.ScaleB(Math.Floor(region.Width * x + 0.5), i), Math.ScaleB(Math.Floor(region.Height * y + 0.5), i));
                (firstX, firstY) = (Math.ScaleB(Math.Floor(region.Left * x), i) + width, Math.ScaleB(Math.Floor(region.Top * y), i) + height);
            }
            Write(FilterOperation.Noise, new((float)(left - column), (float)(top - row), GetFactor(GetCell(column) - firstX), GetFactor(GetCell(row) - firstY)));
            Write(FilterOperation.Noise, new(GetRemainder(firstX), GetRemainder(firstY), GetFactor(width), GetFactor(height)));

            float GetStep(double value) => (float)(region.IsEmpty ? Math.IEEERemainder(Math.ScaleB(value, i), NoiseFilter.CellCount) : Math.Clamp(Math.ScaleB(value, i), -MaxCellsPerPixel, MaxCellsPerPixel));
        }
        foreach (var item in step.Table)
        {
            Write(FilterOperation.Noise, item);
        }

        static double Limit(double value) => Math.Clamp(value, -most, most);

        double GetCell(double cell) => region.IsEmpty ? GetRemainder(cell) : cell;

        static float GetRemainder(double cell) => (float)(cell - Math.Floor(cell / NoiseFilter.CellCount) * NoiseFilter.CellCount);
    }

    // Where the numbers of a light or of a noise begin. This is not the first pixel that is needed: each one then has the same numbers in a part of a frame. A map can
    // still ask for pixels that are far away from all others, and a shader has no exact numbers for the way to them.
    private static Point32 GetStart(Rect32 pixels, Point32 origin)
    {
        const int far = 1 << 16;
        return (long)pixels.Left - origin.X >= -far && (long)pixels.Top - origin.Y >= -far && (long)pixels.Right - origin.X <= far && (long)pixels.Bottom - origin.Y <= far
            ? origin : new(pixels.Left, pixels.Top);
    }

    private static float GetFactor(double value) => (float)Math.Clamp(value, -MaxFactor, MaxFactor);

    private void WriteCurves(ColorCurveFilter step)
    {
        const int curveCount = 4;
        var first = _program.Count;
        for (var i = 0; i <= curveCount; i++)
        {
            _program.Add(default);
        }
        var index = 1;
        foreach (var curve in (ReadOnlySpan<ColorCurve>)[step.Red, step.Green, step.Blue, step.Alpha])
        {
            _program[first + index++] = new(curve.Kind switch
            {
                ColorCurveKind.None => new((int)ColorCurveKind.Line, 1, 0, 0),
                ColorCurveKind.Line => new((int)ColorCurveKind.Line, GetFactor(curve.Factor), GetFactor(curve.Start), 0),
                ColorCurveKind.Power => new((int)ColorCurveKind.Power, GetFactor(curve.Factor), GetFactor(curve.Exponent), GetFactor(curve.Start)),
                _ => new((int)curve.Kind, curve.Values.Length, _program.Count - first, 0),
            }, 0);
            var values = curve.Values;
            for (var i = 0; i < values.Length; i += 4)
            {
                _program.Add(new(new(Get(values, i), Get(values, i + 1), Get(values, i + 2), Get(values, i + 3)), 0));
            }
        }
        _program[first] = new(new(_program.Count - first, step.Alpha.GetValue(0) > 0 ? 1 : 0, 0, 0), (float)FilterOperation.Curves);

        static float Get(ReadOnlySpan<double> values, int index) => index < values.Length ? GetFactor(values[index]) : 0;
    }

    /// <summary>The result of a step: an operation, and what others have to know about it.</summary>
    private record struct Value
    {
        public int Operation;

        /// <summary>How many operations there are up to it. Slow ones count more.</summary>
        public int Count;

        /// <summary>What space its colors are in.</summary>
        public BlendSpace Space;

        /// <summary>Whether two colors are mixed for it, so that its program needs room for both.</summary>
        public bool IsMixed;

        /// <summary>Whether an operation in it is one from <see cref="FilterOperation.Largest"/> on. It cannot be moved.</summary>
        public bool HasNeighbors;

        /// <summary>The <see cref="FilterPass.Reads"/> of a pass that draws it.</summary>
        public int Reads;

        /// <summary>Whether it is a picture that nobody else reads. Then a step can cut the picture itself.</summary>
        public bool IsOwn;

        /// <summary>What it reads.</summary>
        public FilterRead First;
        public FilterRead Second;

        /// <summary>Where it can have a color.</summary>
        public Rect32 Bounds;

        /// <summary>The area whose edge a step with neighbors can see, if there is one.</summary>
        public bool HasArea;
        public Rect32 TileArea;
    }

    private struct Operation
    {
        public FilterOperation Kind;

        /// <summary>The operations before it, or -1 for none.</summary>
        public int First;
        public int Second;

        /// <summary>Where it gives a color, if it can do so where the ones before it have none, or if there are two.</summary>
        public FilterExtent Extent;

        /// <summary>For one that needs more than this, the index of its step.</summary>
        public int Node;

        /// <summary>The picture that it reads, if <see cref="HasPicture"/> says that there is one.</summary>
        public FilterRead Read;

        public readonly bool HasPicture => Kind is FilterOperation.Read or (>= FilterOperation.Largest and not FilterOperation.Noise);

        /// <summary>How far away the first and the last column and row are that it reads for a pixel.</summary>
        public Rect32 Reach;
        public Rect32 Area;
        public Vector4 Color;
        public ColorMatrix Matrix;
    }

    /// <summary>What all steps read together.</summary>
    private struct GraphReach
    {
        /// <summary>How far away the pixels are that are read for one.</summary>
        public long Width;
        public long Height;

        /// <summary>The size of the largest picture. Any step can need one with all that it has a color in.</summary>
        public SizeF64 Size;

        /// <summary>How many pixels of the content, or of a picture that a step draws, can be visible at once, and where all of them can be.</summary>
        public SizeF64 ContentView;
        public RectF64 ContentPixels;

        /// <summary>How much of them is read around the visible pixels. This is less than the reach if a step reads pixels of the target that are far away.</summary>
        public InsetsF64 ContentMargin;

        /// <summary>Whether a part of them is read wherever the visible pixels are.</summary>
        public bool HasFarContent;
    }

    // What is known about a step before there are passes.
    private struct NodeReach
    {
        public long Width;
        public long Height;
        public RectF64 Bounds;

        /// <summary>For the content and for a picture that a step draws, its bounds without the region of the step.</summary>
        public RectF64 Whole;
        public RectF64 Area;
        public bool HasArea;

        /// <summary>How much the step reads around a pixel. For one that reads the target, this is what is near the pixel. If it moves a picture, a side can be negative.</summary>
        public InsetsF64 Step;

        /// <summary>How much all steps after it read around the visible pixels.</summary>
        public InsetsF64 After;

        /// <summary>For a step that repeats its input, the area that it reads, whatever is visible.</summary>
        public RectF64? AreaOfInput;

        /// <summary>What such steps after it read, or nothing.</summary>
        public RectF64 Far;

        /// <summary>The size of a picture between its passes that is larger than the one before: with what a blur sees beside an area, or the parts of a large window.</summary>
        public SizeF64 SizeWithEdges;

        /// <summary>How much is read of that around a pixel.</summary>
        public InsetsF64 Edges;

        /// <summary>For what lies below a layer, how many steps have changed the colors of the target. It is -1 if there is a picture between them.</summary>
        public int StepsFromTarget;
    }
}
