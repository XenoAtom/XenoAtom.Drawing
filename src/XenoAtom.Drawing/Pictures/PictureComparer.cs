// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Finds the pixels where two pictures can differ.</summary>
/// <remarks>
/// It finds commands that are the same in both and have the same order. What a renderer draws for one of them only depends on the command and on the
/// pixels below it. So a pixel can only change where one of the others is, before or after, or where a blur can bring its colors. This gives too many
/// pixels in some cases, such as for a new path with the same points, but never too few.
/// </remarks>
internal sealed class PictureComparer
{
    // A list of commands with more changes counts as a whole.
    private const int MaxChanges = 1 << 10;

    // A picture can draw two copies of another, down to 64 levels.
    private const int MaxVisits = 1 << 20;

    // Layers have no limit of their own. A thread can have too little stack for so many levels, so each one asks for it, too.
    private const int MaxDepth = 128;

    // How far to look for the next command that is the same, and how often in a row without finding one.
    private const int WindowSize = 6;
    private const int MaxMisses = 8;

    // Every device with Vulkan can have a texture of this size. Of a larger image, it can have a smaller copy.
    private const double MaxTextureSize = 4096;

    // An area has no pixels left of 0 or above it, but a blur can bring their colors into the target. So what is in such a layer is moved by this much.
    private const int Way = 1 << 28;

    // The changes in the target, or in the layer that is compared now, and how far this one is moved.
    private PixelArea _area;
    private int _way;
    private int _visitsLeft;

    // The images whose pixels can change, by their Id: of this comparison, and of the one before.
    private UnsafeDictionary<long, LiveImage> _images = new();
    private UnsafeDictionary<long, LiveImage> _lastImages = new();

    /// <summary>Compares two pictures.</summary>
    /// <param name="before">What was drawn.</param>
    /// <param name="after">What will be drawn. Its live images are compared with the pixels that they had when this was called the last time.</param>
    /// <param name="matrix">Moves both to pixels.</param>
    /// <returns>An area with all pixels that can differ.</returns>
    public PixelArea Compare(in PictureContent before, in PictureContent after, in Matrix3x2F64 matrix)
    {
        (_lastImages, _images) = (_images, _lastImages);
        _images.Clear();
        (_area, _way, _visitsLeft) = (PixelArea.Empty, 0, MaxVisits);
        var visible = new Rect32(0, 0, 1 << 30, 1 << 30);
        var isKnown = TryCompare(before, after, matrix, visible, 0) && TryAddBackdrops(after, matrix, visible, 0);
        _lastImages.EnsureCapacity(_images.Count); // Both grow in the same frame
        return isKnown ? _area : PixelArea.Everything;
    }

    // Returns false if all of both contents can differ, or if this takes too long.
    private bool TryCompare(in PictureContent before, in PictureContent after, in Matrix3x2F64 matrix, RectF64 visible, int depth)
    {
        // With other effects, a picture can have another way through a target of its own, which rounds each pixel in another way. The ones that are also
        // in layers only change the look of a layer, which is compared with its style.
        if (depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack() || --_visitsLeft < 0
            || ((before.Effects ^ after.Effects) & ~PictureEffects.AlsoInLayers) != PictureEffects.None)
        {
            return false;
        }

        var pair = new Pair { Before = before, After = after, Matrix = matrix, Visible = visible, Depth = depth, ChangesLeft = MaxChanges };
        var (first, second, firstEnd, secondEnd) = (0, 0, before.Commands.Length, after.Commands.Length);

        // Most changes are in one place, so the start and the end are the same.
        while (first < firstEnd && second < secondEnd && IsSame(ref pair, first, second))
        {
            if (!TryKeep(ref pair, first++, second++))
            {
                return false;
            }
        }
        while (first < firstEnd && second < secondEnd && IsSame(ref pair, firstEnd - 1, secondEnd - 1))
        {
            if (!TryKeep(ref pair, --firstEnd, --secondEnd))
            {
                return false;
            }
        }

        var misses = 0;
        while (first < firstEnd && second < secondEnd)
        {
            if (IsSame(ref pair, first, second))
            {
                misses = 0;
                if (!TryKeep(ref pair, first++, second++))
                {
                    return false;
                }
                continue;
            }

            // When all commands have moved, the search only costs time. The next ones of both are then most likely the same object.
            if (misses >= MaxMisses || !TryFindNext(ref pair, first, firstEnd, second, secondEnd, out var firstCount, out var secondCount))
            {
                misses++;
                (firstCount, secondCount) = (1, 1);
            }
            if (!TryChange(ref pair, first, first + firstCount, second, second + secondCount))
            {
                return false;
            }
            first += firstCount;
            second += secondCount;
        }
        return TryChange(ref pair, first, firstEnd, second, secondEnd);
    }

