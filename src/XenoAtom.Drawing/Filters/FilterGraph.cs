// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What a step of a filter does.</summary>
internal enum FilterNodeKind : byte
{
    /// <summary><see cref="LayerFilter.Source"/>. It has no numbers.</summary>
    Source,

    /// <summary>A <see cref="CropFilter"/>. It only has its region.</summary>
    Crop,

    /// <summary>A <see cref="BlurFilter"/>: its two lengths.</summary>
    Blur,

    /// <summary>A <see cref="DropShadowFilter"/>: its offset, its two lengths and its color.</summary>
    DropShadow,

    /// <summary>A <see cref="ColorMatrixFilter"/>: the numbers of its matrix.</summary>
    ColorMatrix,

    /// <summary>A <see cref="ColorCurveFilter"/>. It has no numbers that change.</summary>
    Curves,

    /// <summary>An <see cref="OffsetFilter"/>: its offset.</summary>
    Offset,

    /// <summary>A <see cref="FloodFilter"/>: its color in linear light.</summary>
    Flood,

    /// <summary>A <see cref="MergeFilter"/>. It has no numbers.</summary>
    Merge,

    /// <summary>A <see cref="BlendFilter"/>. It has no numbers that change.</summary>
    Blend,

    /// <summary>An <see cref="ArithmeticFilter"/>: its four factors.</summary>
    Arithmetic,

    /// <summary>A <see cref="MorphologyFilter"/>: its two radii.</summary>
    Morphology,

    /// <summary>A <see cref="ConvolutionFilter"/>. It has no numbers that change.</summary>
    Convolution,

    /// <summary>A <see cref="TileFilter"/>. It has no numbers.</summary>
    Tile,

    /// <summary>A <see cref="DisplacementFilter"/>: its scale.</summary>
    Displacement,

    /// <summary>A <see cref="NoiseFilter"/>: its two frequencies.</summary>
    Noise,

    /// <summary>A <see cref="DiffuseLightFilter"/> or a <see cref="SpecularLightFilter"/>: its <see cref="LightSource"/>.</summary>
    Light,

    /// <summary>A <see cref="PictureFilter"/>. It has no numbers.</summary>
    Picture,
}

/// <summary>Where two pictures give a color when they are mixed.</summary>
internal enum FilterExtent
{
    /// <summary>Nowhere.</summary>
    None,

    /// <summary>Where the upper one has a color.</summary>
    Above,

    /// <summary>Where the lower one has a color.</summary>
    Below,

    /// <summary>Where one of them has a color.</summary>
    Any,

    /// <summary>Where both have a color.</summary>
    Both,

    /// <summary>Also where none of them has a color.</summary>
    Everywhere,
}

/// <summary>A step of a <see cref="FilterGraph"/>.</summary>
/// <param name="Step">The step itself, for all that cannot change.</param>
/// <param name="Kind">What it does.</param>
/// <param name="Space">Which numbers it works with, or null for the ones of the frame.</param>
/// <param name="FirstInput">The index of its first input in <see cref="FilterGraph.Inputs"/>.</param>
/// <param name="InputCount">How many it has.</param>
/// <param name="FirstNumber">The index of its first number. The four of its region are behind its own ones.</param>
/// <param name="RegionNumber">The index of the first one of its region, or -1 if it has none.</param>
/// <param name="Edges">What a step with neighbors sees beside the area of its input.</param>
/// <param name="IsShared">Whether it is read more than once.</param>
/// <param name="Quality">How a blur step balances speed against exactness, or null to inherit from <see cref="RenderOptions.BlurQuality"/>.</param>
internal readonly record struct FilterNode(
    LayerFilter Step, FilterNodeKind Kind, BlendSpace? Space, int FirstInput, int InputCount, int FirstNumber, int RegionNumber, ImageTile Edges, bool IsShared, BlurQuality? Quality = null)
{
    /// <summary>Gets whether its result ends at a rectangle.</summary>
    public bool HasRegion => RegionNumber >= 0;
}

/// <summary>The steps up to a <see cref="LayerFilter"/> as a list, which the renderers go through. It never changes.</summary>
internal sealed class FilterGraph
{
    private readonly FilterNode[] _nodes;
    private readonly int[] _inputs;
    private readonly double[] _numbers;
    private readonly Picture[] _pictures;

