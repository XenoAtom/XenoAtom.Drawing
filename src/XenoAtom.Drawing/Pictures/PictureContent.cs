// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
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

    /// <summary>
    /// Several paths, only for a clip, which shows what one of them covers: their number, and then 4 numbers for each, its index, its kind, its
    /// <see cref="FillRule"/> and the index of its matrix. The clip has no matrix. Its tiles use EvenOdd only if all paths do.
    /// </summary>
    Paths,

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
    /// A blurred shadow has 17 numbers for drawing, the bounds, the rounded rectangle and the standard deviation.
    /// For an inner shadow the deviation is negative and three more numbers keep the offset and spread for reading.
    /// </summary>
    Shadow,

    /// <summary>
    /// A filter for what is below, which has neither a color nor a stroke: 6 numbers, a rectangle around what changes, the standard deviation of a blur,
    /// and the index of a matrix or of a graph as in <see cref="PictureLayerFilter"/>. A clip around it has its shape. The result of a graph is drawn over what is
    /// below, and the one of the short form replaces it.
    /// </summary>
    Backdrop,

    /// <summary>
    /// The same with a graph, for what is below the layer that this command is in: its <see cref="LayerOptions.BackdropFilter"/>. It is always the first command
    /// of the layer. If the layer is no group, it is not there, and this is a <see cref="Backdrop"/>.
    /// </summary>
    BackdropOfLayer,

    /// <summary>A flat picture shown with perspective: an index in <see cref="PicturePlanes"/>.</summary>
    Plane,

    /// <summary>A 3D space whose child planes are sorted by depth and cut where they intersect: an index in <see cref="PicturePlanes.Spaces"/>.</summary>
    Space,
}

internal static class PictureCommandKinds
{
    /// <summary>Gets whether a shape is a path: an object, or a copy.</summary>
    public static bool IsPath(this PictureCommandKind kind) => kind is PictureCommandKind.Path or PictureCommandKind.PathCopy;

    /// <summary>Gets whether it draws what other commands have recorded.</summary>
    public static bool HasCommands(this PictureCommandKind kind) => kind is PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space;
}

