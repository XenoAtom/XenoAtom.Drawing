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
/// pixels in some cases, such as for a new object with the same glyphs, but never too few.
/// </remarks>
internal sealed class PictureComparer : ILiveImageVisitor
{
    // A list of commands with more changes counts as a whole.
    private const int MaxChanges = 1 << 10;

    // A picture can draw two copies of another, down to 64 levels.
    private const int MaxVisits = 1 << 20;

    // A million points or glyphs take 16 to 20 MB on each side. Each part of a clip counts too, even if the paths are the same object.
    private const int MaxPoints = 1 << 20;

    // Layers have no limit of their own. A thread can have too little stack for so many levels, so each one asks for it, too.
    private const int MaxDepth = 128;

    // How far to look for the next command that is the same, and how often in a row without finding one.
    private const int WindowSize = 6;
    private const int MaxMisses = 8;

    // Every device with Vulkan can have a texture of this size. A larger image can be drawn from a smaller copy. If this one is enlarged, Reach is still enough:
    // its pixels have at most 1/1,250 of the longer side of the image, see ImageCache.
    private const double MaxTextureSize = 4096;

    // How far a pixel of an image can be seen in it, in pixels of the target or of the image, whichever are larger
    private const double Reach = 12;

    // An area has no pixels left of 0 or above it, but a blur can bring their colors into the target. So what is in such a layer is moved by this much.
    private const int Way = 1 << 28;

    // The changes in the target, or in the layer that is compared now, and how far this one is moved.
    private PixelArea _area;
    private int _way;
    private int _visitsLeft;
    private int _pointsLeft;

    // The images whose pixels can change, by their Id: of this comparison, and of the one before.
    private UnsafeDictionary<long, LiveImage> _images = new();
    private UnsafeDictionary<long, LiveImage> _lastImages = new();

    // One for each search that is open: an image that is found can be a picture, with steps of filters that need another one.
    private UnsafeList<LiveImageFinder> _finders = new();
    private int _finderCount;

    // Whether there is a picture or a layer with such images in it that was not compared.
    private bool _hasUnreadImages;

    // Whether the finder has seen an image with other pixels than before.
    private bool _hasChangedImage;

    // Whether things that nobody sees but that have a price count too.
    private bool _comparesPrices;

    // The blur quality of the frame being compared.
    private BlurQuality _blurQuality;

    private readonly FrameSlots _ownSlots = new();

    public PictureComparer() => Slots = _ownSlots;

    /// <summary>
    /// Gets whether the pictures are drawn without a GPU: with the <see cref="ImageSource.FallbackBitmap"/> of what only a GPU can read, which never changes,
    /// whatever the image says of its own pixels.
    /// </summary>
    public bool DrawsFallbacks { get; init; }

    /// <summary>Gets what the slots showed when they were compared the last time, if this did not get the table of a frame.</summary>
    public FrameSlots Slots { get; private set; }

    /// <summary>Compares two pictures.</summary>
    /// <param name="before">What was drawn.</param>
    /// <param name="after">What will be drawn. Its live images are compared with the pixels that they had when this was called the last time.</param>
    /// <param name="matrix">Moves both to pixels.</param>
    /// <param name="slots">The table of the frame, if this is a part of one that has it already. Otherwise, the slots are read again.</param>
    /// <param name="blurQuality">The blur quality of the frame.</param>
    /// <returns>An area with all pixels that can differ.</returns>
    public PixelArea Compare(in PictureContent before, in PictureContent after, in Matrix3x2F64 matrix, FrameSlots? slots = null, BlurQuality blurQuality = BlurQuality.Exact)
    {
        _blurQuality = blurQuality;
        Begin(slots);
        try
        {
            var visible = new Rect32(0, 0, 1 << 30, 1 << 30);
            var isKnown = TryCompare(before, after, matrix, visible, 0) && TryAddBackdrops(after, matrix, visible, 0);
            if (!isKnown || _hasUnreadImages)
            {
                FindImages(after);
            }
            EndImages();
            return isKnown ? _area : PixelArea.Everything;
        }
        catch
        {
            _ownSlots.Clear(); // Nobody uses them now, and they would keep their contents until the next comparison
            throw;
        }
        finally
        {
            Slots = _ownSlots; // The one of a frame would keep its images alive
        }
    }

    /// <summary>
    /// Gets whether two pictures have the same commands, so that a limit for the work cuts both at the same place. Also what nobody can see has a price. An image only
    /// has one where it can be seen, and <see cref="Compare"/> finds its changes there.
    /// </summary>
    /// <param name="before">What was drawn.</param>
    /// <param name="after">What will be drawn.</param>
    public bool HasSameWork(in PictureContent before, in PictureContent after)
    {
        (_visitsLeft, _pointsLeft, _comparesPrices) = (MaxVisits, MaxPoints, true);
        var isSame = HasSameCommands(before, after, 0, checkImages: false);
        _comparesPrices = false;
        return isSame;
    }

    /// <summary>Reads the live images of a picture without a comparison. The next one then finds what has changed since now.</summary>
    /// <param name="content">What will be drawn.</param>
    public void Read(in PictureContent content)
    {
        Begin(null);
        try
        {
            FindImages(content);
            EndImages();
        }
        catch
        {
            _ownSlots.Clear();
            throw;
        }
    }

    void ILiveImageVisitor.Visit(ImageSource image, bool needsAllPixels) => _hasChangedImage |= !GetChanges(image, needsAllPixels).IsEmpty;

    private void FindImages(in PictureContent content)
    {
        var visitsLeft = int.MaxValue;
        TryFindImages(content, ref visitsLeft);
    }

    private bool TryFindImages(in PictureContent content, ref int visitsLeft)
    {
        if (_finderCount == _finders.Count)
        {
            _finders.Add(new());
        }
        var finder = _finders[_finderCount++];
        try
        {
            finder.Cancellation = Slots.Cancellation;
            return finder.TryFind(content, this, ref visitsLeft);
        }
        finally
        {
            finder.Cancellation = null;
            _finderCount--;
        }
    }

    private void Begin(FrameSlots? slots)
    {
        (_area, _way, _visitsLeft, _pointsLeft, _hasUnreadImages) = (PixelArea.Empty, 0, MaxVisits, MaxPoints, false);
        (_lastImages, _images) = (_images, _lastImages);
        _images.Clear();
        _ownSlots.Clear();
        Slots = slots ?? _ownSlots;
    }

    // Both tables grow in the same frame.
    private void EndImages() => _lastImages.EnsureCapacity(_images.Count);