    // Found when somebody asks. Two threads may both do the work, but they find the same.
    private volatile object? _workOfPictures;

    // The index of each step. Many changes for one layer then need no walk over all steps for each of them.
    private UnsafeDictionary<StepKey, int> _indices = new();

    /// <summary>Creates a graph.</summary>
    /// <param name="last">Its last step.</param>
    public FilterGraph(LayerFilter last)
    {
        const int numbersOfRegion = 4;
        var steps = new List<LayerFilter>();
        var pictures = new List<Picture>();
        last.TryGetSteps(steps, out var inputCount); // A step cannot be made if the graph would be too large
        (_nodes, _inputs) = (new FilterNode[steps.Count], new int[inputCount]);
        var (count, input) = (0, 0);
        for (var i = 0; i < _nodes.Length; i++)
        {
            var step = steps[i];
            var edges = step.EdgesOfInput is >= ImageTile.Clamp and <= ImageTile.Mirror and var tile ? tile : ImageTile.None;
            BlendSpace? space = step.BlendSpace is { } value ? value.Normalize() : null;
            BlurQuality? quality = step.BlurQuality is { } q ? q.Normalize() : null;
            var end = count + step.NumberCount;
            _nodes[i] = new(step, step.Kind, space, input, step.InputCount, count, step.Region is null ? -1 : end, edges, false, quality);
            count = step.Region is null ? end : end + numbersOfRegion;
            _indices.Add(new(step), i);
            for (var j = 0; j < step.InputCount; j++)
            {
                _indices.TryGetValue(new(step.GetInput(j)), out var index);
                _inputs[input++] = index;
            }
            Blurs |= step.Kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow or FilterNodeKind.Convolution or FilterNodeKind.Light;
            ReadsNeighbors |= step.Kind is FilterNodeKind.Blur or FilterNodeKind.DropShadow or FilterNodeKind.Offset
                or FilterNodeKind.Morphology or FilterNodeKind.Convolution or FilterNodeKind.Tile or FilterNodeKind.Displacement or FilterNodeKind.Light;
            HasRegions |= step.Region is not null;
            HasRectangles |= step.Region is not null || step.Kind is FilterNodeKind.Morphology or FilterNodeKind.Convolution;
            CountsPixels |= step.Kind == FilterNodeKind.Convolution;
            CanBeEndless |= step.Kind is FilterNodeKind.Convolution or FilterNodeKind.Tile;
            LeavesBounds |= HasRectangles || step.Kind is FilterNodeKind.DropShadow or FilterNodeKind.Offset or FilterNodeKind.Displacement;
            IsFinite &= step.IsFinite;
            if (step is PictureFilter { Picture: var picture })
            {
                pictures.Add(picture);
                Blurs |= (picture.Effects & PictureEffects.HasSlowChanges) != 0;
                LeavesBounds = true;
                ClipReach = ClipReach.Union(ClipReach, picture.ClipReach);
                EffectsOfPictures |= picture.Effects;
                DepthOfPictures = Math.Max(DepthOfPictures, picture.Depth);
                HasImages |= picture.HasImages;
                HasLiveImages |= picture.HasLiveImages;
            }
        }
        _pictures = [.. pictures];
        _numbers = new double[count];
        foreach (ref var node in _nodes.AsSpan())
        {
            var index = _indices[new(node.Step)];
            var readerCount = _inputs.AsSpan().Count(index);
            Debug.Assert(readerCount > 0 || index == 0 || index == _nodes.Length - 1, "Only the last step and the source can have no reader.");
            node = node with { IsShared = readerCount > 1 };
            node.Step.CopyNumbers(_numbers.AsSpan(node.FirstNumber, node.Step.NumberCount));
            if (node.Step.Region is { } region)
            {
                var numbers = _numbers.AsSpan(node.RegionNumber);
                (numbers[0], numbers[1], numbers[2], numbers[3]) = (region.Left, region.Top, region.Right, region.Bottom);
            }
        }
    }

    /// <summary>Gets the steps. The first one is the source, each one comes after what it reads, and the last one gives the result.</summary>
    public ReadOnlySpan<FilterNode> Nodes => _nodes;

    /// <summary>Whether this graph uses a given step.</summary>
    public bool Contains(LayerFilter step) => _indices.TryGetValue(new(step), out _);