    // Finds the nearest two commands that are the same, and how many of each side are before them.
    private bool TryFindNext(ref Pair pair, int first, int firstEnd, int second, int secondEnd, out int firstCount, out int secondCount)
    {
        for (var sum = 1; sum <= WindowSize; sum++)
        {
            for (firstCount = 0; firstCount <= sum; firstCount++)
            {
                secondCount = sum - firstCount;
                if (first + firstCount < firstEnd && second + secondCount < secondEnd && IsSame(ref pair, first + firstCount, second + secondCount))
                {
                    return true;
                }
            }
        }
        (firstCount, secondCount) = (0, 0);
        return false;
    }

    // These commands are not the same. But two pictures or two layers at the same place can have most of their content in common.
    private bool TryChange(ref Pair pair, int first, int firstEnd, int second, int secondEnd)
    {
        while (first < firstEnd || second < secondEnd)
        {
            if (--pair.ChangesLeft < 0)
            {
                return false;
            }
            if (first < firstEnd && second < secondEnd)
            {
                ref readonly var before = ref pair.Before.Commands[first];
                ref readonly var after = ref pair.After.Commands[second];
                if (before.Kind is PictureCommandKind.Picture or PictureCommandKind.Layer && HasSamePlace(ref pair, before, after)
                    && (before.Kind == PictureCommandKind.Picture || HasSameLook(pair, pair.Before.GetLayer(before), pair.After.GetLayer(after))))
                {
                    if (!TryCompareContent(ref pair, before, after))
                    {
                        return false;
                    }
                    first++;
                    second++;
                    continue;
                }
            }
            if (first < firstEnd)
            {
                AddBounds(pair, pair.Before, pair.Before.Commands[first++]);
            }
            if (second < secondEnd)
            {
                ref readonly var command = ref pair.After.Commands[second++];
                AddBounds(pair, pair.After, command);
                if (GetLiveImage(pair.After, command) is { } image)
                {
                    GetChanges(image); // From now on, its pixels are known
                }
            }
        }
        return true;
    }

    // These commands are the same, apart from what is in a layer and from the pixels of images.
    private bool TryKeep(ref Pair pair, int first, int second)
    {
        if (--_visitsLeft < 0)
        {
            return false;
        }
        ref readonly var before = ref pair.Before.Commands[first];
        ref readonly var after = ref pair.After.Commands[second];
        if (after.Kind == PictureCommandKind.Layer)
        {
            return TryCompareContent(ref pair, before, after);
        }
        if (!pair.After.HasLiveImages)
        {
            return true;
        }
        if (after.Kind == PictureCommandKind.Picture)
        {
            return !((Picture)pair.After.Objects[after.Shape]).HasLiveImages || TryCompareContent(ref pair, before, after);
        }
        if (GetLiveImage(pair.After, after) is { } image)
        {
            var changes = GetChanges(image);
            if (!changes.IsEmpty)
            {
                if (after.Kind == PictureCommandKind.Image)
                {
                    AddChanges(pair, image, changes, after);
                }
                else
                {
                    AddBounds(pair, pair.After, after);
                }
            }
        }
        return true;
    }

    // Two pictures or two layers with the same place and the same look.
    private bool TryCompareContent(ref Pair pair, in PictureCommand before, in PictureCommand after)
    {
        var visible = GetVisible(pair, pair.After, after);
        if (!visible.IsEmpty)
        {
            var matrix = pair.After.GetTransform(after.Transform) * pair.Matrix;
            var isSame = before.Kind == PictureCommandKind.Layer
                ? TryCompareLayers(pair, pair.Before.GetLayer(before), pair.After.GetLayer(after), matrix, visible)
                : TryCompare(((Picture)pair.Before.Objects[before.Shape]).Content, ((Picture)pair.After.Objects[after.Shape]).Content, matrix, visible, pair.Depth + 1);
            if (!isSame)
            {
                AddBounds(pair, pair.Before, before);
                AddBounds(pair, pair.After, after);
            }
        }
        return _visitsLeft > 0;
    }

