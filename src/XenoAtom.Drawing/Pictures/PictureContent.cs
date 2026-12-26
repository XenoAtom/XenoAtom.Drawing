// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>What a command of a picture draws.</summary>
internal enum PictureCommandKind
{
    /// <summary>A rectangle: 4 numbers.</summary>
    Rect,

    /// <summary>A rounded rectangle with equal corners: 4 numbers, then the horizontal and the vertical radius.</summary>
    UniformRoundedRect,

    /// <summary>A <see cref="RoundedRectF64"/>: 12 numbers.</summary>
    RoundedRect,

    /// <summary>The ellipse in a rectangle: 4 numbers.</summary>
    Ellipse,

    /// <summary>A line, which always has a stroke: 4 numbers.</summary>
    Line,

    /// <summary>A <see cref="GeometryPath"/>.</summary>
    Path,

    /// <summary>One of the <see cref="PicturePaths"/>, which a recorder has copied. A finished picture has none.</summary>
    PathCopy,

    /// <summary>Another <see cref="XenoAtom.Drawing.Picture"/>, which has neither a color nor a stroke.</summary>
    Picture,

    /// <summary>A <see cref="GlyphRun"/>, which has no stroke.</summary>
    Glyphs,

    /// <summary>The same, copied by the recorder: one of the <see cref="PictureRuns"/>. A finished picture has none.</summary>
    GlyphsCopy,

    /// <summary>A part of an <see cref="ImageSource"/>: 8 numbers, where it goes and its pixels.</summary>
    Image,

    /// <summary>The same, split in nine parts: 5 numbers more, the pixels in the middle and the scale.</summary>
    ImageInParts,

    /// <summary>A <see cref="PictureLayer"/>. The command has its opacity, but neither a color nor a stroke.</summary>
    Layer,

    /// <summary>
    /// A blurred rounded rectangle, which has a color but no stroke: 17 numbers, a rectangle around what can be seen, the rounded rectangle, and the
    /// standard deviation. If this is negative, what is outside of the rounded rectangle has the color.
    /// </summary>
    Shadow,

    /// <summary>
    /// A filter for what is below, which has neither a color nor a stroke: 6 numbers, a rectangle around what changes, the standard deviation of a blur,
    /// and the index of a matrix as in <see cref="PictureLayerFilter"/>. A clip around it has its shape.
    /// </summary>
    Backdrop,
}

internal static class PictureCommandKinds
{
    /// <summary>Gets whether a shape is a path: an object, or a copy.</summary>
    public static bool IsPath(this PictureCommandKind kind) => kind is PictureCommandKind.Path or PictureCommandKind.PathCopy;
}