    /// <summary>Gets the indices of the steps that others read. For each one, the lowest picture is the first.</summary>
    public ReadOnlySpan<int> Inputs => _inputs;

    /// <summary>Gets the numbers of the steps, for a layer without a <see cref="FilterChange"/>.</summary>
    public ReadOnlySpan<double> Numbers => _numbers;

    /// <summary>Gets whether it has a step that makes a slow change of a hard edge.</summary>
    public bool Blurs { get; }

    /// <summary>Gets whether a pixel of the result can depend on other pixels than itself.</summary>
    public bool ReadsNeighbors { get; }

    /// <summary>Gets whether a step has a <see cref="LayerFilter.Region"/>.</summary>
    public bool HasRegions { get; }

    /// <summary>Gets whether a step has a <see cref="LayerFilter.Region"/>, or reads a rectangle around a pixel. This is not turned with the layer.</summary>
    public bool HasRectangles { get; }

    /// <summary>Gets whether a step counts pixels from left to right and from top to bottom, so that it is not even right for a layer that is mirrored.</summary>
    public bool CountsPixels { get; }

    /// <summary>Gets whether a step can give a color to pixels at any distance from what the layer has drawn, if there is something at all.</summary>
    public bool CanBeEndless { get; }

    /// <summary>Gets whether it can show a few pixels beside the bounds of the result: where it moves a picture, or turns one with rectangles.</summary>
    public bool LeavesBounds { get; }

    /// <summary>Gets the pictures that its steps draw.</summary>
    public ReadOnlySpan<Picture> Pictures => _pictures;

    /// <summary>Gets what is in these pictures. They are groups, so the layer has little of it.</summary>
    public PictureEffects EffectsOfPictures { get; }

    /// <summary>Gets how far outside of their bounds these pictures can change pixels.</summary>
    public ClipReach ClipReach { get; }

    /// <summary>Gets the largest depth of these pictures, or 0 without one.</summary>
    public int DepthOfPictures { get; }

    /// <summary>Gets whether one of these pictures has an image.</summary>
    public bool HasImages { get; }

    /// <summary>The same for an image whose pixels change.</summary>
    public bool HasLiveImages { get; }

    /// <summary>Gets whether all numbers that cannot change are finite.</summary>
    public bool IsFinite { get; } = true;

    /// <summary>Gets the price of a pixel of all steps together, without the pictures: see <see cref="WorkPrices"/>. No change of a number changes it.</summary>
    public double PricePerPixel => field == 0 ? field = WorkPrices.GetGraphPixel(this) : field;

    /// <summary>Gets what the <see cref="Pictures"/> cost, at most.</summary>
    public Work WorkOfPictures => (Work)(_workOfPictures ??= PictureWork.GetPictures(this));

    /// <summary>Replaces some numbers.</summary>
    /// <param name="change">The change.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    /// <returns>Whether the graph has its step.</returns>
    public bool TryApply(in FilterChange change, Span<double> numbers)
    {
        if (change.Step is not { } step || !_indices.TryGetValue(new(step), out var index))
        {
            return false;
        }
        ref readonly var node = ref _nodes[index];
        change.Numbers.CopyTo(numbers[(change.IsRegion ? node.RegionNumber : node.FirstNumber)..]);
        return true;
    }

    /// <summary>Gets the steps that a step reads: the lowest picture first.</summary>
    /// <param name="node">The step.</param>
    public ReadOnlySpan<int> GetInputs(in FilterNode node) => _inputs.AsSpan(node.FirstInput, node.InputCount);

    /// <summary>Gets the numbers of a step.</summary>
    /// <param name="node">The step.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static ReadOnlySpan<double> GetNumbers(scoped in FilterNode node, ReadOnlySpan<double> numbers) => numbers[node.FirstNumber..];