    // Compare a layer in an area of its own when a change can also affect other pixels in it.
    private bool TryCompareLayers(in Pair pair, in PictureLayer before, in PictureLayer after, in Matrix3x2F64 matrix, RectF64 visible)
    {
        // A layer cuts a slanted shadow at its bounds. A change at another place can move that cut.
        if (before.Bounds != after.Bounds && (pair.Before.GetContent(before).HasSlantedShadow(matrix) || pair.After.GetContent(after).HasSlantedShadow(matrix)))
        {
            return false;
        }
        var interrupts = after.Style.Effects.InterruptsSamples(after.Style.IsSeamless);
        return interrupts || after.Style.Filter.Deviation > 0 || (after.Style.Effects & PictureEffects.HasBackdrop) != 0
            ? TryCompareInLayer(pair, before, after, matrix, visible, interrupts)
            : TryCompare(pair.Before.GetContent(before), pair.After.GetContent(after), matrix, visible, pair.Depth + 1);
    }

    // Not inlined, so that simple layers do not need its place on the stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryCompareInLayer(in Pair pair, in PictureLayer before, in PictureLayer after, in Matrix3x2F64 transform, RectF64 visible, bool interrupts)
    {
        var first = pair.Before.GetContent(before);
        var second = pair.After.GetContent(after);
        var (filter, depth) = (after.Style.Filter, pair.Depth + 1);
        if (filter.Deviation > 0)
        {
            if (before.Bounds != after.Bounds)
            {
                return false; // The size of a layer decides how it is blurred
            }
            visible = RectF64.Intersect(visible, transform.TransformBounds(after.OuterBounds).Inflate(1));
        }

        var (area, way, move, reach) = (_area, _way, Way - _way, GetReach(filter, transform));
        var inner = visible.Offset(new(move, move)).Inflate(reach);
        if (inner.Left < 0 || inner.Top < 0)
        {
            return false;
        }
        (_area, _way) = (PixelArea.Empty, Way);
        var matrix = transform * Matrix3x2F64.CreateTranslation(move, move);
        var isKnown = visible.IsEmpty || (TryCompare(first, second, matrix, inner, depth) && TryAddBackdrops(second, matrix, inner, depth));
        var changes = _area;
        (_area, _way) = (area, way);
        if (!isKnown || changes.IsEverything || (interrupts && !changes.IsEmpty))
        {
            return false;
        }
        for (var i = 0; i < changes.Count; i++)
        {
            _area = _area.Union(RectF64.Intersect(((RectF64)changes[i]).Inflate(reach).Offset(new(-move, -move)), visible).RoundOut());
        }
        return true;
    }

    // A backdrop shows what is below it, also in other pixels. So the changes until now are changes of the ones above them, in the order in which they are
    // drawn. Those in layers do not count.
    private bool TryAddBackdrops(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, int depth)
    {
        if ((content.Effects & PictureEffects.HasBackdrop) == 0 || _area.IsEmpty)
        {
            return true;
        }
        if (depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return false;
        }
        foreach (ref readonly var command in content.Commands)
        {
            if (--_visitsLeft < 0)
            {
                return false;
            }
            if (command.Kind is not (PictureCommandKind.Picture or PictureCommandKind.Backdrop))
            {
                continue;
            }
            var transform = content.GetTransform(command.Transform) * matrix;
            var inner = content.GetVisible(command, matrix, visible);
            if (command.Kind == PictureCommandKind.Picture)
            {
                if (!TryAddBackdrops(((Picture)content.Objects[command.Shape]).Content, transform, inner, depth + 1))
                {
                    return false;
                }
                continue;
            }
            var (filter, pixels, changes) = (content.GetBackdrop(command.Shape), RectF64.Intersect(content.GetBoundsInPixels(command, matrix), inner), _area);
            var reach = GetReach(filter, transform);
            for (var i = 0; i < changes.Count && filter.Deviation > 0; i++)
            {
                _area = _area.Union(RectF64.Intersect(((RectF64)changes[i]).Inflate(reach), pixels).RoundOut());
            }
        }
        return true;
    }

    private static InsetsF64 GetReach(in PictureLayerFilter filter, in Matrix3x2F64 matrix)
    {
        var reach = filter.GetReach(matrix);
        return new(reach.Width, reach.Height);
    }

    private static bool HasSamePlace(ref Pair pair, in PictureCommand before, in PictureCommand after)
        => before.HasSameValues(after) && HasSameTransform(pair, before.Transform, after.Transform) && HasSameClip(ref pair, before.Clip, after.Clip);