    // Returns false if all of both contents can differ, or if this takes too long.
    private bool TryCompare(in PictureContent before, in PictureContent after, in Matrix3x2F64 matrix, RectF64 visible, int depth)
    {
        // With other effects, a picture can have another way through a target of its own, which rounds each pixel in another way. The ones that are also
        // in layers only change the look of a layer, which is compared with its style.
        if (depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack() || !TryVisit()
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
                if (LiveImageFinder.GetImage(pair.After, command) is { } image)
                {
                    GetChanges(image, needsAllPixels: command.Kind != PictureCommandKind.Image); // From now on, its pixels are known
                }
                _hasUnreadImages |= HasLiveImagesInside(pair.After, command);
            }
        }
        return true;
    }

    private bool TryVisit()
    {
        if ((_visitsLeft & (FrameCancellation.Interval - 1)) == 0)
        {
            Slots.Cancellation?.Check();
        }
        return --_visitsLeft >= 0;
    }

    // These commands are the same, apart from what is in a layer and from the pixels of images.
    private bool TryKeep(ref Pair pair, int first, int second)
    {
        if (!TryVisit())
        {
            return false;
        }
        ref readonly var before = ref pair.Before.Commands[first];
        ref readonly var after = ref pair.After.Commands[second];
        if (after.Kind == PictureCommandKind.Layer)
        {
            return TryCompareContent(ref pair, before, after);
        }
        if (after.Kind == PictureCommandKind.Plane)
        {
            return TryComparePlane(ref pair, before, after);
        }
        if (after.Kind == PictureCommandKind.Space)
        {
            return TryCompareSpace(ref pair, before, after);
        }
        if (!pair.After.HasLiveImages)
        {
            return true;
        }
        if (after.Kind == PictureCommandKind.Picture)
        {
            return !pair.After.GetPicture(after).HasLiveImages || TryCompareContent(ref pair, before, after);
        }
        if (pair.After.GetGraphWithPictures(after) is { } graph && HasChangedImage(graph))
        {
            AddBounds(pair, pair.After, after);
        }
        if (LiveImageFinder.GetImage(pair.After, after) is { } image)
        {
            var changes = GetChanges(image, needsAllPixels: after.Kind != PictureCommandKind.Image);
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
                : TryCompare(pair.Before.GetPicture(before).Content, pair.After.GetPicture(after).Content, matrix, visible, pair.Depth + 1);
            if (!isSame)
            {
                AddBounds(pair, pair.Before, before);
                AddBounds(pair, pair.After, after);
                _hasUnreadImages |= HasLiveImagesInside(pair.After, after);
            }
        }
        else
        {
            _hasUnreadImages |= HasLiveImagesInside(pair.After, after);
        }
        return _visitsLeft > 0;
    }

    private static bool HasLiveImagesInside(in PictureContent content, in PictureCommand command) => command.Kind switch
    {
        PictureCommandKind.Picture => content.GetPicture(command).HasLiveImages,
        PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space or PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer => content.HasLiveImages,
        _ => false,
    };

    // Two spaces with identical child count, kinds, matrices, options, content bounds, and clips: compare each child individually so
    // only a plane whose interior changed is redrawn. Any structural/geometric change dirties the whole space before and after.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryCompareSpace(ref Pair pair, in PictureCommand before, in PictureCommand after)
    {
        var visible = GetVisible(pair, pair.After, after);
        if (visible.IsEmpty)
        {
            _hasUnreadImages |= pair.After.HasLiveImages;
            return _visitsLeft > 0;
        }

        ref readonly var spaceBefore = ref pair.Before.GetSpace(before);
        ref readonly var spaceAfter = ref pair.After.GetSpace(after);
        ref readonly var layerBefore = ref pair.Before.GetSpaceLayer(spaceBefore);
        ref readonly var layerAfter = ref pair.After.GetSpaceLayer(spaceAfter);
        var spaceContentBefore = pair.Before.GetContent(layerBefore);
        var spaceContentAfter = pair.After.GetContent(layerAfter);
        var spaceMatrix = pair.After.GetTransform(after.Transform) * pair.Matrix;
        var spacePair = new Pair
        {
            Before = spaceContentBefore,
            After = spaceContentAfter,
            Matrix = spaceMatrix,
            Visible = visible,
            Depth = pair.Depth + 1,
            ChangesLeft = MaxChanges,
        };

        var childrenBefore = pair.Before.GetSpaceChildren(spaceBefore);
        var childrenAfter = pair.After.GetSpaceChildren(spaceAfter);
        for (var i = 0; i < childrenAfter.Length; i++)
        {
            ref readonly var childBefore = ref childrenBefore[i];
            ref readonly var childAfter = ref childrenAfter[i];
            if (childAfter.IsExplicitPlane)
            {
                if (!TryComparePlane(ref spacePair, spaceContentBefore.Commands[childBefore.FirstCommand], spaceContentAfter.Commands[childAfter.FirstCommand]))
                {
                    return false;
                }
            }
            else
            {
                var first = pair.Before.GetSpaceChildContent(spaceBefore, childBefore);
                var second = pair.After.GetSpaceChildContent(spaceAfter, childAfter);
                var isSame = TryCompare(first, second, spaceMatrix, visible, pair.Depth + 1)
                    && TryAddBackdrops(second, spaceMatrix, visible, pair.Depth + 1);
                if (!isSame)
                {
                    var childPixelsBefore = childBefore.Effects.GetPixels(childBefore.ClipReach.GetPixels(childBefore.Bounds, spaceMatrix));
                    var childPixelsAfter = childAfter.Effects.GetPixels(childAfter.ClipReach.GetPixels(childAfter.Bounds, spaceMatrix));
                    _area = _area.Union(RectF64.Intersect(childPixelsBefore, visible).RoundOut());
                    _area = _area.Union(RectF64.Intersect(childPixelsAfter, visible).RoundOut());
                    _hasUnreadImages |= second.HasLiveImages;
                }
            }
        }
        return _visitsLeft > 0;
    }

    private bool HasSameSpaceStructure(in Pair pair, int before, int after)
    {
        ref readonly var spaceBefore = ref pair.Before.Layers!.Planes!.Spaces.UnsafeGetRefAt(before);
        ref readonly var spaceAfter = ref pair.After.Layers!.Planes!.Spaces.UnsafeGetRefAt(after);
        if (spaceBefore.ChildCount != spaceAfter.ChildCount)
        {
            return false;
        }
        ref readonly var layerBefore = ref pair.Before.GetSpaceLayer(spaceBefore);
        ref readonly var layerAfter = ref pair.After.GetSpaceLayer(spaceAfter);
        var spaceContentBefore = pair.Before.GetContent(layerBefore);
        var spaceContentAfter = pair.After.GetContent(layerAfter);
        var spacePair = new Pair
        {
            Before = spaceContentBefore,
            After = spaceContentAfter,
            Matrix = pair.Matrix,
            Visible = pair.Visible,
            Depth = pair.Depth + 1,
            ChangesLeft = pair.ChangesLeft,
        };
        var childrenBefore = pair.Before.GetSpaceChildren(spaceBefore);
        var childrenAfter = pair.After.GetSpaceChildren(spaceAfter);
        for (var i = 0; i < childrenAfter.Length; i++)
        {
            ref readonly var childBefore = ref childrenBefore[i];
            ref readonly var childAfter = ref childrenAfter[i];
            if (childBefore.IsExplicitPlane != childAfter.IsExplicitPlane)
            {
                return false;
            }
            if (childAfter.IsExplicitPlane)
            {
                ref readonly var cmdBefore = ref spaceContentBefore.Commands[childBefore.FirstCommand];
                ref readonly var cmdAfter = ref spaceContentAfter.Commands[childAfter.FirstCommand];
                if (!HasSameClip(ref spacePair, cmdBefore.Clip, cmdAfter.Clip))
                {
                    return false;
                }
                ref readonly var planeBefore = ref pair.Before.GetPlane(cmdBefore);
                ref readonly var planeAfter = ref pair.After.GetPlane(cmdAfter);
                ref readonly var planeLayerBefore = ref pair.Before.GetPlaneLayer(planeBefore);
                ref readonly var planeLayerAfter = ref pair.After.GetPlaneLayer(planeAfter);
                if (planeBefore.Transform != planeAfter.Transform
                    || planeBefore.Options != planeAfter.Options
                    || planeLayerBefore.Bounds != planeLayerAfter.Bounds
                    || planeLayerBefore.ClipReach != planeLayerAfter.ClipReach
                    || planeLayerBefore.Style.Effects != planeLayerAfter.Style.Effects)
                {
                    return false;
                }
            }
            else
            {
                if (childBefore.Bounds != childAfter.Bounds
                    || childBefore.ClipReach != childAfter.ClipReach
                    || childBefore.Effects != childAfter.Effects)
                {
                    return false;
                }
            }
        }
        return true;
    }

    // Two planes with the same transform, options, local bounds, and clip reach. Any change inside dirties the plane's projected bounds.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryComparePlane(ref Pair pair, in PictureCommand before, in PictureCommand after)
    {
        var visible = GetVisible(pair, pair.After, after);
        if (visible.IsEmpty)
        {
            _hasUnreadImages |= pair.After.HasLiveImages;
            return _visitsLeft > 0;
        }

        ref readonly var planeBefore = ref pair.Before.GetPlane(before);
        ref readonly var planeAfter = ref pair.After.GetPlane(after);
        ref readonly var layerBefore = ref pair.Before.GetPlaneLayer(planeBefore);
        ref readonly var layerAfter = ref pair.After.GetPlaneLayer(planeAfter);

        var first = pair.Before.GetContent(layerBefore);
        var second = pair.After.GetContent(layerAfter);
        if (!HasSameCommands(first, second, pair.Depth + 1, second.HasLiveImages))
        {
            AddBounds(pair, pair.Before, before);
            AddBounds(pair, pair.After, after);
            _hasUnreadImages |= pair.After.HasLiveImages;
        }
        return _visitsLeft > 0;
    }

    // Compare a layer in an area of its own when a change can also affect other pixels in it.
    private bool TryCompareLayers(in Pair pair, in PictureLayer before, in PictureLayer after, in Matrix3x2F64 matrix, RectF64 visible)
    {
        if (after.Style.HasSharpEdges)
        {
            return TryCompare(pair.Before.GetContent(before), pair.After.GetContent(after), matrix, visible, pair.Depth + 1); // As in a picture
        }
        var interrupts = after.Style.Effects.InterruptsSamples(after.Style.IsSeamless);
        return interrupts || after.Style.Filter is { Deviation: > 0 } or { HasGraph: true } || (after.Style.Effects & PictureEffects.HasBackdrop) != 0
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
        if (filter.Deviation > 0 || filter.HasGraph)
        {
            if (before.Bounds != after.Bounds || before.ClipReach != after.ClipReach)
            {
                return false; // The size of a layer decides how it is blurred
            }
            visible = RectF64.Intersect(visible, pair.After.GetBoundsInPixels(after, transform).Inflate(1));
            if (filter.HasGraph && HasChangedImage(pair.After.GetFilterGraph(filter, out _)))
            {
                return false;
            }
        }

        var (area, way, move, reach) = (_area, _way, Way - _way, ToInsets(pair.After.GetReach(after, transform, _blurQuality)));
        var inner = visible.Offset(new(move, move)).Inflate(reach);
        if (inner.Left < 0 || inner.Top < 0)
        {
            // The filter reads farther than the pixels in which changes can be found
            return HasSameImages(second) && HasSameCommands(first, second, depth, false);
        }
        (_area, _way) = (PixelArea.Empty, Way);
        var matrix = transform * Matrix3x2F64.CreateTranslation(move, move);
        _hasUnreadImages |= visible.IsEmpty && second.HasLiveImages;
        var isKnown = visible.IsEmpty || (TryCompare(first, second, matrix, inner, depth) && TryAddBackdrops(second, matrix, inner, depth));
        var changes = _area;
        (_area, _way) = (area, way);
        if (!isKnown || changes.IsEverything || (interrupts && !changes.IsEmpty))
        {
            return false;
        }
        _area = Add(_area, changes, reach, -move, visible);
        return true;
    }

    private bool HasSameImages(in PictureContent content)
    {
        var saved = _hasChangedImage;
        _hasChangedImage = false;
        var unchanged = !content.HasLiveImages || (TryFindImages(content, ref _visitsLeft) && !_hasChangedImage);
        _hasChangedImage = saved;
        return unchanged;
    }

    // The page scale depends on the target and its limits. A guessed scale can miss a change beside
    // an image crop or round away a tiny clip. Check the images of a plane in the same walk as its commands.
    private bool HasSameCommands(in PictureContent before, in PictureContent after, int depth, bool checkImages)
    {
        if (depth >= MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack() || before.Commands.Length != after.Commands.Length
            || before.Effects != after.Effects || before.ClipReach != after.ClipReach)
        {
            return false;
        }
        var pair = new Pair { Before = before, After = after, Matrix = default, Visible = default, Depth = depth, ChangesLeft = 0 };
        if (_comparesPrices && !HasSameClipTable(pair))
        {
            return false;
        }
        for (var i = 0; i < after.Commands.Length; i++)
        {
            if (!TryVisit())
            {
                return false;
            }
            ref readonly var command = ref after.Commands[i];
            if (command.Kind == PictureCommandKind.Picture && HasSamePlace(ref pair, before.Commands[i], command))
            {
                var left = before.GetPicture(before.Commands[i]);
                var right = after.GetPicture(command);
                if (ReferenceEquals(left, right) ? checkImages && !HasSameImages(right.Content)
                    : !HasSameCommands(left.Content, right.Content, depth + 1, checkImages && right.HasLiveImages))
                {
                    return false;
                }
                continue;
            }
            if (!IsSame(ref pair, i, i)
                || (command.Kind is PictureCommandKind.Layer or PictureCommandKind.Plane
                    && !HasSameCommands(Child(before, i), Child(after, i), depth + 1, checkImages))
                || (command.Kind == PictureCommandKind.Space
                    && !HasSameSpaceCommands(before, after, before.Commands[i], command, depth + 1, checkImages)))
            {
                return false;
            }
            if (checkImages && ((after.GetGraphWithPictures(command) is { } graph && HasChangedImage(graph))
                || (LiveImageFinder.GetImage(after, command) is { } image && !GetChanges(image, command.Kind != PictureCommandKind.Image).IsEmpty)))
            {
                return false;
            }
        }
        return true;

        static PictureContent Child(PictureContent content, int index)
        {
            ref readonly var command = ref content.Commands[index];
            return content.GetContent(command.Kind == PictureCommandKind.Layer ? content.GetLayer(command) : content.GetPlaneLayer(content.GetPlane(command)));
        }
    }

    private bool HasSameSpaceCommands(in PictureContent before, in PictureContent after, in PictureCommand cmdBefore, in PictureCommand cmdAfter, int depth, bool checkImages)
    {
        ref readonly var spaceBefore = ref before.GetSpace(cmdBefore);
        ref readonly var spaceAfter = ref after.GetSpace(cmdAfter);
        var spaceContentBefore = before.GetContent(before.GetSpaceLayer(spaceBefore));
        var spaceContentAfter = after.GetContent(after.GetSpaceLayer(spaceAfter));
        var childrenBefore = before.GetSpaceChildren(spaceBefore);
        var childrenAfter = after.GetSpaceChildren(spaceAfter);
        for (var i = 0; i < childrenAfter.Length; i++)
        {
            ref readonly var childBefore = ref childrenBefore[i];
            ref readonly var childAfter = ref childrenAfter[i];
            PictureContent first, second;
            if (childAfter.IsExplicitPlane)
            {
                ref readonly var planeBefore = ref spaceContentBefore.GetPlane(spaceContentBefore.Commands[childBefore.FirstCommand]);
                ref readonly var planeAfter = ref spaceContentAfter.GetPlane(spaceContentAfter.Commands[childAfter.FirstCommand]);
                first = spaceContentBefore.GetContent(spaceContentBefore.GetPlaneLayer(planeBefore));
                second = spaceContentAfter.GetContent(spaceContentAfter.GetPlaneLayer(planeAfter));
            }
            else
            {
                first = before.GetSpaceChildContent(spaceBefore, childBefore);
                second = after.GetSpaceChildContent(spaceAfter, childAfter);
            }
            if (!HasSameCommands(first, second, depth, checkImages))
            {
                return false;
            }
        }
        return true;
    }

    // Whether an image has other pixels in a picture that a step of a filter draws. The filter can show it anywhere, so all of it changes then.
    private bool HasChangedImage(FilterGraph graph)
    {
        if (!graph.HasLiveImages)
        {
            return false;
        }
        var before = _hasChangedImage; // Of a search that has found the picture with this step
        _hasChangedImage = false;
        foreach (var picture in graph.Pictures)
        {
            // The same picture can be in many filters. Without an answer, all of the layer changes, and the images are read at the end.
            if (picture.HasLiveImages && !TryFindImages(picture.Content, ref _visitsLeft))
            {
                _hasChangedImage = _hasUnreadImages = true;
                break;
            }
        }
        var result = _hasChangedImage;
        _hasChangedImage = before;
        return result;
    }

    // Adds the changes that can be seen farther away, in pixels that can be at another place.
    private static PixelArea Add(PixelArea area, in PixelArea changes, InsetsF64 reach, int move, RectF64 visible)
    {
        for (var i = 0; i < changes.Count; i++)
        {
            area = area.Union(RectF64.Intersect(((RectF64)changes[i]).Inflate(reach).Offset(new(move, move)), visible).RoundOut());
        }
        return area;
    }

    // A backdrop shows what is below it, also in other pixels. So the changes until now are changes of the ones above them, in the order in which they are
    // drawn. Of the ones in a layer, only its own backdrop shows something of that, and the ones above it there show what it does. In an open layer, all do.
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
            if (!TryVisit())
            {
                return false;
            }
            var backdrop = default(PictureCommand);
            var isOpen = command.Kind == PictureCommandKind.Layer && content.GetLayer(command).Style is { IsOpen: true } or { HasSharpEdges: true };
            if (command.Kind is not (PictureCommandKind.Picture or PictureCommandKind.Backdrop) && !isOpen
                && !(command.Kind == PictureCommandKind.Layer && content.TryGetBackdropOfLayer(content.GetLayer(command), out backdrop)))
            {
                continue;
            }
            var transform = content.GetTransform(command.Transform) * matrix;
            var inner = content.GetVisible(command, matrix, visible);
            if (command.Kind == PictureCommandKind.Picture || isOpen)
            {
                if (!TryAddBackdrops(isOpen ? content.GetContent(content.GetLayer(command)) : content.GetPicture(command).Content, transform, inner, depth + 1))
                {
                    return false;
                }
                continue;
            }
            var pixels = RectF64.Intersect(content.GetBoundsInPixels(command, matrix), inner);
            if (command.Kind == PictureCommandKind.Layer)
            {
                if (!pixels.IsEmpty && !TryAddBackdropOfLayer(content, content.GetLayer(command), backdrop, transform, pixels, depth))
                {
                    return false;
                }
            }
            else if (content.GetReachOfBackdrop(command, transform, _blurQuality) is var reach && reach != default)
            {
                _area = Add(_area, _area, ToInsets(reach), 0, pixels);
            }
        }
        return true;
    }

    // The backdrop of a layer is the lowest part of its content. So the other backdrops there show a change of it too, and the filter of the layer brings all that
    // farther.
    private bool TryAddBackdropOfLayer(in PictureContent content, in PictureLayer layer, in PictureCommand backdrop, in Matrix3x2F64 transform, RectF64 visible, int depth)
    {
        var (area, way, move, reach, reachBelow) = (_area, _way, Way - _way, content.GetReach(layer, transform, _blurQuality), content.GetReachOfBackdrop(backdrop, transform, _blurQuality));
        var inner = visible.Offset(new(move, move)).Inflate(ToInsets(reach));
        if (inner.Left < 0 || inner.Top < 0)
        {
            return false;
        }

        // The backdrop can get larger pixels because the content of the layer has some. Each of them reads less far than the filter of the layer.
        var matrix = transform * Matrix3x2F64.CreateTranslation(move, move);
        var pixels = RectF64.Intersect(matrix.TransformBounds(content.GetRect(backdrop.Shape)).Inflate(ToInsets(reach)).Inflate(1), inner);
        (_area, _way) = (Add(PixelArea.Empty, area, ToInsets(reachBelow + reach), move, pixels), Way);
        var isKnown = TryAddBackdrops(content.GetContent(layer), matrix, inner, depth + 1);
        var changes = _area;
        (_area, _way) = (area, way);
        _area = Add(_area, changes, ToInsets(reach), -move, visible);
        return isKnown;
    }

    private static InsetsF64 ToInsets(Size32 reach) => new(reach.Width, reach.Height);

    private bool HasSamePlace(ref Pair pair, in PictureCommand before, in PictureCommand after)
        => before.HasSameValues(after) && HasSameTransform(pair, before.Transform, after.Transform) && HasSameClip(ref pair, before.Clip, after.Clip);

    private static bool HasSameTransform(in Pair pair, int before, int after)
        => before == 0 || after == 0 ? before == after : pair.Before.Transforms[before - 1] == pair.After.Transforms[after - 1];

    private bool IsSame(ref Pair pair, int first, int second)
    {
        ref readonly var before = ref pair.Before.Commands[first];
        ref readonly var after = ref pair.After.Commands[second];
        if (!HasSamePlace(ref pair, before, after)
            || !(before.HasGlyphs ? HasSameGlyphs(pair, before, after)
                : before.IsImage ? HasSameBits(pair.Before.GetNumbersOfImage(before), pair.After.GetNumbersOfImage(after))
                : HasSameShape(pair, before.Kind, before.Shape, after.Kind, after.Shape)))
        {
            return false;
        }
        if (before.HasSource && !ReferenceEquals(pair.Before.Objects[before.Source], pair.After.Objects[after.Source]))
        {
            return false;
        }
        return before.Stroke == 0 || after.Stroke == 0 ? before.Stroke == after.Stroke : pair.Before.GetStroke(before.Stroke) == pair.After.GetStroke(after.Stroke);
    }

    private bool HasSameGlyphs(in Pair pair, in PictureCommand before, in PictureCommand after)
        => pair.Before.GetRun(before).HasSameContent(pair.After.GetRun(after), ref _pointsLeft);

    private bool HasSameShape(in Pair pair, PictureCommandKind kind, int before, PictureCommandKind kindAfter, int after)
    {
        if (kind.IsPath() && kindAfter.IsPath())
        {
            return pair.Before.GetPath(kind, before).HasSameContent(pair.After.GetPath(kindAfter, after), ref _pointsLeft);
        }
        if (kind != kindAfter)
        {
            return false;
        }
        switch (kind)
        {
            case PictureCommandKind.Rect or PictureCommandKind.Ellipse or PictureCommandKind.Line:
                return HasSameNumbers(pair, 4);
            case PictureCommandKind.UniformRoundedRect:
                return HasSameNumbers(pair, 6);
            case PictureCommandKind.RoundedRect:
                return HasSameNumbers(pair, 12);
            case PictureCommandKind.Paths:
                return HasSamePaths(pair, before, after);
            case PictureCommandKind.Shadow:
                return HasSameNumbers(pair, 17);
            case PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                return HasSameNumbers(pair, 5)
                    && pair.Before.Numbers[before + 6] == pair.After.Numbers[after + 6]
                    && HasSameMatrix(pair, pair.Before.GetBackdrop(before), pair.After.GetBackdrop(after));
            case PictureCommandKind.Picture:
                return ReferenceEquals(pair.Before.GetPicture(before), pair.After.GetPicture(after));
            case PictureCommandKind.Layer:
                // What is in it is compared later. These numbers only tell it from its neighbors.
                ref readonly var first = ref pair.Before.Layers!.Layers.UnsafeGetRefAt(before);
                ref readonly var second = ref pair.After.Layers!.Layers.UnsafeGetRefAt(after);
                return HasSameLook(pair, first, second) && first.CommandCount == second.CommandCount && first.Bounds == second.Bounds;
            case PictureCommandKind.Plane:
                ref readonly var planeBefore = ref pair.Before.Layers!.Planes!.Planes.UnsafeGetRefAt(before);
                ref readonly var planeAfter = ref pair.After.Layers!.Planes!.Planes.UnsafeGetRefAt(after);
                ref readonly var planeLayerBefore = ref pair.Before.GetPlaneLayer(planeBefore);
                ref readonly var planeLayerAfter = ref pair.After.GetPlaneLayer(planeAfter);
                return planeBefore.Transform == planeAfter.Transform
                    && planeBefore.Options == planeAfter.Options
                    && planeLayerBefore.Bounds == planeLayerAfter.Bounds
                    && planeLayerBefore.ClipReach == planeLayerAfter.ClipReach
                    && planeLayerBefore.CommandCount == planeLayerAfter.CommandCount;
            case PictureCommandKind.Space:
                return HasSameSpaceStructure(pair, before, after);
            default:
                return false;
        }

        bool HasSameNumbers(in Pair pair, int count) => HasSameBits(pair.Before.Numbers.Slice(before, count), pair.After.Numbers.Slice(after, count));
    }

    private bool HasSamePaths(in Pair pair, int before, int after)
    {
        var count = (int)pair.Before.Numbers[before];
        if (count != (int)pair.After.Numbers[after] || count > _pointsLeft)
        {
            return false;
        }
        _pointsLeft -= count;
        for (var i = 0; i < count; i++)
        {
            var (path, fillRule, transform) = pair.Before.GetPath(before, i);
            var (pathAfter, fillRuleAfter, transformAfter) = pair.After.GetPath(after, i);
            if (fillRule != fillRuleAfter || transform != transformAfter || !path.HasSameContent(pathAfter, ref _pointsLeft))
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasSameBits(ReadOnlySpan<double> before, ReadOnlySpan<double> after)
        => MemoryMarshal.Cast<double, long>(before).SequenceEqual(MemoryMarshal.Cast<double, long>(after));

    // Whether two layers have the same pixels where their content is the same. The effects say whether there is a pattern against bands, which is in the
    // whole layer or not at all. And a shape that is alone can be mixed with a mode directly, without the layer. This rounds its colors differently.
    private static bool HasSameLook(in Pair pair, in PictureLayer first, in PictureLayer second)
        => HasSameStyle(pair, first.Style, second.Style)
            && (first.Style.BlendMode == BlendMode.SourceOver || first.CommandCount == 1 == (second.CommandCount == 1));

    private static bool HasSameStyle(in Pair pair, in PictureLayerStyle before, in PictureLayerStyle after)
        => before with { Filter = before.Filter with { Matrix = 0 } } == after with { Filter = after.Filter with { Matrix = 0 } } && HasSameMatrix(pair, before.Filter, after.Filter);

    private static bool HasSameMatrix(in Pair pair, in PictureLayerFilter before, in PictureLayerFilter after)
    {
        if (before.Matrix <= 0 || after.Matrix <= 0)
        {
            return before.HasGraph && after.HasGraph ? HasSameGraph(pair, before, after) : before.Matrix == after.Matrix;
        }
        return pair.Before.GetColorMatrix(before) == pair.After.GetColorMatrix(after);
    }

    // The same steps with the same numbers.
    private static bool HasSameGraph(in Pair pair, in PictureLayerFilter before, in PictureLayerFilter after)
    {
        var (first, second) = (pair.Before.GetFilterGraph(before, out var numbersBefore), pair.After.GetFilterGraph(after, out var numbersAfter));
        return ReferenceEquals(first, second) && MemoryMarshal.Cast<double, long>(numbersBefore).SequenceEqual(MemoryMarshal.Cast<double, long>(numbersAfter));
    }

    // Commands that follow each other often have the same clip.
    private bool HasSameClip(ref Pair pair, int before, int after)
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

        bool Compare(in Pair pair, int before, int after)
        {
            while (before != 0 && after != 0)
            {
                ref readonly var first = ref pair.Before.GetClip(before);
                ref readonly var second = ref pair.After.GetClip(after);
                if (!HasSameClipAlone(pair, first, second))
                {
                    return false;
                }
                if (first.Bounds.IsEmpty)
                {
                    return true; // Nothing can be seen through it
                }
                (before, after) = (first.Parent, second.Parent);
            }
            return before == after;
        }
    }

    // Also a clip that no command uses has a price.
    private bool HasSameClipTable(in Pair pair)
    {
        var count = pair.After.Clips.Length;
        if (pair.Before.Clips.Length != count || (_visitsLeft -= count) < 0)
        {
            return false;
        }
        for (var i = 1; i <= count; i++)
        {
            ref readonly var before = ref pair.Before.GetClip(i);
            ref readonly var after = ref pair.After.GetClip(i);
            if (before.Parent != after.Parent || !HasSameClipAlone(pair, before, after))
            {
                return false;
            }
        }
        return true;
    }

    // Without the clips around them.
    private bool HasSameClipAlone(in Pair pair, in PictureClip first, in PictureClip second)
    {
        if (first.Bounds.IsEmpty || second.Bounds.IsEmpty)
        {
            // It may have no shape
            return first.Bounds.IsEmpty && second.Bounds.IsEmpty;
        }

        // One that hides nothing has no shape either.
        return first.Kind == second.Kind
            && (first.Kind == PictureClipKind.None || (first.FillRule == second.FillRule && HasSameTransform(pair, first.Transform, second.Transform)
                && HasSameShape(pair, first.ShapeKind, first.Shape, second.ShapeKind, second.Shape)));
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

    // The pixels of an image that changed since the last comparison, for a command that can need all pixels of a slot, see FrameSlots.GetDrawn.
    private Rect32 GetChanges(ImageSource image, bool needsAllPixels)
        => needsAllPixels && image.IsSlot && !Slots.Get(image).IsWhole ? GetChangesOfHiddenSlot(image) : GetChanges(image);

    // The command draws nothing, so nobody reads what is in the slot. Something only changes if the command has drawn it the last time.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Rect32 GetChangesOfHiddenSlot(ImageSource slot)
    {
        ref var live = ref _images.GetValueRefOrAddDefault(slot.Id, out var exists);
        live.IsHidden |= !exists; // Another command can show a part of it
        return _lastImages.TryGetValue(slot.Id, out var last) && !last.IsWhole ? Rect32.Empty : new(Point32.Zero, slot.Size);
    }

    // The same for a command that shows all pixels that there are.
    private Rect32 GetChanges(ImageSource image)
    {
        ref var live = ref _images.GetValueRefOrAddDefault(image.Id, out var exists);
        if (!exists || live.IsHidden)
        {
            _lastImages.TryGetValue(image.Id, out live);
            if (image.IsSlot)
            {
                return GetChangesOfSlot(image, live); // Its content comes into the table too, and then the reference is not valid any more
            }
            if (image is PictureImage picture)
            {
                return GetChanges(picture, live); // The same is true for the images in it
            }
            if (DrawsFallbacks && image is { CanBeKept: false, FallbackBitmap: { } fallback })
            {
                live.Changes = live.ContentId == fallback.Id ? Rect32.Empty : new(Point32.Zero, image.Size);
                live.ContentId = fallback.Id;
                return live.Changes;
            }
            live.Changes = image.GetChangesSince(ref live.Revision);
            live.Revision = Slots.GetFirstRevision(image, live.Revision);
        }
        return live.Changes;
    }

    // The pixels of a slot that changed: another content, another valid area, or other pixels in its content.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Rect32 GetChangesOfSlot(ImageSource slot, LiveImage last)
    {
        var all = new Rect32(Point32.Zero, slot.Size);
        var shown = Slots.Get(slot);
        var state = shown.State;
        if (slot is SurfaceView && state.Content is SurfacePixels pixels)
        {
            // A snapshot can make the surface move to another array or texture. Only the writes changed its image.
            var written = last.Revision == state.Revision ? Rect32.Empty
                : last.Revision > 0 && last.Revision + 1 == state.Revision ? pixels.Changes : all;
            _images[slot.Id] = new() { Revision = state.Revision, Changes = written, IsWhole = true, Visible = all, ValidArea = all, LargestScale = (1, 1) };
            return written;
        }
        if (shown.IsCyclic)
        {
            // It draws nothing. Any slot of the cycle can have closed it, and this one looks unchanged then. Such a picture has an error, so nobody looks for it.
            _images[slot.Id] = new() { Revision = state.Revision, Changes = all, ContentId = state.Content!.Id, ValidArea = state.ValidArea };
            return all;
        }

        var changes = Rect32.Empty;
        var hasStack = RuntimeHelpers.TryEnsureSufficientExecutionStack();
        if (hasStack && state.Content is { IsLive: true } content)
        {
            // From now on, its pixels are known, also if all of the slot has changed.
            changes = Rect32.Intersect(GetChanges(content), state.ValidArea);
        }

        // Revisions between the two were seen by somebody else, and can be in the target.
        var isKnown = hasStack && last.Revision > 0 && state.Revision - last.Revision is 0 or 1;
        if (isKnown && (state.Content?.Id ?? 0) == last.ContentId)
        {
            changes = Rect32.Union(changes, GetDifference(last.ValidArea, state.ValidArea));
            changes = GetPixels(slot, shown, changes);
        }
        else
        {
            changes = isKnown ? Rect32.Union(last.Visible, GetPixels(slot, shown, state.ValidArea)) : all;
        }
        var scale = GetScale(slot.Size, shown.Image);
        _images[slot.Id] = new()
        {
            Revision = state.Revision,
            Changes = changes,
            ContentId = state.Content?.Id ?? 0,
            ValidArea = state.ValidArea,
            DrawnArea = shown.ValidArea,
            IsWhole = shown.IsWhole,
            Visible = GetPixels(slot, shown, state.ValidArea),
            Scale = scale,
            LargestScale = (Math.Max(scale.X, last.Scale.X), Math.Max(scale.Y, last.Scale.Y)),
        };
        return changes;
    }

    // The pixels of a picture image that changed: where something in its picture did.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Rect32 GetChanges(PictureImage image, LiveImage last)
    {
        var all = new Rect32(Point32.Zero, image.Size);
        var scale = GetScale(image.Size, image);
        _images[image.Id] = new() { Changes = all, LargestScale = scale };
        if (Slots.GetInfo(image).IsCyclic || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return all; // As a slot. Without a revision, all of it also changes when the cycle is open again
        }

        var changes = Rect32.Empty;
        if (image.Picture.HasLiveImages)
        {
            // In the pixels with which it is drawn, because one of them can cover several of the image. Nobody knows here how large a texture of the device can
            // be, so each size counts with which a device can draw it.
            var content = image.Picture.Content;
            var (area, way) = (_area, _way);
            for (var size = image.PixelSize; ; size = ImageLevels.GetNextSize(size))
            {
                var (matrix, visible) = (image.GetMatrix(size), new Rect32(Point32.Zero, size));
                (_area, _way) = (PixelArea.Empty, 0);
                var pixels = TryCompare(content, content, matrix, visible, 0) && TryAddBackdrops(content, matrix, visible, 0) ? GetBounds(_area.Intersect(visible)) : visible;
                var (scaleX, scaleY) = (image.Size.Width / (double)size.Width, image.Size.Height / (double)size.Height);
                changes = Rect32.Union(changes, Rect32.Intersect(all, new RectF64(pixels.Left * scaleX, pixels.Top * scaleY, pixels.Right * scaleX, pixels.Bottom * scaleY).RoundOut()));
                if (Math.Max(size.Width, size.Height) <= MaxTextureSize)
                {
                    break;
                }
            }
            (_area, _way) = (area, way);
        }
        changes = last.Revision > 0 ? changes : all;
        _images[image.Id] = new() { Revision = 1, Changes = changes, LargestScale = scale };
        return changes;
    }

    private static Rect32 GetBounds(in PixelArea area)
    {
        var bounds = Rect32.Empty;
        for (var i = 0; i < area.Count; i++)
        {
            bounds = Rect32.Union(bounds, area[i]);
        }
        return bounds;
    }

    // The pixels of a slot that show some of its content. A slot can have more pixels than an area of the target, so nothing is rounded with its limits.
    private static Rect32 GetPixels(ImageSource slot, in SlotContent shown, Rect32 area)
    {
        if (shown.State.Content is not { } content || area.IsEmpty)
        {
            return Rect32.Empty;
        }
        var (from, to) = (content.Size, slot.Size);
        return new(Floor(area.Left, from.Width, to.Width), Floor(area.Top, from.Height, to.Height), Ceiling(area.Right, from.Width, to.Width), Ceiling(area.Bottom, from.Height, to.Height));

        static int Floor(int value, int from, int to) => (int)((long)value * to / from);

        static int Ceiling(int value, int from, int to) => (int)(((long)value * to + from - 1) / from);
    }

    // How much larger the pixels that a renderer mixes can be in the slot than those of an image with its size. What is drawn is the image in the slot, or
    // its fallback. Both can have fewer pixels. And a smaller copy of an image is smaller in both directions, also if only one of them needs it: an image
    // that is as wide as the slot and 64 times as high is read from pixels that are 64 times as wide.
    private static (double X, double Y) GetScale(Size32 slot, ImageSource? image)
    {
        var result = (X: 1.0, Y: 1.0);
        if (image is not null)
        {
            Add(image is PictureImage picture ? picture.PixelSize : image.Size);
            Add(image.FallbackBitmap?.Size ?? image.Size);
        }
        return result;

        void Add(Size32 size)
        {
            var (x, y) = ((double)size.Width / slot.Width, (double)size.Height / slot.Height);
            var largest = Math.Max(Math.Max(x, y), Math.Max(1, Math.Max(size.Width, size.Height) / MaxTextureSize));
            result = (Math.Max(result.X, largest / x), Math.Max(result.Y, largest / y));
        }
    }

    // A rectangle around the pixels that are only in one of two. An area that grows on one side only gets what is new.
    private static Rect32 GetDifference(Rect32 first, Rect32 second)
    {
        if (first == second)
        {
            return Rect32.Empty;
        }
        if (first.IsEmpty || second.IsEmpty)
        {
            return Rect32.Union(first, second);
        }
        if (first.Left == second.Left && first.Right == second.Right && (first.Top == second.Top || first.Bottom == second.Bottom))
        {
            return first.Top == second.Top
                ? new(first.Left, Math.Min(first.Bottom, second.Bottom), first.Right, Math.Max(first.Bottom, second.Bottom))
                : new(first.Left, Math.Min(first.Top, second.Top), first.Right, Math.Max(first.Top, second.Top));
        }
        if (first.Top == second.Top && first.Bottom == second.Bottom && (first.Left == second.Left || first.Right == second.Right))
        {
            return first.Left == second.Left
                ? new(Math.Min(first.Right, second.Right), first.Top, Math.Max(first.Right, second.Right), first.Bottom)
                : new(Math.Min(first.Left, second.Left), first.Top, Math.Max(first.Left, second.Left), first.Bottom);
        }
        return Rect32.Union(first, second);
    }

    // A new row can change the level even far from it. A large bitmap can also cross the limit
    // of a window. Only the renderer knows that limit, the scale of a filter layer and which fallback it draws.
    private bool ChangesLevel(in Pair pair, in PictureCommand command, ImageSource slot)
    {
        var shown = Slots.Get(slot);
        if (shown.Image is not { } image || !_lastImages.TryGetValue(slot.Id, out var last) || last.DrawnArea.IsEmpty
            || last.DrawnArea == shown.ValidArea || last.ContentId != shown.State.Content?.Id)
        {
            return false;
        }
        var size = image.Size;
        if (_way != 0 || image is not (Bitmap or WritableBitmap) || Math.Max(size.Width, size.Height) > MaxTextureSize)
        {
            return true;
        }

        // Use the same cut as the renderers. Even at a fixed scale, subtracting two distant edges
        // can round the width of the destination differently and put a draw out of alignment.
        var before = Part(shown with { ValidArea = last.DrawnArea }, pair.After, command);
        var after = Part(shown, pair.After, command);
        var transform = pair.After.GetTransform(command.Transform) * pair.Matrix;
        if (before.Matrix != after.Matrix || !transform.TryInvert(out var toShape))
        {
            return true;
        }

        // A renderer can round a translation into alignment. Check both choices when the scale allows it.
        var matrix = toShape * after.Matrix;
        var scale = GpuImage.GetScale(matrix, command.Filter);
        if (!GpuImage.UsesLevels(command.Filter, GpuImage.IsSmaller(scale), GpuImage.GetMultiple(matrix, command.Filter)))
        {
            return false;
        }
        matrix = new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, 0, 0);
        var count = ImageLevels.GetCount(size, ImageLevels.IsShared(size, image.IsLive));
        return Levels(before.Pixels, scale, false) != Levels(after.Pixels, scale, false)
            || (GpuImage.TryAlign(ref matrix, scale, out var step) && Levels(before.Pixels, step, true) != Levels(after.Pixels, step, true));

        (RectF64 Pixels, Matrix3x2F64 Matrix) Part(in SlotContent item, in PictureContent content, in PictureCommand draw)
        {
            Span<double> numbers = stackalloc double[SlotContent.MaxNumbers];
            object drawable = image;
            return item.TryCreateCommand(content, draw, slot.Size, image, numbers, out var inner)
                ? ImagePaints.GetPart(content with { Numbers = numbers, Objects = new(in drawable) }, inner, Matrix3x2F64.Identity)
                : default;
        }

        (int, float) Levels(RectF64 pixels, double factor, bool aligned)
        {
            var levels = new ImageLevels(size, pixels, ImageLevels.GetLevel(size, count, pixels, factor, aligned));
            return (levels.Level, levels.NextShare);
        }
    }

    // The place where some pixels of an image are drawn, with all that a filter mixes with them.
    private void AddChanges(in Pair pair, ImageSource image, Rect32 changes, in PictureCommand command)
    {
        var (source, destination) = pair.After.GetImageRects(command.Shape);
        var (scaleX, scaleY) = (destination.Width / source.Width, destination.Height / source.Height);
        var matrix = new Matrix3x2F64(scaleX, 0, 0, scaleY, destination.Left - source.Left * scaleX, destination.Top - source.Top * scaleY)
            * pair.After.GetTransform(command.Transform) * pair.Matrix;
        if (!matrix.TryInvert(out var inverse) || (image.IsSlot && ChangesLevel(pair, command, image)))
        {
            AddBounds(pair, pair.After, command);
            return;
        }

        // How many pixels of the image are in one of the target, at most. A smaller copy of the image can have pixels twice as large, and four times for
        // a size that is not a power of two. A filter mixes two of them on each side of a place, and rounds to whole ones: see Reach.
        var scale = Math.Max(1, Math.Sqrt(inverse.M11 * inverse.M11 + inverse.M12 * inverse.M12 + inverse.M21 * inverse.M21 + inverse.M22 * inverse.M22));
        scale = Reach * Math.Max(scale, Math.Max(image.Size.Width, image.Size.Height) / MaxTextureSize);
        var (reachX, reachY) = image.IsSlot || image is PictureImage ? (scale * _images[image.Id].LargestScale.X, scale * _images[image.Id].LargestScale.Y) : (scale, scale);

        // The border of an image goes on outside of it.
        var (left, top, right, bottom) = (changes.Left - reachX, changes.Top - reachY, changes.Right + reachX, changes.Bottom + reachY);
        var area = RectF64.Intersect(new(left <= 0 ? Math.Min(left, source.Left) : left, top <= 0 ? Math.Min(top, source.Top) : top,
            right >= image.Size.Width ? Math.Max(right, source.Right) : right, bottom >= image.Size.Height ? Math.Max(bottom, source.Bottom) : bottom), source);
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

        // Of a slot: its content, the valid pixels of it, and the pixels of the slot that show them. If there is a fallback to draw, this one is the content.
        public long ContentId;
        public Rect32 ValidArea;
        public Rect32 DrawnArea; // In the image at the end of the chain of slots
        public Rect32 Visible;

        // Of a slot: whether it shows all pixels of its content, and whether it was not read, because no command draws it.
        public bool IsWhole;
        public bool IsHidden;

        // Of a slot, see GetScale: now, and the larger one of now and before. A picture image has only the second one, which never changes.
        public (double X, double Y) Scale;
        public (double X, double Y) LargestScale;
    }
}