/// <summary>One call of a recorder.</summary>
internal readonly struct PictureCommand
{
    // The kind in the lowest 4 bits, then the rule, the filter or the options of glyphs.
    private readonly uint _kind;

    private const uint IsGray = 1 << 4, IsExact = 1 << 5;

    public readonly int Shape;
    public readonly int Stroke;
    public readonly int Transform;
    public readonly int Clip;

    // Not a Color, which is aligned like a vector and would leave a gap. A negative alpha marks a paint with a source: it is the opacity, and
    // the bits of the first number are the index of the source.
    private readonly Vector4 _color;

    /// <summary>Creates a command whose paint is a color.</summary>
    /// <param name="kind">What it draws.</param>
    /// <param name="fillRule">The rule for a path that is filled. One that does not exist counts as <see cref="FillRule.NonZero"/>.</param>
    /// <param name="shape">The index of its first number or of its object.</param>
    /// <param name="stroke">The index of its stroke, starting with 1, or 0 to fill the shape.</param>
    /// <param name="transform">The index of its matrix, starting with 1, or 0 for the identity.</param>
    /// <param name="clip">The index of its clip, starting with 1, or 0 for none.</param>
    /// <param name="color">Its color. An alpha above 1 counts as 1.</param>
    public PictureCommand(PictureCommandKind kind, FillRule fillRule, int shape, int stroke, int transform, int clip, Color color)
    {
        _kind = (uint)kind | ((uint)(fillRule == FillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero) << 4);
        Shape = shape;
        Stroke = stroke;
        Transform = transform;
        Clip = clip;
        _color = Vector4.MinNative(color.ToLinear(), new(float.MaxValue, float.MaxValue, float.MaxValue, 1));
    }

    /// <summary>
    /// Creates a command whose paint has a source: the index of this object, and the opacity, which is above 0. The others are the same.
    /// </summary>
    public PictureCommand(PictureCommandKind kind, FillRule fillRule, int shape, int stroke, int transform, int clip, int source, float opacity)
        : this(kind, fillRule, shape, stroke, transform, clip, default(Color))
        => _color = new(BitConverter.Int32BitsToSingle(source), 0, 0, -Math.Min(opacity, 1));

    /// <summary>
    /// Creates a command that draws an image: the index of this object, and the opacity, which is above 0. A filter that does not exist counts
    /// as <see cref="ImageFilter.LinearMipmap"/>.
    /// </summary>
    public PictureCommand(PictureCommandKind kind, ImageFilter filter, int shape, int transform, int clip, int image, float opacity)
        : this(kind, FillRule.NonZero, shape, 0, transform, clip, image, opacity)
        => _kind |= (uint)(filter is > ImageFilter.LinearMipmap and <= ImageFilter.Cubic ? filter : ImageFilter.LinearMipmap) << 4;

    /// <summary>Creates a command that draws a layer: its index, its opacity, its matrix, and the clip around it.</summary>
    public PictureCommand(int layer, float opacity, int transform, int clip)
        : this(PictureCommandKind.Layer, FillRule.NonZero, layer, 0, transform, clip, Color.FromLinear(new(0, 0, 0, opacity)))
    {
    }

    private PictureCommand(in PictureCommand command, float alpha, int transform, int clip)
    {
        this = command;
        _color.W = alpha;
        Transform = transform;
        Clip = clip;
    }

    private PictureCommand(in PictureCommand command, uint kind)
    {
        this = command;
        _kind = kind;
    }

    private PictureCommand(in PictureCommand command, uint kind, int shape)
        : this(command, kind) => Shape = shape;

    public PictureCommandKind Kind => (PictureCommandKind)(_kind & 0xF);

    /// <summary>Whether this draws glyphs, from an object or from a copy: see <see cref="PictureContent.GetRun"/>.</summary>
    public bool HasGlyphs => Kind is PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy;

    /// <summary>Whether a layer with only this command looks the same as the command with the opacity of the layer. Glyphs can overlap.</summary>
    public bool CanHaveOpacityOfLayer => !HasGlyphs && Kind is not (PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Backdrop);

    public FillRule FillRule => (FillRule)(_kind >> 4);

    /// <summary>Whether this draws an image. Then <see cref="Source"/> is an <see cref="ImageSource"/>, and there is no rule and no stroke.</summary>
    public bool IsImage => Kind is PictureCommandKind.Image or PictureCommandKind.ImageInParts;

    /// <summary>The filter of an image.</summary>
    public ImageFilter Filter => (ImageFilter)(_kind >> 4);

    /// <summary>How glyphs are drawn.</summary>
    public GlyphOptions GlyphOptions => new() { IsGray = (_kind & IsGray) != 0, IsExact = (_kind & IsExact) != 0 };

    /// <summary>Whether the paint has a source. Then it has no color.</summary>
    public bool HasSource => _color.W < 0;

    /// <summary>The color of the paint, if it has no source.</summary>
    public Color Color => Color.FromLinear(_color);

    /// <summary>The index of the source in the objects of the picture, if there is one.</summary>
    public int Source => BitConverter.SingleToInt32Bits(_color.X);

    /// <summary>The opacity of the paint or of the layer, or the alpha of the color.</summary>
    public float Opacity => Math.Abs(_color.W);

    /// <summary>
    /// Gets whether another command draws the same kind of thing with the same rule, filter, options, color and opacity. What the indices stand for is
    /// not compared.
    /// </summary>
    public bool HasSameValues(in PictureCommand other)
        => ValuesOfKind == other.ValuesOfKind && (HasSource ? other.HasSource && _color.W.Equals(other._color.W) : _color.Equals(other._color));

    // A path, or glyphs, and a copy of them look the same.
    private uint ValuesOfKind => Kind switch
    {
        PictureCommandKind.PathCopy => _kind - (PictureCommandKind.PathCopy - PictureCommandKind.Path),
        PictureCommandKind.GlyphsCopy => _kind - (PictureCommandKind.GlyphsCopy - PictureCommandKind.Glyphs),
        _ => _kind,
    };

    /// <summary>Gets the same command with a path or with glyphs that are an object, instead of a copy.</summary>
    /// <param name="shape">The index of the object.</param>
    public PictureCommand WithObject(int shape) => new(this, ValuesOfKind, shape);

    /// <summary>Gets the same command for glyphs, drawn in another way.</summary>
    public PictureCommand WithGlyphOptions(GlyphOptions options) => new(this, (uint)Kind | (options.IsGray ? IsGray : 0) | (options.IsExact ? IsExact : 0));

    /// <summary>Gets the same command with another clip.</summary>
    /// <param name="clip">The index of the clip, starting with 1, or 0 for none.</param>
    public PictureCommand WithClip(int clip) => new(this, _color.W, Transform, clip);

    /// <summary>Gets the same command with another matrix.</summary>
    /// <param name="transform">The index of the matrix, starting with 1, or 0 for the identity.</param>
    public PictureCommand WithTransform(int transform) => new(this, _color.W, transform, Clip);

    /// <summary>Gets the same command, more transparent.</summary>
    /// <param name="opacity">The number from 0 to 1 that the opacity is multiplied with.</param>
    public PictureCommand MultiplyOpacity(float opacity)
        => new(this, HasSource ? Math.Min(_color.W * opacity, -Paint.MinAlpha) : _color.W * opacity, Transform, Clip); // A source stays one, whatever is left
}