    private static bool HasSameTransform(in Pair pair, int before, int after)
        => before == 0 || after == 0 ? before == after : pair.Before.Transforms[before - 1] == pair.After.Transforms[after - 1];

    private static bool IsSame(ref Pair pair, int first, int second)
    {
        ref readonly var before = ref pair.Before.Commands[first];
        ref readonly var after = ref pair.After.Commands[second];
        if (!HasSamePlace(ref pair, before, after) || !HasSameShape(pair, before.Kind, before.Shape, after.Shape))
        {
            return false;
        }
        if (before.HasSource && !ReferenceEquals(pair.Before.Objects[before.Source], pair.After.Objects[after.Source]))
        {
            return false;
        }
        return before.Stroke == 0 || after.Stroke == 0 ? before.Stroke == after.Stroke : pair.Before.GetStroke(before.Stroke) == pair.After.GetStroke(after.Stroke);
    }

    private static bool HasSameShape(in Pair pair, PictureCommandKind kind, int before, int after)
    {
        switch (kind)
        {
            case PictureCommandKind.Rect or PictureCommandKind.Ellipse or PictureCommandKind.Line:
                return HasSameNumbers(pair, 4);
            case PictureCommandKind.UniformRoundedRect:
                return HasSameNumbers(pair, 6);
            case PictureCommandKind.RoundedRect:
                return HasSameNumbers(pair, 12);
            case PictureCommandKind.Image:
                return HasSameNumbers(pair, 8);
            case PictureCommandKind.ImageInParts:
                return HasSameNumbers(pair, 13);
            case PictureCommandKind.Shadow:
                return HasSameNumbers(pair, 17);
            case PictureCommandKind.Backdrop:
                return HasSameNumbers(pair, 5) && HasSameMatrix(pair, pair.Before.GetBackdrop(before), pair.After.GetBackdrop(after));
            case PictureCommandKind.Path or PictureCommandKind.Glyphs or PictureCommandKind.Picture:
                return ReferenceEquals(pair.Before.Objects[before], pair.After.Objects[after]);
            case PictureCommandKind.Layer:
                // What is in it is compared later. These numbers only tell it from its neighbors.
                ref readonly var first = ref pair.Before.Layers!.Layers.UnsafeGetRefAt(before);
                ref readonly var second = ref pair.After.Layers!.Layers.UnsafeGetRefAt(after);
                return HasSameLook(pair, first, second) && first.CommandCount == second.CommandCount && first.Bounds == second.Bounds;
            default:
                return false;
        }

        bool HasSameNumbers(in Pair pair, int count)
            => MemoryMarshal.Cast<double, long>(pair.Before.Numbers.Slice(before, count)).SequenceEqual(MemoryMarshal.Cast<double, long>(pair.After.Numbers.Slice(after, count)));
    }

    // Whether two layers have the same pixels where their content is the same. The effects say whether there is a pattern against bands, which is in the
    // whole layer or not at all. And a shape that is alone can be mixed with a mode directly, without the layer. This rounds its colors differently.
    private static bool HasSameLook(in Pair pair, in PictureLayer first, in PictureLayer second)
        => HasSameStyle(pair, first.Style, second.Style)
            && (first.Style.BlendMode == BlendMode.SourceOver || first.CommandCount == 1 == (second.CommandCount == 1));

    private static bool HasSameStyle(in Pair pair, in PictureLayerStyle before, in PictureLayerStyle after)
        => before with { Filter = before.Filter with { Matrix = 0 } } == after with { Filter = after.Filter with { Matrix = 0 } } && HasSameMatrix(pair, before.Filter, after.Filter);

    private static bool HasSameMatrix(in Pair pair, in PictureLayerFilter before, in PictureLayerFilter after)
        => before.Matrix == 0 || after.Matrix == 0 ? before.Matrix == after.Matrix : pair.Before.GetColorMatrix(before) == pair.After.GetColorMatrix(after);