/// <summary>One call of a recorder.</summary>
internal readonly struct PictureCommand
{
    // The kind in the lowest 5 bits, then the rule, the filter or the options of glyphs.
    private const uint FlagTint = 1 << 9;
    private const uint FlagReadsBesideSource = 1 << 10;
    private const uint FlagMaxHeadroom = 1 << 11;

    private readonly uint _kind;

    private const uint IsGray = 1 << 5, IsExact = 1 << 6;

    public readonly int Shape;
    public readonly int Stroke;
    public readonly int Transform;
    public readonly int Clip;

    // A float has all integers of this length. Three of them have a limit.
    private const int BitsOfWork = 21;
    private const long MaskOfWork = (1 << BitsOfWork) - 1;

    // A picture with a limit has this bit in its index, so nobody finds it by accident: a renderer has to leave a part of the frame for what comes after it.
    private const int LimitedShape = int.MinValue;

    // Not a Color, which is aligned like a vector and would leave a gap. A negative alpha marks a paint with a source: it is the opacity, and
    // the bits of the first number are the index of the source. A picture has its limit in the first three numbers.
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
        _kind = (uint)kind | ((uint)(fillRule == FillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero) << 5);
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
    /// as <see cref="ImageFilter.LinearMipmap"/>. If it has a tint, the four numbers of this color come after the ones of the shape, followed by an optional maximum headroom.
    /// </summary>
    public PictureCommand(PictureCommandKind kind, ImageFilter filter, bool hasTint, bool readsBesideSource, int shape, int transform, int clip, int image, float opacity, bool hasMaxHeadroom = false)
        : this(kind, FillRule.NonZero, shape, 0, transform, clip, image, opacity)
        => _kind |= (uint)(filter is > ImageFilter.LinearMipmap and <= ImageFilter.Pixelated ? filter : ImageFilter.LinearMipmap) << 5
            | (hasTint ? FlagTint : 0) | (readsBesideSource ? FlagReadsBesideSource : 0) | (hasMaxHeadroom ? FlagMaxHeadroom : 0);

    /// <summary>Creates a command that draws a layer: its index, its opacity, its matrix, and the clip around it.</summary>
    public PictureCommand(int layer, float opacity, int transform, int clip)
        : this(PictureCommandKind.Layer, FillRule.NonZero, layer, 0, transform, clip, Color.FromLinear(new(0, 0, 0, opacity)))
    {
    }

    /// <summary>Creates a command that draws a picture.</summary>
    /// <param name="picture">The index of the picture among the objects.</param>
    /// <param name="maxWork">Its <see cref="MaxWork"/>.</param>
    /// <param name="transform">The index of its matrix, starting with 1, or 0 for the identity.</param>
    /// <param name="clip">The index of its clip, starting with 1, or 0 for none.</param>
    public PictureCommand(int picture, long maxWork, int transform, int clip)
        : this(PictureCommandKind.Picture, FillRule.NonZero, maxWork > 0 ? picture | LimitedShape : picture, 0, transform, clip, default(Color))
        => _color = new(maxWork & MaskOfWork, (maxWork >> BitsOfWork) & MaskOfWork, maxWork >> (2 * BitsOfWork), 0);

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

    private PictureCommand(in PictureCommand command, int shape, int stroke, int objects, int transform, int clip)
        : this(command, command._color.W, transform, clip)
    {
        Shape = shape;
        Stroke = stroke;
        if (command.HasSource)
        {
            _color.X = BitConverter.Int32BitsToSingle(command.Source + objects);
        }
    }

    public PictureCommandKind Kind => (PictureCommandKind)(_kind & 0x1F);

    /// <summary>Whether this draws glyphs, from an object or from a copy: see <see cref="PictureContent.GetRun"/>.</summary>
    public bool HasGlyphs => Kind is PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy;

    /// <summary>Whether a layer with only this command looks the same as the command with the opacity of the layer. Glyphs can overlap.</summary>
    public bool CanHaveOpacityOfLayer => !HasGlyphs && Kind is not (PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer or PictureCommandKind.Plane or PictureCommandKind.Space);

    public FillRule FillRule => (FillRule)(_kind >> 5);

    /// <summary>Whether this draws an image. Then <see cref="Source"/> is an <see cref="ImageSource"/>, and there is no rule and no stroke.</summary>
    public bool IsImage => Kind is PictureCommandKind.Image or PictureCommandKind.ImageInParts;

    /// <summary>The filter of an image.</summary>
    public ImageFilter Filter => (ImageFilter)(_kind >> 5 & 0xF);

    /// <summary>Whether all pixels of an image get one color.</summary>
    public bool HasTint => (_kind & FlagTint) != 0;

    /// <summary>Whether the filter of an image can read the pixels around its source.</summary>
    public bool ReadsBesideSource => (_kind & FlagReadsBesideSource) != 0;

    /// <summary>Whether the image draw specifies a maximum headroom.</summary>
    public bool HasMaxHeadroom => (_kind & FlagMaxHeadroom) != 0;

    /// <summary>How glyphs are drawn.</summary>
    public GlyphOptions GlyphOptions => new() { IsGray = (_kind & IsGray) != 0, IsExact = (_kind & IsExact) != 0 };

    /// <summary>Whether the paint has a source. Then it has no color.</summary>
    public bool HasSource => _color.W < 0;

    /// <summary>The color of the paint, if it has no source.</summary>
    public Color Color => Color.FromLinear(_color);

    /// <summary>The index of the source in the objects of the picture, if there is one.</summary>
    public int Source => BitConverter.SingleToInt32Bits(_color.X);

    /// <summary>What a picture may cost at most, or 0 without a limit. Only for a <see cref="PictureCommandKind.Picture"/>.</summary>
    public long MaxWork => (long)_color.X | ((long)_color.Y << BitsOfWork) | ((long)_color.Z << (2 * BitsOfWork));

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

    /// <summary>Gets the index of a picture with a limit.</summary>
    /// <param name="shape">The <see cref="Shape"/> of the command.</param>
    /// <param name="index">The index among the objects.</param>
    /// <returns>Whether it is one that is not cut.</returns>
    public static bool TryGetIndexOfLimited(int shape, out int index)
    {
        index = shape & ~LimitedShape;
        return shape < LimitedShape / 2; // The complement of an index is close to 0
    }

    /// <summary>Gets the same command for a picture, a layer or a plane that is cut.</summary>
    /// <param name="index">The complement of its index in <see cref="PictureLayers.Cuts"/>.</param>
    public PictureCommand WithCut(int index) => new(this, _kind, index);

    /// <summary>Gets the same command with another kind that needs the same numbers.</summary>
    public PictureCommand WithKind(PictureCommandKind kind) => new(this, (uint)kind);

    /// <summary>Gets the same command with another clip.</summary>
    /// <param name="clip">The index of the clip, starting with 1, or 0 for none.</param>
    public PictureCommand WithClip(int clip) => new(this, _color.W, Transform, clip);

    /// <summary>Gets the same command for the lists of another recorder.</summary>
    /// <param name="shape">The new <see cref="Shape"/>.</param>
    /// <param name="stroke">The new <see cref="Stroke"/>.</param>
    /// <param name="objects">What to add to the index of its source, if it has one.</param>
    /// <param name="transform">The index of the matrix, starting with 1, or 0 for the identity.</param>
    /// <param name="clip">The index of the clip, starting with 1, or 0 for none.</param>
    public PictureCommand WithIndices(int shape, int stroke, int objects, int transform, int clip) => new(this, shape, stroke, objects, transform, clip);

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

    /// <summary>Gets whether a renderer needs the edges of its shape. For another one, it has a formula.</summary>
    public bool HasEdges => ShapeKind.IsPath() || ShapeKind == PictureCommandKind.Paths || Kind == PictureClipKind.Outside;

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

    /// <summary>Gets whether two lists have the same clips with the same indices.</summary>
    public static bool AreSame(ReadOnlySpan<PictureClip> first, ReadOnlySpan<PictureClip> second)
    {
        if (first.Length != second.Length)
        {
            return false;
        }
        for (var i = 0; i < first.Length; i++)
        {
            ref readonly var clip = ref first[i];
            ref readonly var other = ref second[i];
            if (clip.Bounds != other.Bounds || clip.Kind != other.Kind || clip.ShapeKind != other.ShapeKind || clip.Shape != other.Shape || clip.FillRule != other.FillRule
                || clip.Transform != other.Transform || clip.Parent != other.Parent)
            {
                return false;
            }
        }
        return true;
    }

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
    /// How many pixels a renderer can change around the bounds of glyphs, at most: rounding, the fit and the subpixels change less than two. This is also enough
    /// for the clips in a painting, unless a matrix slants the text by more than 45 degrees: a recorder does not know which glyphs are paintings.
    /// </summary>
    public const int RoomOfGlyphs = 2;

    public required ReadOnlySpan<PictureCommand> Commands { get; init; }
    public required ReadOnlySpan<double> Numbers { get; init; }
    public required ReadOnlySpan<Matrix3x2F64> Transforms { get; init; }
    public required ReadOnlySpan<PictureClip> Clips { get; init; }
    public required ReadOnlySpan<Stroke> Strokes { get; init; }
    public required ReadOnlySpan<object> Objects { get; init; }

    /// <summary>The finished picture that has all these lists, or null for a recorder.</summary>
    public Picture? Owner { get; init; }

    /// <summary>The layers, or null for a finished picture without one.</summary>
    public required PictureLayers? Layers { get; init; }

    /// <summary>What is in it, and what it does with the pixels below it.</summary>
    public required PictureEffects Effects { get; init; }

    /// <summary>How far outside of its bounds, and of the ones of its clips, pixels can change.</summary>
    public required ClipReach ClipReach { get; init; }

    /// <summary>Whether it can have an image, also in a pattern, and in the pictures and the layers in it.</summary>
    public required bool HasImages { get; init; }

    /// <summary>The same for an image whose pixels change.</summary>
    public required bool HasLiveImages { get; init; }

    /// <summary>
    /// Whether it is what is in a layer that <see cref="IsOnlyMoved(in PictureCommand, BlendSpace)"/>. Then a <see cref="PictureCommandKind.BackdropOfLayer"/> in it
    /// is a <see cref="PictureCommandKind.Backdrop"/>. The recorder does the same if it knows that there will be no layer.
    /// </summary>
    public bool HasNoLayer { get; init; }

    /// <summary>Gets the paths that a recorder has copied, or null for a finished picture.</summary>
    public PicturePaths? Paths => Layers?.Paths;

    /// <summary>Gets the picture that a command draws.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Picture GetPicture(in PictureCommand command) => GetPicture(command.Shape);

    /// <summary>Gets a picture that a command draws.</summary>
    /// <param name="index">The <see cref="PictureCommand.Shape"/> of the command.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Picture GetPicture(int index)
    {
        // The test of the index that a list needs anyway also finds the rare ones, whose index is negative
        var objects = Objects;
        return (uint)index < (uint)objects.Length ? (Picture)objects[index] : GetRarePicture(index);
    }

    /// <summary>Gets the picture that a command draws, unless it has a limit of its own or is cut. Then ask <see cref="GetPicture(in PictureCommand)"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetPlainPicture(in PictureCommand command, [NotNullWhen(true)] out Picture? picture)
    {
        var objects = Objects;
        var index = command.Shape;
        if ((uint)index < (uint)objects.Length)
        {
            picture = (Picture)objects[index];
            return true;
        }
        picture = null;
        return false;
    }

    // One with a limit is among the objects. One that is cut has the complement of its index in another list.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Picture GetRarePicture(int index) => PictureCommand.TryGetIndexOfLimited(index, out var limited) ? (Picture)Objects[limited] : Layers!.Cuts!.Pictures[~index];

    /// <summary>Gets the layer that a command draws.</summary>
    public ref readonly PictureLayer GetLayer(in PictureCommand command) => ref GetLayer(command.Shape);

    /// <summary>Gets a layer.</summary>
    /// <param name="index">Its index in <see cref="PictureLayers.Layers"/>, or the complement of the one in <see cref="PictureLayers.Cuts"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly PictureLayer GetLayer(int index) => ref index >= 0 ? ref Layers!.Layers.UnsafeGetRefAt(index) : ref Layers!.Cuts!.Layers.UnsafeGetRefAt(~index);

    /// <summary>Gets the plane that a command draws.</summary>
    public ref readonly PicturePlane GetPlane(scoped in PictureCommand command)
        => ref command.Shape >= 0 ? ref Layers!.Planes!.Planes.UnsafeGetRefAt(command.Shape) : ref Layers!.Cuts!.Planes.UnsafeGetRefAt(~command.Shape);

    /// <summary>Gets the inner layer of a plane.</summary>
    public ref readonly PictureLayer GetPlaneLayer(scoped in PicturePlane plane) => ref GetLayer(plane.LayerIndex);

    /// <summary>Gets the space that a command draws.</summary>
    public ref readonly PictureSpace GetSpace(scoped in PictureCommand command) => ref Layers!.Planes!.Spaces.UnsafeGetRefAt(command.Shape);

    /// <summary>Gets the backing layer of a space, which holds its commands and clips.</summary>
    public ref readonly PictureLayer GetSpaceLayer(scoped in PictureSpace space) => ref Layers!.Layers.UnsafeGetRefAt(space.LayerIndex);

    /// <summary>Gets the recorded child descriptors of a space in recording order.</summary>
    public ReadOnlySpan<PictureSpaceChild> GetSpaceChildren(scoped in PictureSpace space)
        => Layers!.Planes!.SpaceChildren.AsSpan().Slice(space.FirstChild, space.ChildCount);

    /// <summary>Gets the content slice of an implicit flat child of a space, with only the clips used by that run.</summary>
    public PictureContent GetSpaceChildContent(scoped in PictureSpace space, scoped in PictureSpaceChild child)
    {
        ref readonly var layer = ref GetSpaceLayer(space);
        return this with
        {
            Commands = Layers!.Commands.AsSpan().Slice(layer.FirstCommand + child.FirstCommand, child.CommandCount),
            Clips = child.ClipCount == 0 ? default : Layers.Clips.AsSpan().Slice(layer.FirstClip + layer.ClipCount + child.FirstClip, child.ClipCount),
            Effects = child.Effects,
            ClipReach = child.ClipReach,
        };
    }

    /// <summary>Gets a rectangle around all pixels that a space can change, without its outer clip.</summary>
    public RectF64 GetSpaceBoundsInPixels(scoped in PictureSpace space, in Matrix3x2F64 matrix)
    {
        var spaceContent = GetContent(GetSpaceLayer(space));
        var children = GetSpaceChildren(space);
        var bounds = default(RectF64);
        for (var i = 0; i < children.Length; i++)
        {
            ref readonly var child = ref children[i];
            RectF64 childBounds;
            if (child.IsExplicitPlane)
            {
                ref readonly var cmd = ref spaceContent.Commands[child.FirstCommand];
                ref readonly var plane = ref GetPlane(cmd);
                ref readonly var planeLayer = ref GetPlaneLayer(plane);
                childBounds = PlaneMath.GetProjectedBoundsInPixels(planeLayer.Bounds, planeLayer.ClipReach, plane.Transform, matrix, plane.Options);
                if (cmd.Clip != 0)
                {
                    childBounds = spaceContent.GetVisible(cmd, matrix, childBounds);
                }
            }
            else
            {
                childBounds = child.Effects.GetPixels(child.ClipReach.GetPixels(child.Bounds, matrix));
            }
            if (!childBounds.IsEmpty)
            {
                bounds = bounds.IsEmpty ? childBounds : RectF64.Union(bounds, childBounds);
            }
        }
        return bounds;
    }

    /// <summary>
    /// Gets whether the shapes in a layer go directly to what is around it, because it only has a matrix or sharp edges for them. Without these, the recorder
    /// makes no layer of it.
    /// </summary>
    public bool IsOnlyMoved(in PictureCommand command) => command.Opacity >= 1 && GetLayer(command).Style is { HasSharpEdges: true } or { ChangesNothing: true };

    /// <summary>Gets the same for a renderer, which knows what is mixed around the layer.</summary>
    public bool IsOnlyMoved(in PictureCommand command, BlendSpace around)
    {
        ref readonly var layer = ref GetLayer(command);
        return command.Opacity >= 1 && (layer.Style.HasSharpEdges || layer.Style.ChangesNothingIn(around));
    }

    /// <summary>Gets whether <see cref="IsOnlyMoved(in PictureCommand, BlendSpace)"/> is true for some space around the layer.</summary>
    public bool CanBeOnlyMoved(in PictureCommand command) => IsOnlyMoved(command, GetLayer(command).Style.BlendSpace ?? BlendSpace.Linear);

    /// <summary>Gets what is in a layer, as if it was a picture.</summary>
    public PictureContent GetContent(scoped in PictureLayer layer) => GetContent(layer, layer.Style.Effects, hasNoLayer: false);

    /// <summary>Gets the same for a layer that <see cref="IsOnlyMoved(in PictureCommand, BlendSpace)"/>.</summary>
    public PictureContent GetContentWithoutLayer(scoped in PictureLayer layer) => GetContent(layer, layer.Style.Effects, hasNoLayer: true);

    /// <summary>
    /// Gets the same for a layer that can be closed: one with a filter or with another space than the one around it. A backdrop in it never sees what is below, whatever its
    /// options say: the recorder does not know the space around it.
    /// </summary>
    public PictureContent GetContent(scoped in PictureLayer layer, bool isClosed)
        => GetContent(layer, isClosed ? layer.Style.Effects & ~PictureEffects.IsOpen : layer.Style.Effects, hasNoLayer: false);

    // One copy and not several: the methods that go down the layers keep it on the stack.
    private PictureContent GetContent(scoped in PictureLayer layer, PictureEffects effects, bool hasNoLayer) => this with
    {
        Commands = GetCommands(layer),
        Clips = Layers!.Clips.AsSpan().Slice(layer.FirstClip, layer.ClipCount),
        Effects = effects,
        ClipReach = layer.ClipReach,
        HasNoLayer = hasNoLayer,
    };

    private ReadOnlySpan<PictureCommand> GetCommands(scoped in PictureLayer layer)
        => layer.FirstCommand >= 0 ? Layers!.Commands.AsSpan().Slice(layer.FirstCommand, layer.CommandCount) : Layers!.Cuts!.Commands.AsSpan().Slice(~layer.FirstCommand, layer.CommandCount);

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

    /// <summary>Gets how many shapes a clip has: 1, except for <see cref="PictureCommandKind.Paths"/>.</summary>
    public int GetPathCount(in PictureClip clip) => clip.ShapeKind == PictureCommandKind.Paths ? (int)Numbers[clip.Shape] : 1;

    /// <summary>Gets one of several <see cref="PictureCommandKind.Paths"/>, and its matrix to the space of the picture.</summary>
    /// <param name="shape">The index of their first number.</param>
    /// <param name="index">Which one.</param>
    public (PicturePath Path, FillRule FillRule, Matrix3x2F64 Transform) GetPath(int shape, int index)
    {
        var numbers = Numbers.Slice(shape + 1 + index * 4, 4);
        return (GetPath((PictureCommandKind)numbers[1], (int)numbers[0]), (FillRule)numbers[2], GetTransform((int)numbers[3]));
    }

    /// <summary>Gets what has the colors of a command, if its paint has a source.</summary>
    public PaintSource GetSource(in PictureCommand command) => (PaintSource)Objects[command.Source];

    /// <summary>Gets the one color that a paint has for <see cref="GlyphColor.IsTextColor"/>, with its opacity.</summary>
    public Color GetTextColor(in PictureCommand command)
        => command.HasSource ? (GetSource(command) is Gradient gradient ? gradient.FirstColor : Colors.Black).WithAlpha(command.Opacity) : command.Color;

    /// <summary>Gets the image that a command draws.</summary>
    public ImageSource GetImage(in PictureCommand command) => (ImageSource)Objects[command.Source];

    /// <summary>Gets whether nothing can be seen through a pixel that the command covers.</summary>
    public bool IsOpaque(in PictureCommand command)
        => command.Opacity >= 1 && (!command.HasSource || (command.IsImage ? IsOpaqueImage(command) : GetSource(command).IsOpaque));

    // Keep the tint out of the test for every shape.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsOpaqueImage(in PictureCommand command) => GetImage(command).IsOpaque && (!command.HasTint || GetTint(command).A >= 1);

    public RectF64 GetRect(int shape) => new(Numbers[shape], Numbers[shape + 1], Numbers[shape + 2], Numbers[shape + 3]);

    public (PointF64 From, PointF64 To) GetLine(int shape) => (new(Numbers[shape], Numbers[shape + 1]), new(Numbers[shape + 2], Numbers[shape + 3]));

    /// <summary>Gets which pixels of an image go where. For one that is split, this is the outside.</summary>
    public (RectF64 Source, RectF64 Destination) GetImageRects(int shape) => (GetRect(shape + 4), GetRect(shape));

    /// <summary>Gets the numbers of an image: its shape, its tint if it has one, and its maximum headroom if it has one.</summary>
    public ReadOnlySpan<double> GetNumbersOfImage(in PictureCommand command)
        => Numbers.Slice(command.Shape, GetCountOfImage(command) + (command.HasTint ? 4 : 0) + (command.HasMaxHeadroom ? 1 : 0));

    /// <summary>Gets the color that all pixels of an image get, in linear light. The command has one.</summary>
    public Color GetTint(in PictureCommand command)
    {
        var numbers = Numbers.Slice(command.Shape + GetCountOfImage(command), 4);
        return Color.FromLinear((float)numbers[0], (float)numbers[1], (float)numbers[2], (float)numbers[3]);
    }

    /// <summary>Gets the maximum headroom of an image command, or <c>null</c> when unset.</summary>
    public double? GetMaxHeadroom(in PictureCommand command)
        => command.HasMaxHeadroom ? Numbers[command.Shape + GetCountOfImage(command) + (command.HasTint ? 4 : 0)] : null;

    private static int GetCountOfImage(in PictureCommand command) => command.Kind == PictureCommandKind.Image ? 8 : 13;

    /// <summary>Gets the nine parts of an image that is split.</summary>
    public ImageParts GetImageParts(int shape) => new(GetRect(shape + 4), GetRect(shape + 8), Numbers[shape + 12], GetRect(shape));

    /// <summary>Gets the rounded rectangle of a shadow, and the standard deviation of its blur. If this is negative, the outside has the color.</summary>
    public (RoundedRectF64 Source, double Deviation) GetShadow(int shape) => (GetRoundedRect(PictureCommandKind.RoundedRect, shape + 4), Numbers[shape + 16]);

    /// <summary>Gets what a backdrop does.</summary>
    public PictureLayerFilter GetBackdrop(int shape)
    {
        var qualityCode = (int)Numbers[shape + 6];
        return new(Numbers[shape + 4], (int)Numbers[shape + 5], null)
        {
            BlurQuality = qualityCode == 0 ? null : (BlurQuality)(qualityCode - 1),
        };
    }

    /// <summary>Gets the command that has the <see cref="LayerOptions.BackdropFilter"/> of a layer.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="backdrop">Gets the command.</param>
    /// <returns>Whether the layer has one.</returns>
    public bool TryGetBackdropOfLayer(in PictureLayer layer, out PictureCommand backdrop)
    {
        backdrop = layer.CommandCount > 0 ? GetCommands(layer)[0] : default;
        return layer.CommandCount > 0 && backdrop.Kind == PictureCommandKind.BackdropOfLayer;
    }

    /// <summary>Gets the matrix of a filter that has one.</summary>
    public ColorMatrix GetColorMatrix(in PictureLayerFilter filter) => new(Numbers.Slice(filter.Matrix - 1, ColorMatrix.Length));

    /// <summary>Gets the graph of a layer that has one, and the numbers of its steps.</summary>
    /// <param name="filter">The filter of the layer.</param>
    /// <param name="numbers">Gets the numbers. More can follow.</param>
    public FilterGraph GetFilterGraph(scoped in PictureLayerFilter filter, out ReadOnlySpan<double> numbers)
    {
        var first = filter.FirstNumberOfGraph;
        var graph = (FilterGraph)Objects[(int)Numbers[first]];
        numbers = Numbers.Slice(first + PictureLayerFilter.LengthBeforeGraph, graph.Numbers.Length);
        return graph;
    }

    /// <summary>Gets the graph of a command that draws something with one: the filter of a layer, or a backdrop.</summary>
    /// <param name="command">The command.</param>
    /// <returns>The graph, or null without one that has a <see cref="PictureFilter"/>.</returns>
    public FilterGraph? GetGraphWithPictures(in PictureCommand command) => command.Kind < PictureCommandKind.Layer ? null : FindGraphWithPictures(command);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private FilterGraph? FindGraphWithPictures(in PictureCommand command)
    {
        var filter = command.Kind switch
        {
            PictureCommandKind.Layer => GetLayer(command).Style.Filter,
            PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer => GetBackdrop(command.Shape),
            _ => default,
        };
        return filter.HasGraph && GetFilterGraph(filter, out _) is { Pictures.IsEmpty: false } graph ? graph : null;
    }

    /// <summary>Gets all that a finished layer can be seen in, with its filter.</summary>
    public RectF64 GetOuterBounds(in PictureLayer layer)
    {
        var filter = layer.Style.Filter;
        return filter.HasGraph ? GetRect(filter.FirstNumberOfGraph + 1) : filter.GetBounds(layer.Bounds);
    }

    /// <summary>Gets what is in this picture because of a layer.</summary>
    public PictureEffects GetOuterEffects(in PictureLayer layer)
    {
        var style = layer.Style;
        return style.OuterEffects | (style.Filter.HasGraph && GetFilterGraph(style.Filter, out _).LeavesBounds ? PictureEffects.LeavesBounds : PictureEffects.None);
    }

    /// <summary>
    /// Gets how many pixels beside a pixel a renderer can read for the filter of a layer: to the left and to the right, and up and down. A change of a pixel can
    /// be seen as far away.
    /// </summary>
    /// <param name="layer">The layer.</param>
    /// <param name="matrix">Moves the layer to pixels.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public Size32 GetReach(in PictureLayer layer, in Matrix3x2F64 matrix, BlurQuality? blurQuality = BlurQuality.Exact)
        => GetReach(layer.Style.Filter, layer.Bounds, layer.ClipReach, layer.Style.Effects, matrix, blurQuality);

    /// <summary>Gets how many pixels beside a pixel a renderer can read for a filter.</summary>
    /// <param name="filter">The filter.</param>
    /// <param name="bounds">The bounds of what it changes.</param>
    /// <param name="clipReach">How far outside of them its pixels can be.</param>
    /// <param name="effects">What is in that.</param>
    /// <param name="matrix">Moves both to pixels.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public Size32 GetReach(in PictureLayerFilter filter, RectF64 bounds, ClipReach clipReach, PictureEffects effects, in Matrix3x2F64 matrix, BlurQuality? blurQuality = BlurQuality.Exact)
        => filter.HasGraph ? FilterPlan.GetReach(GetFilterGraph(filter, out var numbers), numbers, matrix, bounds, clipReach, effects, blurQuality) : filter.GetReach(matrix, blurQuality);

    /// <summary>Gets how many pixels beside a pixel a renderer can read for a backdrop. There are none for one that only changes single colors.</summary>
    /// <param name="command">The command of the backdrop.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public Size32 GetReachOfBackdrop(in PictureCommand command, in Matrix3x2F64 matrix, BlurQuality? blurQuality = BlurQuality.Exact)
    {
        var filter = GetBackdrop(command.Shape);
        return filter.HasGraph ? FilterPlan.GetReachOfBackdrop(GetFilterGraph(filter, out var numbers), numbers, matrix, matrix.TransformBounds(GetRect(command.Shape)), blurQuality) : filter.GetReach(matrix, blurQuality);
    }

    /// <summary>
    /// Gets how many pixels beside a pixel of a finished layer a renderer can read below it for its <see cref="LayerOptions.BackdropFilter"/>. A change of a pixel
    /// there can be seen as far away.
    /// </summary>
    /// <param name="layer">The layer.</param>
    /// <param name="backdrop">The command of the backdrop.</param>
    /// <param name="matrix">Moves the layer to pixels.</param>
    /// <param name="blurQuality">The blur quality of the frame, or <see langword="null"/> for the upper bound across all qualities.</param>
    public Size32 GetReachBelow(in PictureLayer layer, in PictureCommand backdrop, in Matrix3x2F64 matrix, BlurQuality? blurQuality = BlurQuality.Exact)
    {
        // The backdrop can get larger pixels because the content of the layer has some. Each of them reads less far than the filter of the layer.
        var (reach, reachOfLayer) = (GetReachOfBackdrop(backdrop, matrix, blurQuality), GetReach(layer, matrix, blurQuality));
        return new(reach.Width + 2 * reachOfLayer.Width, reach.Height + 2 * reachOfLayer.Height);
    }

    /// <summary>Gets the pixels of a finished layer that can show something of what lies below it, because of its <see cref="LayerOptions.BackdropFilter"/>.</summary>
    /// <inheritdoc cref="GetReachBelow"/>
    public RectF64 GetPixelsWithBackdrop(in PictureLayer layer, in PictureCommand backdrop, in Matrix3x2F64 matrix, BlurQuality? blurQuality = BlurQuality.Exact)
    {
        var reach = GetReach(layer, matrix, blurQuality);
        return matrix.TransformBounds(GetRect(backdrop.Shape)).Inflate(new InsetsF64(reach.Width + 1, reach.Height + 1));
    }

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

    /// <summary>Gets a rectangle around a shape or its stroke, in the space of the shape.</summary>
    /// <param name="command">A command that draws a shape, an image, a shadow or a backdrop.</param>
    public RectF64 GetBoundsOfShape(in PictureCommand command)
    {
        RectF64 bounds;
        if (command.Kind == PictureCommandKind.Line)
        {
            var (from, to) = GetLine(command.Shape);
            bounds = RectF64.FromPoints(from, to);
        }
        else
        {
            bounds = command.Kind.IsPath() ? GetPath(command.Kind, command.Shape).Bounds : GetRect(command.Shape);
        }
        if (command.Stroke == 0)
        {
            return bounds;
        }

        // Use the same reach as the recorder, including the caps of dashes.
        ref readonly var stroke = ref GetStroke(command.Stroke);
        return bounds.Inflate(command.Kind.IsPath() || command.Kind == PictureCommandKind.Line ? stroke.GetReach(hasCorners: command.Kind.IsPath()) : stroke.GetShapeReach());
    }

    // The recorder cuts the stroke in the picture before a layer can turn or shear it.
    // Transforming its box and that of the clip separately can count dashes outside the layer.
    // A clip in an outer picture is already in pixels here. Under a shear, a change to the outer layer's bounds
    // can still move a contour across the dash limit.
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
        RectF64 bounds;
        switch (command.Kind)
        {
            case PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy:
                bounds = GetGlyphBounds(command);
                break;
            case PictureCommandKind.Picture when (GetPicture(command).Effects & PictureEffects.ReachesOut) == 0:
                return GetPicture(command).GetBoundsInPixels(GetTransform(command.Transform) * matrix);
            case PictureCommandKind.Layer when !GetLayer(command).Style.ReachesOut:
                return GetBoundsInPixels(GetLayer(command), GetTransform(command.Transform) * matrix);
            case PictureCommandKind.Plane:
                ref readonly var plane = ref GetPlane(command);
                return PlaneMath.GetProjectedBoundsInPixels(GetPlaneLayer(plane).Bounds, GetPlaneLayer(plane).ClipReach, plane.Transform, GetTransform(command.Transform) * matrix, plane.Options);
            case PictureCommandKind.Space:
                return GetSpaceBoundsInPixels(GetSpace(command), GetTransform(command.Transform) * matrix);
            case PictureCommandKind.Rect or PictureCommandKind.UniformRoundedRect or PictureCommandKind.RoundedRect or PictureCommandKind.Ellipse
                or PictureCommandKind.Line or PictureCommandKind.Path or PictureCommandKind.PathCopy
                or PictureCommandKind.Image or PictureCommandKind.ImageInParts or PictureCommandKind.Shadow or PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                bounds = GetBoundsOfShape(command);
                break;
            default:
                return new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);
        }
        return (GetTransform(command.Transform) * matrix).TransformBounds(bounds);
    }

    /// <summary>Gets a rectangle around all pixels that a finished layer can change, with its filter, unless its mode reaches out.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="matrix">Moves the layer to pixels.</param>
    public RectF64 GetBoundsInPixels(in PictureLayer layer, in Matrix3x2F64 matrix)
        => GetOuterEffects(layer).GetPixels(layer.ClipReach.GetPixels(GetOuterBounds(layer), matrix));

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
        var pixels = ClipReach.GetPixels(clip, matrix); // The clips around it have cut its bounds too
        return pixels.IsEmpty ? default : RectF64.Intersect(visible, new(Math.Floor(pixels.Left), Math.Floor(pixels.Top), Math.Ceiling(pixels.Right), Math.Ceiling(pixels.Bottom)));
    }

    /// <summary>Gets the pixels that this recording can change. An empty source can still erase its whole clip.</summary>
    public PixelArea GetWrites(in Matrix3x2F64 matrix, Rect32 view)
    {
        if (!matrix.IsFinite)
        {
            return PixelArea.Empty;
        }
        var area = PixelArea.Empty;
        foreach (ref readonly var command in Commands)
        {
            var visible = GetVisible(command, matrix, view);
            var pixels = RectF64.Intersect(GetBoundsInPixels(command, matrix), visible).RoundOut();
            area = area.Union(pixels);
            if (area.Count == 1 && area[0] == view)
            {
                break;
            }
        }
        return area;
    }

    private SizeF64 GetSize(int index) => new(Numbers[index], Numbers[index + 1]);
}