    /// <summary>Gets the region of a step that has one, in the space of the layer.</summary>
    /// <param name="node">The step.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static RectF64 GetRegion(in FilterNode node, ReadOnlySpan<double> numbers)
    {
        numbers = numbers.Slice(node.RegionNumber, 4);
        return new(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    /// <summary>Gets the standard deviations of a blur or of a shadow, in the space of the layer.</summary>
    /// <param name="node">The step.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static SizeF64 GetDeviations(in FilterNode node, ReadOnlySpan<double> numbers)
    {
        numbers = numbers[(node.FirstNumber + (node.Kind == FilterNodeKind.DropShadow ? 2 : 0))..];
        return new(Math.Max(numbers[0], 0) * 0.5, Math.Max(numbers[1], 0) * 0.5);
    }

    /// <summary>Gets where the two pictures of a step give a color.</summary>
    /// <param name="node">The step: one that mixes two pictures.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static FilterExtent GetExtent(in FilterNode node, ReadOnlySpan<double> numbers)
    {
        if (node.Kind != FilterNodeKind.Arithmetic)
        {
            return GetExtent(((BlendFilter)node.Step).Mode);
        }
        numbers = GetNumbers(node, numbers);
        return (numbers[0] != 0, numbers[1] != 0, numbers[2] != 0) switch
        {
            _ when numbers[3] > 0 => FilterExtent.Everywhere,
            (_, true, true) => FilterExtent.Any,
            (_, true, false) => FilterExtent.Above,
            (_, false, true) => FilterExtent.Below,
            (true, false, false) => FilterExtent.Both,
            _ => FilterExtent.None,
        };
    }

    /// <summary>Gets where two pictures give a color with a mode.</summary>
    /// <param name="mode">The mode.</param>
    public static FilterExtent GetExtent(BlendMode mode) => mode switch
    {
        BlendMode.Clear => FilterExtent.None,
        BlendMode.Source or BlendMode.SourceOut or BlendMode.DestinationAtop => FilterExtent.Above,
        BlendMode.Destination or BlendMode.DestinationOut or BlendMode.SourceAtop => FilterExtent.Below,
        BlendMode.SourceIn or BlendMode.DestinationIn => FilterExtent.Both,
        _ => FilterExtent.Any,
    };

    /// <summary>Gets the bounds of what two pictures give.</summary>
    /// <param name="extent">Where they give a color.</param>
    /// <param name="below">The bounds of the lower one.</param>
    /// <param name="above">The bounds of the upper one.</param>
    public static RectF64 GetBounds(FilterExtent extent, RectF64 below, RectF64 above) => extent switch
    {
        FilterExtent.None => default,
        FilterExtent.Above => above,
        FilterExtent.Below => below,
        FilterExtent.Any => RectF64.Union(below, above),
        FilterExtent.Both => RectF64.Intersect(below, above),
        _ => new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity),
    };

    /// <summary>Gets how many pixels count around a pixel, in the space of the layer.</summary>
    /// <param name="node">The step: a <see cref="FilterNodeKind.Morphology"/>.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public static SizeF64 GetRadius(in FilterNode node, ReadOnlySpan<double> numbers) => new(Math.Max(numbers[node.FirstNumber], 0), Math.Max(numbers[node.FirstNumber + 1], 0));

    /// <summary>Gets whether a table of factors gives a color to pixels without one.</summary>
    /// <param name="step">The step.</param>
    public static bool FillsEmpty(ConvolutionFilter step) => !step.PreservesAlpha && step.Bias > 0;

    /// <summary>Gets whether a curve gives a color to pixels without one.</summary>
    /// <param name="node">The step: a <see cref="FilterNodeKind.Curves"/>.</param>
    public static bool FillsEmpty(in FilterNode node) => ((ColorCurveFilter)node.Step).Alpha.GetValue(0) > 0;

    /// <summary>Gets where something can be seen after the last step, in the space of the layer.</summary>
    /// <param name="source">Where the layer has something. It can be empty.</param>
    /// <param name="everything">The bounds of all that can be seen there, for a step that also gives a color to pixels without one.</param>
    /// <param name="numbers">The numbers of the graph.</param>
    public RectF64 GetBounds(RectF64 source, RectF64 everything, ReadOnlySpan<double> numbers)
    {
        // Such a step has no end, also after another one has moved it. So what can be seen only cuts the result.
        var endless = new RectF64(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
        Span<NodeBounds> nodes = stackalloc NodeBounds[_nodes.Length];
        for (var i = 0; i < _nodes.Length; i++)
        {
            ref readonly var node = ref _nodes[i];
            var inputs = GetInputs(node);
            var first = inputs.IsEmpty ? default : nodes[inputs[0]];
            var (bounds, area) = (first.Bounds, default(RectF64?));
            switch (node.Kind)
            {
                case FilterNodeKind.Source:
                    bounds = source;
                    break;
                case FilterNodeKind.Blur when node.Edges != ImageTile.None && first.HasArea:
                    (bounds, area) = (bounds.IsEmpty ? default : node.HasRegion ? endless : first.Area, first.Area);
                    break;
                case FilterNodeKind.Blur:
                    bounds = Blur(bounds, GetDeviations(node, numbers));
                    break;
                case FilterNodeKind.DropShadow:
                    var offset = new SizeF64(numbers[node.FirstNumber], numbers[node.FirstNumber + 1]);
                    bounds = bounds.IsEmpty ? bounds : RectF64.Union(bounds, Blur(bounds, GetDeviations(node, numbers)).Offset(offset));
                    break;
                case FilterNodeKind.ColorMatrix or FilterNodeKind.Curves:
                    var fillsEmpty = node.Kind == FilterNodeKind.Curves ? FillsEmpty(node) : new ColorMatrix(GetNumbers(node, numbers)[..ColorMatrix.Length]).FillsEmpty;
                    (bounds, area) = (fillsEmpty ? endless : bounds, first.HasArea ? first.Area : null);
                    break;
                case FilterNodeKind.Morphology:
                    var radius = GetRadius(node, numbers);
                    bounds = !((MorphologyFilter)node.Step).IsDilation || bounds.IsEmpty ? bounds : bounds.Inflate(new InsetsF64(radius.Width, radius.Height));
                    break;
                case FilterNodeKind.Convolution:
                    // It counts pixels, and nobody knows here how large they are. With edges, the picture goes on beside its area.
                    var step = (ConvolutionFilter)node.Step;
                    var hasEdges = node.Edges != ImageTile.None && first.HasArea;
                    area = hasEdges ? first.Area : null;
                    bounds = FillsEmpty(step) || (!bounds.IsEmpty && (hasEdges || !step.PreservesAlpha)) ? endless : bounds;
                    bounds = hasEdges && !node.HasRegion ? RectF64.Intersect(bounds, first.Area) : bounds;
                    break;
                case FilterNodeKind.Tile:
                    bounds = bounds.IsEmpty || !first.HasArea ? bounds : endless;
                    break;
                case FilterNodeKind.Displacement:
                    bounds = nodes[inputs[1]].Bounds;
                    bounds = bounds.IsEmpty ? bounds : bounds.Inflate(Math.Abs(numbers[node.FirstNumber]) / 2);
                    break;
                case FilterNodeKind.Noise or FilterNodeKind.Light:
                    bounds = endless;
                    break;
                case FilterNodeKind.Picture:
                    bounds = ((PictureFilter)node.Step).Picture.OuterBounds;
                    break;
                case FilterNodeKind.Offset:
                    bounds = bounds.IsEmpty ? bounds : bounds.Offset(new(numbers[node.FirstNumber], numbers[node.FirstNumber + 1]));
                    break;
                case FilterNodeKind.Flood:
                    bounds = numbers[node.FirstNumber + 3] >= Paint.MinAlpha ? endless : default;
                    break;
                case FilterNodeKind.Merge:
                    foreach (var input in inputs)
                    {
                        bounds = RectF64.Union(bounds, nodes[input].Bounds);
                    }
                    area = inputs.Length == 1 && first.HasArea ? first.Area : null;
                    break;
                case FilterNodeKind.Blend or FilterNodeKind.Arithmetic:
                    bounds = GetBounds(GetExtent(node, numbers), bounds, nodes[inputs[1]].Bounds);
                    break;
            }
            if (node.HasRegion)
            {
                var region = GetRegion(node, numbers);
                (bounds, area) = (RectF64.Intersect(bounds, region), region);
            }
            nodes[i] = new(bounds, area.GetValueOrDefault(), area is not null);
        }
        var result = nodes[^1].Bounds;
        return result.IsFinite ? result : RectF64.Intersect(result, everything);

        static RectF64 Blur(RectF64 bounds, SizeF64 deviations)
            => bounds.IsEmpty ? bounds : bounds.Inflate(new InsetsF64(deviations.Width * PictureLayerFilter.ReachOfBlur, deviations.Height * PictureLayerFilter.ReachOfBlur));
    }

    // Where a step has a color, and the area whose edge others can see.
    private readonly record struct NodeBounds(RectF64 Bounds, RectF64 Area, bool HasArea);

    // Each step is only equal to itself.
    private readonly record struct StepKey(LayerFilter Step);
}