/// <summary>What a clip hides.</summary>
internal enum PictureClipKind
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>What is outside of its shape.</summary>
    Inside,

    /// <summary>What is inside of its shape.</summary>
    Outside,
}

/// <summary>A clip, inside of its parent.</summary>
/// <param name="kind">What it hides.</param>
/// <param name="shapeKind">What the shape is: a rectangle, a rounded rectangle or a path.</param>
/// <param name="shape">The index of its first number, or of the path.</param>
/// <param name="fillRule">What is inside of a path. A rule that does not exist counts as <see cref="FillRule.NonZero"/>.</param>
/// <param name="transform">The index of its matrix, starting with 1, or 0 for the identity.</param>
/// <param name="parent">The index of the clip around it, starting with 1, or 0 for none.</param>
/// <param name="bounds">What can be seen through it and through all its parents, at most, in the space of the picture.</param>
internal readonly struct PictureClip(PictureClipKind kind, PictureCommandKind shapeKind, int shape, FillRule fillRule, int transform, int parent, RectF64 bounds)
{
    public readonly RectF64 Bounds = bounds;
    public readonly PictureClipKind Kind = kind;
    public readonly PictureCommandKind ShapeKind = shapeKind;
    public readonly int Shape = shape;
    public readonly FillRule FillRule = fillRule == FillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero;
    public readonly int Transform = transform;
    public readonly int Parent = parent;

    /// <summary>Gets the same clip with a path that is an object, instead of a copy.</summary>
    /// <param name="path">The index of the object.</param>
    public PictureClip WithPath(int path) => new(Kind, PictureCommandKind.Path, path, FillRule, Transform, Parent, Bounds);

    /// <summary>Gets the same clip inside of another one.</summary>
    /// <param name="parent">The index of the clip around it, starting with 1, or 0 for none.</param>
    /// <param name="bounds">What can be seen through it and through all its parents, at most.</param>
    public PictureClip WithParent(int parent, RectF64 bounds) => new(Kind, ShapeKind, Shape, FillRule, Transform, parent, bounds);

    /// <summary>Gets the same clip with another matrix.</summary>
    /// <param name="transform">The index of the matrix, starting with 1, or 0 for the identity.</param>
    /// <param name="bounds">What can be seen through it and through all its parents, at most.</param>
    public PictureClip WithTransform(int transform, RectF64 bounds) => new(Kind, ShapeKind, Shape, FillRule, transform, Parent, bounds);

    /// <summary>Gets whether a clip or one around it can hide something.</summary>
    /// <param name="clip">The index of the clip, starting with 1, or 0 for none.</param>
    /// <param name="clips">All clips.</param>
    public static bool CanHide(int clip, ReadOnlySpan<PictureClip> clips)
    {
        while (clip != 0 && clips[clip - 1].Kind == PictureClipKind.None)
        {
            clip = clips[clip - 1].Parent;
        }
        return clip != 0;
    }
}