    // Commands that follow each other often have the same clip.
    private static bool HasSameClip(ref Pair pair, int before, int after)
    {
        if (before == 0 || after == 0)
        {
            return before == after;
        }
        if ((before, after) != (pair.FirstClip, pair.SecondClip))
        {
            (pair.FirstClip, pair.SecondClip, pair.HasSameClip) = (before, after, Compare(pair, before, after));
        }
        return pair.HasSameClip;

        static bool Compare(in Pair pair, int before, int after)
        {
            while (before != 0 && after != 0)
            {
                ref readonly var first = ref pair.Before.GetClip(before);
                ref readonly var second = ref pair.After.GetClip(after);
                if (first.Bounds.IsEmpty || second.Bounds.IsEmpty)
                {
                    // Nothing can be seen through it, and it may have no shape.
                    return first.Bounds.IsEmpty && second.Bounds.IsEmpty;
                }
                if (first.Kind != second.Kind)
                {
                    return false;
                }
                // One that hides nothing has no shape either.
                if (first.Kind != PictureClipKind.None && (first.ShapeKind != second.ShapeKind || first.FillRule != second.FillRule
                    || !HasSameTransform(pair, first.Transform, second.Transform) || !HasSameShape(pair, first.ShapeKind, first.Shape, second.Shape)))
                {
                    return false;
                }
                (before, after) = (first.Parent, second.Parent);
            }
            return before == after;
        }
    }

    private void AddBounds(in Pair pair, in PictureContent content, in PictureCommand command)
    {
        var visible = GetVisible(pair, content, command);
        if (!visible.IsEmpty)
        {
            _area = _area.Union(RectF64.Intersect(content.GetBoundsInPixels(command, pair.Matrix), visible).RoundOut());
        }
    }

    private static RectF64 GetVisible(in Pair pair, in PictureContent content, in PictureCommand command) => content.GetVisible(command, pair.Matrix, pair.Visible);

    private static ImageSource? GetLiveImage(in PictureContent content, in PictureCommand command)
    {
        if (!command.HasSource)
        {
            return null;
        }
        var image = command.IsImage ? content.GetImage(command) : (content.GetSource(command) as ImagePattern)?.Image;
        return image is { IsLive: true } ? image : null;
    }

    // The pixels of an image that changed since the last comparison.
    private Rect32 GetChanges(ImageSource image)
    {
        ref var live = ref _images.GetValueRefOrAddDefault(image.Id, out var exists);
        if (!exists)
        {
            _lastImages.TryGetValue(image.Id, out live);
            live.Changes = image.GetChangesSince(ref live.Revision);
        }
        return live.Changes;
    }

    // The place where some pixels of an image are drawn, with all that a filter mixes with them.
    private void AddChanges(in Pair pair, ImageSource image, Rect32 changes, in PictureCommand command)
    {
        var (source, destination) = pair.After.GetImageRects(command.Shape);
        var (scaleX, scaleY) = (destination.Width / source.Width, destination.Height / source.Height);
        var matrix = new Matrix3x2F64(scaleX, 0, 0, scaleY, destination.Left - source.Left * scaleX, destination.Top - source.Top * scaleY)
            * pair.After.GetTransform(command.Transform) * pair.Matrix;
        if (!matrix.TryInvert(out var inverse))
        {
            AddBounds(pair, pair.After, command);
            return;
        }

        // How many pixels of the image are in one of the target, at most. A smaller copy of the image can have pixels twice as large, and four times for
        // a size that is not a power of two. A filter mixes two of them on each side of a place, and rounds to whole ones.
        var scale = Math.Max(1, Math.Sqrt(inverse.M11 * inverse.M11 + inverse.M12 * inverse.M12 + inverse.M21 * inverse.M21 + inverse.M22 * inverse.M22));
        scale = Math.Max(scale, Math.Max(image.Size.Width, image.Size.Height) / MaxTextureSize);
        var area = RectF64.Intersect(((RectF64)changes).Inflate(12 * scale), source);
        var visible = GetVisible(pair, pair.After, command);
        if (!area.IsEmpty && !visible.IsEmpty)
        {
            _area = _area.Union(RectF64.Intersect(matrix.TransformBounds(area).Inflate(PictureContent.RoomOfGlyphs), visible).RoundOut());
        }
    }

    // Two lists of commands with what they need.
    private ref struct Pair
    {
        public required PictureContent Before;
        public required PictureContent After;
        public required Matrix3x2F64 Matrix;

        /// <summary>The pixels that can be seen, at most.</summary>
        public required RectF64 Visible;

        public required int Depth;
        public required int ChangesLeft;

        /// <summary>The clips that were compared last, and the result.</summary>
        public int FirstClip;
        public int SecondClip;
        public bool HasSameClip;
    }

    private struct LiveImage
    {
        public long Revision;
        public Rect32 Changes;
    }
}