/// <summary>What was recorded, either in a <see cref="Picture"/> or still in a <see cref="PictureRecorder"/>.</summary>
internal readonly ref struct PictureContent
{
    /// <summary>
    /// How many pixels a renderer can change around the bounds of glyphs, at most: rounding, the fit and the subpixels change less than two.
    /// </summary>
    public const int RoomOfGlyphs = 2;

    public required ReadOnlySpan<PictureCommand> Commands { get; init; }
    public required ReadOnlySpan<double> Numbers { get; init; }
    public required ReadOnlySpan<Matrix3x2F64> Transforms { get; init; }
    public required ReadOnlySpan<PictureClip> Clips { get; init; }
    public required ReadOnlySpan<Stroke> Strokes { get; init; }
    public required ReadOnlySpan<object> Objects { get; init; }

    /// <summary>The layers, or null for a finished picture without one.</summary>
    public required PictureLayers? Layers { get; init; }

    /// <summary>What is in it, and what it does with the pixels below it.</summary>
    public required PictureEffects Effects { get; init; }

    /// <summary>Whether it can have an image, also in a pattern, and in the pictures and the layers in it.</summary>
    public required bool HasImages { get; init; }

    /// <summary>The same for an image whose pixels change.</summary>
    public required bool HasLiveImages { get; init; }

    /// <summary>Gets the paths that a recorder has copied, or null for a finished picture.</summary>
    public PicturePaths? Paths => Layers?.Paths;

    /// <summary>Gets the layer that a command draws.</summary>
    public ref readonly PictureLayer GetLayer(in PictureCommand command) => ref Layers!.Layers.UnsafeGetRefAt(command.Shape);

    /// <summary>
    /// Gets whether the shapes in a layer are drawn as if there was no layer, because it only has a matrix for them. Without a matrix, the recorder makes no
    /// layer of it.
    /// </summary>
    public bool IsOnlyMoved(in PictureCommand command) => command.Opacity >= 1 && GetLayer(command).Style.ChangesNothing;

    /// <summary>Gets what is in a layer, as if it was a picture.</summary>
    public PictureContent GetContent(in PictureLayer layer) => this with
    {
        Commands = Layers!.Commands.AsSpan().Slice(layer.FirstCommand, layer.CommandCount),
        Clips = Layers.Clips.AsSpan().Slice(layer.FirstClip, layer.ClipCount),
        Effects = layer.Style.Effects,
    };

    public Matrix3x2F64 GetTransform(int index) => index == 0 ? Matrix3x2F64.Identity : Transforms[index - 1];

    public ref readonly PictureClip GetClip(int index) => ref Clips[index - 1];

    public ref readonly Stroke GetStroke(int index) => ref Strokes[index - 1];

    /// <summary>
    /// Gets the glyphs of a command that <see cref="PictureCommand.HasGlyphs"/>. They are large, and .NET clears them at the start of the method that gets them. So
    /// this is never called in a method that all kinds of commands go through.
    /// </summary>
    public PictureRun GetRun(in PictureCommand command)
        => command.Kind == PictureCommandKind.GlyphsCopy ? Layers!.Runs![command.Shape] : new((GlyphRun)Objects[command.Shape]);

    /// <summary>Gets the bounds of the glyphs of a command that <see cref="PictureCommand.HasGlyphs"/>.</summary>
    public RectF64 GetGlyphBounds(in PictureCommand command)
        => command.Kind == PictureCommandKind.GlyphsCopy ? Layers!.Runs!.GetBounds(command.Shape) : ((GlyphRun)Objects[command.Shape]).Bounds;

    /// <summary>Gets the path of a command or of a clip.</summary>
    public PicturePath GetPath(PictureCommandKind kind, int shape) => kind == PictureCommandKind.PathCopy ? new(Layers!.Paths!, shape) : new((GeometryPath)Objects[shape]);

    /// <summary>Gets what has the colors of a command, if its paint has a source.</summary>
    public PaintSource GetSource(in PictureCommand command) => (PaintSource)Objects[command.Source];

    /// <summary>Gets the one color that a paint has for <see cref="GlyphColor.IsTextColor"/>, with its opacity.</summary>
    public Color GetTextColor(in PictureCommand command)
        => command.HasSource ? (GetSource(command) is Gradient gradient ? gradient.Stops[0].Color : Colors.Black).WithAlpha(command.Opacity) : command.Color;

    /// <summary>Gets the image that a command draws.</summary>
    public ImageSource GetImage(in PictureCommand command) => (ImageSource)Objects[command.Source];

    /// <summary>Gets whether nothing can be seen through a pixel that the command covers.</summary>
    public bool IsOpaque(in PictureCommand command)
        => command.Opacity >= 1 && (!command.HasSource || (command.IsImage ? GetImage(command).IsOpaque : GetSource(command).IsOpaque));

    public RectF64 GetRect(int shape) => new(Numbers[shape], Numbers[shape + 1], Numbers[shape + 2], Numbers[shape + 3]);

    public (PointF64 From, PointF64 To) GetLine(int shape) => (new(Numbers[shape], Numbers[shape + 1]), new(Numbers[shape + 2], Numbers[shape + 3]));

    /// <summary>Gets which pixels of an image go where. For one that is split, this is the outside.</summary>
    public (RectF64 Source, RectF64 Destination) GetImageRects(int shape) => (GetRect(shape + 4), GetRect(shape));

    /// <summary>Gets the nine parts of an image that is split.</summary>
    public ImageParts GetImageParts(int shape) => new(GetRect(shape + 4), GetRect(shape + 8), Numbers[shape + 12], GetRect(shape));

    /// <summary>Gets the rounded rectangle of a shadow, and the standard deviation of its blur. If this is negative, the outside has the color.</summary>
    public (RoundedRectF64 Source, double Deviation) GetShadow(int shape) => (GetRoundedRect(PictureCommandKind.RoundedRect, shape + 4), Numbers[shape + 16]);

    /// <summary>Gets what a backdrop does.</summary>
    public PictureLayerFilter GetBackdrop(int shape) => new(Numbers[shape + 4], (int)Numbers[shape + 5], null);

    /// <summary>Gets the matrix of a filter that has one.</summary>
    public ColorMatrix GetColorMatrix(in PictureLayerFilter filter) => new(Numbers.Slice(filter.Matrix - 1, ColorMatrix.Length));

    /// <summary>Gets the graph of a layer that has one, and the numbers of its steps.</summary>
    /// <param name="filter">The filter of the layer.</param>
    /// <param name="numbers">Gets the numbers. More can follow.</param>
    public FilterGraph GetFilterGraph(in PictureLayerFilter filter, out ReadOnlySpan<double> numbers)
    {
        var first = filter.FirstNumberOfGraph;
        var graph = (FilterGraph)Objects[(int)Numbers[first]];
        numbers = Numbers.Slice(first + PictureLayerFilter.LengthBeforeGraph, graph.Numbers.Length);
        return graph;
    }

    /// <summary>Gets all that a finished layer can be seen in, with its filter.</summary>
    public RectF64 GetOuterBounds(in PictureLayer layer)
    {
        var filter = layer.Style.Filter;
        return filter.HasGraph ? GetRect(filter.FirstNumberOfGraph + 1) : filter.GetBounds(layer.Bounds);
    }

    /// <summary>
    /// Gets how many pixels beside a pixel a renderer can read for the filter of a layer: to the left and to the right, and up and down. A change of a pixel can
    /// be seen as far away.
    /// </summary>
    /// <param name="layer">The layer.</param>
    /// <param name="matrix">Moves the layer to pixels.</param>
    public Size32 GetReach(in PictureLayer layer, in Matrix3x2F64 matrix) => GetReach(layer.Style.Filter, layer.Bounds, matrix);

    /// <summary>Gets how many pixels beside a pixel a renderer can read for a filter.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="bounds">The bounds of what it changes.</param>
    /// <param name="matrix">Moves both to pixels.</param>
    public Size32 GetReach(in PictureLayerFilter filter, RectF64 bounds, in Matrix3x2F64 matrix)
        => filter.HasGraph ? FilterPlan.GetReach(GetFilterGraph(filter, out var numbers), numbers, matrix, matrix.TransformBounds(bounds).Size) : filter.GetReach(matrix);

    /// <summary>Gets a rectangle, a rounded one or an ellipse, which are all rounded rectangles.</summary>
    public RoundedRectF64 GetRoundedRect(PictureCommandKind kind, int shape)
    {
        var rect = GetRect(shape);
        switch (kind)
        {
            case PictureCommandKind.UniformRoundedRect:
                return new(rect, GetSize(shape + 4));
            case PictureCommandKind.RoundedRect:
                return new(rect, GetSize(shape + 4), GetSize(shape + 6), GetSize(shape + 8), GetSize(shape + 10));
            case PictureCommandKind.Ellipse:
                return new(rect, rect.Size * 0.5);
            default:
                return rect;
        }
    }

    // The recorder cuts the stroke in the picture before a layer can turn or shear it.
    // Transforming its box and that of the clip separately can count dashes outside the layer.
    public Rect32 GetDashView(in PictureCommand command, in Matrix3x2F64 matrix, Rect32 visible)
    {
        if (command.Clip == 0 || matrix.IsAxisAligned)
        {
            return visible;
        }
        var bounds = RectF64.Intersect(GetTransformedBounds(command, Matrix3x2F64.Identity), GetClip(command.Clip).Bounds);
        return Rect32.Intersect(visible, matrix.TransformBounds(bounds).RoundOut());
    }

    /// <summary>Gets a rectangle around all pixels that a command can change, without its clip. It can be infinite.</summary>
    /// <param name="command">The command.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    public RectF64 GetBoundsInPixels(in PictureCommand command, in Matrix3x2F64 matrix)
        => GetTransformedBounds(command, matrix).Inflate(RoomOfGlyphs);

    private RectF64 GetTransformedBounds(in PictureCommand command, in Matrix3x2F64 matrix)
    {
        var transform = GetTransform(command.Transform) * matrix;
        RectF64 bounds;
        switch (command.Kind)
        {
            case PictureCommandKind.Line:
                var (from, to) = GetLine(command.Shape);
                bounds = RectF64.FromPoints(from, to);
                break;
            case PictureCommandKind.Path or PictureCommandKind.PathCopy:
                bounds = GetPath(command.Kind, command.Shape).Bounds;
                break;
            case PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy:
                bounds = GetGlyphBounds(command);
                break;
            case PictureCommandKind.Picture when (((Picture)Objects[command.Shape]).Effects & PictureEffects.ReachesOut) == 0:
                var picture = (Picture)Objects[command.Shape];
                var remaining = MaxShadowVisits;
                if (HasSlantedShadow(picture, transform, ref remaining))
                {
                    goto default;
                }
                bounds = picture.OuterBounds;
                break;
            case PictureCommandKind.Layer when !GetLayer(command).Style.BlendMode.ReachesOut():
                ref readonly var layer = ref GetLayer(command);
                if (TryGetBlendedShadow(layer, out var shadow))
                {
                    return GetTransformedBounds(shadow, transform);
                }
                if (IsOnlyMoved(command) && GetContent(layer).HasSlantedShadow(transform))
                {
                    goto default;
                }
                bounds = GetOuterBounds(layer);
                break;
            case PictureCommandKind.Rect or PictureCommandKind.UniformRoundedRect or PictureCommandKind.RoundedRect or PictureCommandKind.Ellipse
                or PictureCommandKind.Image or PictureCommandKind.ImageInParts or PictureCommandKind.Shadow or PictureCommandKind.Backdrop:
                bounds = GetRect(command.Shape);
                break;
            default:
                return new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
        }
        if (command.Stroke != 0)
        {
            // As the recorder does it: only a path can have corners that are farther from it than half of the width.
            ref readonly var stroke = ref GetStroke(command.Stroke);
            bounds = bounds.Inflate(command.Kind.IsPath() || command.Kind == PictureCommandKind.Line ? stroke.GetReach(hasCorners: command.Kind.IsPath()) : stroke.Width * 0.5);
        }
        if (command.Kind == PictureCommandKind.Shadow && IsSlanted(transform) && transform.TryInvert(out var inverse))
        {
            // The shader adds the blur of a pixel in the space of the shadow. Three standard deviations of it fit in the width of
            // that pixel, which a shear can stretch far beyond the usual two pixels on the way back.
            bounds = bounds.Inflate(new InsetsF64(Math.Abs(inverse.M11) + Math.Abs(inverse.M21), Math.Abs(inverse.M12) + Math.Abs(inverse.M22)));
        }
        return transform.TransformBounds(bounds);
    }

    // A shadow mixed directly with a blend mode has no page that cuts it at the layer's bounds.
    private bool TryGetBlendedShadow(in PictureLayer layer, out PictureCommand shadow)
    {
        shadow = layer.Style.BlendMode != BlendMode.SourceOver && layer.Style.Filter == default && layer.CommandCount == 1
            ? Layers!.Commands[layer.FirstCommand] : default;
        return shadow.Kind == PictureCommandKind.Shadow;
    }

    // Only the axes of a shadow that are not perpendicular can stretch the blur of a pixel beyond the usual room.
    private static bool IsSlanted(in Matrix3x2F64 matrix)
        => !matrix.IsAxisAligned && !(Math.Abs(matrix.M11 * matrix.M21 + matrix.M12 * matrix.M22) <= Math.Abs(matrix.Determinant) * 1e-8);

    // One picture can contain exponentially many copies of another. If the answer costs too much, assume the larger bounds.
    private const int MaxShadowVisits = 4096;

    /// <summary>Whether an outer shadow can reach beyond the recorded bounds and the usual room in pixels.</summary>
    public bool HasSlantedShadow(in Matrix3x2F64 matrix)
    {
        var remaining = MaxShadowVisits;
        return HasSlantedShadow(matrix, ref remaining);
    }

    private bool HasSlantedShadow(in Matrix3x2F64 matrix, ref int remaining)
    {
        if ((Effects & PictureEffects.HasShadow) == 0)
        {
            return false;
        }
        foreach (ref readonly var command in Commands)
        {
            if (command.Kind == PictureCommandKind.Picture)
            {
                if (HasSlantedShadow((Picture)Objects[command.Shape], GetTransform(command.Transform) * matrix, ref remaining))
                {
                    return true;
                }
            }
            else if (command.Kind != PictureCommandKind.Layer)
            {
                if (IsSlantedShadow(command, matrix))
                {
                    return true;
                }
            }
            else if (IsOnlyMoved(command))
            {
                remaining -= GetLayer(command).CommandCount;
                if (remaining < 0 || !RuntimeHelpers.TryEnsureSufficientExecutionStack() || GetContent(GetLayer(command)).HasSlantedShadow(GetTransform(command.Transform) * matrix, ref remaining))
                {
                    return true;
                }
            }
            else if (TryGetBlendedShadow(GetLayer(command), out var shadow) && IsSlantedShadow(shadow, GetTransform(command.Transform) * matrix))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsSlantedShadow(in PictureCommand command, in Matrix3x2F64 matrix)
        => command.Kind == PictureCommandKind.Shadow && IsSlanted(GetTransform(command.Transform) * matrix) && GetShadow(command.Shape).Deviation > 0;

    private static bool HasSlantedShadow(Picture picture, in Matrix3x2F64 transform, ref int remaining)
    {
        // Moves, rotations, reflections and uniform scales keep angles. Only another transform needs a look inside the picture.
        if ((picture.Effects & PictureEffects.HasShadow) == 0 || (transform.M11 == transform.M22 && transform.M12 == -transform.M21)
            || (transform.M11 == -transform.M22 && transform.M12 == transform.M21))
        {
            return picture.HasSlantedShadow;
        }
        var content = picture.Content;
        remaining -= content.Commands.Length;
        return remaining < 0 || !RuntimeHelpers.TryEnsureSufficientExecutionStack() || content.HasSlantedShadow(transform, ref remaining);
    }

    /// <summary>Gets the pixels of a command that its clip shows, at most.</summary>
    /// <param name="command">The command.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="visible">The pixels that can be seen of the picture.</param>
    /// <returns>Whole pixels, if the visible ones are. Two clips that end in the same pixel, one around a layer and one in it, both show a part of it.</returns>
    public RectF64 GetVisible(in PictureCommand command, in Matrix3x2F64 matrix, RectF64 visible)
    {
        if (command.Clip == 0 || GetClip(command.Clip).Bounds is not { IsFinite: true } clip)
        {
            return visible;
        }
        var pixels = matrix.TransformBounds(clip);
        return pixels.IsEmpty ? default : RectF64.Intersect(visible, new(Math.Floor(pixels.Left), Math.Floor(pixels.Top), Math.Ceiling(pixels.Right), Math.Ceiling(pixels.Bottom)));
    }

    private SizeF64 GetSize(int index) => new(Numbers[index], Numbers[index + 1]);
}
