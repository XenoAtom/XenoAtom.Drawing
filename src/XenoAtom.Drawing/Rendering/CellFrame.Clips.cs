// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The shape of a <see cref="CellClip"/>.</summary>
internal enum CellClipKind : byte
{
    /// <summary>None beside the rectangle.</summary>
    Rect,

    /// <summary>A formula, a <see cref="CellShape"/>.</summary>
    Shape,

    /// <summary>The tiles of a path, or of a shape that hides what is inside of it.</summary>
    Tiles,
}

/// <summary>What can be seen through a clip and the ones around it.</summary>
internal struct CellClip
{
    /// <summary>Nothing outside of it can be seen. It cuts pixels.</summary>
    public RectF64 Rect;

    /// <summary>The pixels that <see cref="Rect"/> touches, also the ones outside of the view of the frame.</summary>
    public Rect32 Pixels;

    /// <summary>Pixels in which nothing is hidden. If the clip has tiles, only they know, and this is empty.</summary>
    public Rect32 Solid;

    /// <summary>The first clip with a shape that hides something too: this one, one around it, or 0 for none.</summary>
    public int Shape;

    /// <summary>How many shapes there are from this one on.</summary>
    public int ShapeCount;

    /// <summary>For a clip with a shape, the next one around it that has one too, or 0.</summary>
    public int Next;

    /// <summary>For a clip with a shape, the clip around it.</summary>
    public int Outer;

    /// <summary>The index of the formula or of the tiles.</summary>
    public int Index;

    public CellClipKind Kind;

    /// <summary>Whether it hides what is inside of its shape.</summary>
    public bool IsOut;

    /// <summary>Whether its tiles hide something in the clip around it, or null if nobody has asked yet.</summary>
    public bool? HasEffect;
}

/// <summary>The path of a clip with tiles.</summary>
internal struct CellTileClip
{
    /// <summary>The index of the result in the <see cref="TileBatch"/> of the clips.</summary>
    public int Tiles;

    public FillRule FillRule;
    public bool IsSharp;

    /// <summary>The path, or none for a rectangle and for several paths.</summary>
    public PicturePath Path;

    public Matrix3x2F64 Transform;
}

// The clips. The walk finds what the renderer for the GPU finds too: a rectangle, up to 64 shapes, and what needs none of them. Which cells a shape
// cuts is only known when a row is drawn, by the CellClipper.
internal sealed partial class CellFrame
{
    /// <summary>How many shapes that are not rectangles can cut the same pixels. What is in more clips is hidden.</summary>
    internal const int MaxShapesPerClip = 64;

    // The first two clips of each frame.
    private const int Everything = 0;
    private const int Nothing = 1;

    // The tiles of clips stay when an opaque rectangle removes all items.
    private readonly TileBatch _clipBatch;
    private UnsafeList<int> _clipIndices = new();
    private int _clipsLeft;

    /// <summary>Gets how many clips of pictures hide something, without the ones around layers.</summary>
    public int UsedClipCount { get; private set; }

    /// <summary>The clips. The first one hides nothing, and what has it needs no clip.</summary>
    public UnsafeList<CellClip> Clips = new();

    public UnsafeList<CellShape> ClipShapes = new();
    public UnsafeList<CellTileClip> TileClips = new();

    /// <summary>Gets what makes the tiles of the clips.</summary>
    public TileBatch ClipBatch => _clipBatch;

    private void BeginClips(Rect32 visible)
    {
        // The last cells are whole, although the target ends in them. So a shape can cover them.
        const int last = TileSize - 1;
        var cells = new RectF64(visible.Left, visible.Top, (visible.Right + (double)last) - ((visible.Right + last) & last), (visible.Bottom + (double)last) - ((visible.Bottom + last) & last));
        Clips.Add(new() { Rect = cells, Pixels = visible, Solid = visible });
        Clips.Add(default);
        _clipsLeft = _options.MaxClips;
    }

    private void ClearClips()
    {
        (_clipLimits, UsedClipCount) = (RenderLimitKinds.None, 0);
        Clips.Clear();
        ClipShapes.Clear();
        TileClips.Clear();
        _clipIndices.Clear();
        _clipBatch.Clear();
    }

    // Adds the clips of a picture, which follow each other. So the ones around a clip are already there. All decisions are the same ones in each part
    // of a frame.
    private bool TryAddClips(in PictureContent content, in Matrix3x2F64 matrix, int outerClip, out int firstClip)
    {
        firstClip = _clipIndices.Count;
        foreach (ref readonly var clip in content.Clips)
        {
            if ((_clipIndices.Count & (FrameCancellation.Interval - 1)) == 0)
            {
                Cancellation?.Check();
            }
            // Each copy of a picture has to look at them again.
            var count = content.GetPathCount(clip);
            if (_clipsLeft < count)
            {
                _clipIndices.UnsafeSetCount(firstClip);
                return false;
            }
            _clipsLeft -= count;
            var parent = GetClip(clip.Parent, firstClip, outerClip);
            var index = AddClip(content, clip, matrix, parent);
            _clipIndices.Add(index);
            UsedClipCount += index != parent && index != Nothing ? 1 : 0;
        }
        return true;
    }

    // The clip with an index in a picture, which starts with 1.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetClip(int index, int firstClip, int outerClip) => index == 0 ? outerClip : _clipIndices[firstClip + index - 1];

    private int AddClip(in PictureContent content, in PictureClip clip, in Matrix3x2F64 matrix, int parent)
    {
        if (clip.Bounds.IsEmpty)
        {
            return Nothing;
        }
        if (clip.Kind == PictureClipKind.None || parent == Nothing)
        {
            return parent;
        }

        var transform = content.GetTransform(clip.Transform) * matrix;
        if (!transform.TryInvert(out _))
        {
            return clip.Kind == PictureClipKind.Outside ? parent : Nothing;
        }
        if (clip.Kind == PictureClipKind.Inside && clip.ShapeKind < PictureCommandKind.Path)
        {
            var shape = content.GetRoundedRect(clip.ShapeKind, clip.Shape);
            if (shape.IsRect && transform.IsAxisAligned)
            {
                var rect = transform.TransformBounds(shape.Rect);
                rect = _isSharp ? SharpEdges.Round(rect) : rect;
                return AddClip(rect, ShapeFormula.RoundIn(rect), ref Unsafe.NullRef<GpuShape>(), parent);
            }
            if (!_isSharp && ShapeFormula.TryCreate(shape, transform, out var formula) && !(_isSeamless && formula.HasCurves))
            {
                if (_isSeamless)
                {
                    formula.Shape = CellSamples.GetLarger(formula.Shape);
                }
                return AddClip(formula.Bounds, ShapeFormula.RoundIn(formula.Inner), ref formula.Shape, parent);
            }
        }
        return AddTileClip(content, clip, transform, parent);
    }

    // Adds the bounds of a shape, the pixels in which it hides nothing, and its formula if it is not a rectangle.
    private int AddClip(RectF64 rect, Rect32 solid, ref GpuShape shape, int parent)
    {
        var outer = Clips[parent];
        if (solid.Contains(outer.Pixels))
        {
            return parent; // It changes nothing
        }

        rect = RectF64.Intersect(rect, outer.Rect);
        var clip = new CellClip { Rect = rect, Pixels = Rect32.Intersect(rect.RoundOut(), outer.Pixels), Solid = Rect32.Intersect(solid, outer.Solid) };
        if (clip.Pixels.IsEmpty)
        {
            return Nothing;
        }
        if (!outer.Solid.Contains(clip.Pixels))
        {
            (clip.Shape, clip.ShapeCount) = (outer.Shape, outer.ShapeCount);
        }
        if (!Unsafe.IsNullRef(ref shape))
        {
            if (!HasPlaceForShape(ref clip.Shape, ref clip.ShapeCount))
            {
                return HideAll(RenderLimitKinds.Nesting);
            }
            (clip.Kind, clip.Index, clip.Outer) = (CellClipKind.Shape, ClipShapes.Count, parent);
            ClipShapes.Add(new(shape));
        }
        return AddClip(clip);
    }

    // Adds a clip that is a path, that hides its inside, or that has no formula.
    private int AddTileClip(in PictureContent content, in PictureClip clip, in Matrix3x2F64 transform, int parent)
    {
        var outer = Clips[parent];
        var path = clip.ShapeKind.IsPath() ? content.GetPath(clip.ShapeKind, clip.Shape) : default;
        var isOut = clip.Kind == PictureClipKind.Outside;
        var hasPaths = clip.ShapeKind == PictureCommandKind.Paths;
        var bounds = transform.TransformBounds(hasPaths ? clip.Bounds : path.IsNone ? content.GetRect(clip.Shape) : path.Bounds);
        // A corner between two distant paths can overflow. TileBatch measures each path separately.
        var pixels = bounds.IsFinite ? Rect32.Intersect(bounds.RoundOut(), outer.Pixels) : hasPaths ? outer.Pixels : Rect32.Empty;
        if (pixels.IsEmpty)
        {
            return isOut ? parent : Nothing;
        }
        if (outer.Solid.Contains(isOut ? outer.Pixels : pixels))
        {
            (outer.Shape, outer.ShapeCount) = (0, 0); // Only the shapes that can cut the same pixels count
        }

        var tiles = hasPaths
            ? _clipBatch.Add(content, clip, transform, GetView(parent))
            : path.IsNone
                ? _clipBatch.Add(content, new PictureCommand(clip.ShapeKind, FillRule.NonZero, clip.Shape, 0, 0, 0, default(Color)), transform, GetView(parent))
                : _clipBatch.Add(path, clip.FillRule, null, transform, GetView(parent));
        if (_isSharp)
        {
            _clipBatch.MakeSharp(tiles);
        }
        if (!HasPlaceForShape(ref outer.Shape, ref outer.ShapeCount))
        {
            return HasEffect(tiles, isOut, outer.Pixels) ? HideAll(RenderLimitKinds.Nesting) : parent;
        }
        TileClips.Add(new() { Tiles = tiles, FillRule = clip.FillRule, IsSharp = _isSharp, Path = path, Transform = transform });
        return AddClip(new CellClip
        {
            Rect = isOut ? outer.Rect : RectF64.Intersect(pixels, outer.Rect),
            Pixels = isOut ? outer.Pixels : pixels,
            Shape = outer.Shape,
            ShapeCount = outer.ShapeCount,
            Kind = CellClipKind.Tiles,
            Index = TileClips.Count - 1,
            Outer = parent,
            IsOut = isOut,
        });
    }

    // The tiles of clips come after the walk, so the list has also the paths that hide nothing. When it is full, they leave it. This looks at all pixels of
    // the target, so each part of a frame has the same clips, and at each path only once.
    private bool HasPlaceForShape(ref int shape, ref int count)
    {
        if (count < MaxShapesPerClip)
        {
            return true;
        }
        count = 0;
        ref var next = ref shape;
        while (next != 0)
        {
            ref var clip = ref Clips.UnsafeGetRefAt(next);
            if (clip.Kind == CellClipKind.Tiles)
            {
                clip.HasEffect ??= HasEffect(TileClips[clip.Index].Tiles, clip.IsOut, Clips[clip.Outer].Pixels);
                if (clip.HasEffect == false)
                {
                    next = clip.Next;
                    continue;
                }
            }
            count++;
            next = ref clip.Next;
        }
        return count < MaxShapesPerClip;
    }

    private bool HasEffect(int tiles, bool isOut, Rect32 pixels) => _clipBatch.GetCover(tiles, pixels) != !isOut;

    private int AddClip(CellClip clip)
    {
        // Each part of a frame has all clips, so dividing it does not help. The same ones hide everything in each part.
        if (Clips.Count >= _maxClips)
        {
            return HideAll(RenderLimitKinds.Shapes);
        }
        if (clip.Kind != CellClipKind.Rect)
        {
            (clip.Next, clip.Shape) = (clip.Shape, Clips.Count);
            clip.ShapeCount++;
        }
        Clips.Add(clip);
        return Clips.Count - 1;
    }

    // Gets the clip for what is not drawn because of a limit.
    private int HideAll(RenderLimitKinds kind)
    {
        _clipLimits |= _isLeftOut ? RenderLimitKinds.None : kind;
        return Nothing;
    }

    // A path that fills its own clip. Without the clip, its edges are exact. In a clip that hides the path, nothing is left. The points decide, and not
    // the object, because a RedrawHistory compares them too.
    private bool IsClippedByItself(in PicturePath path, FillRule fillRule, in Matrix3x2F64 transform, ref int clip)
    {
        ref readonly var state = ref Clips.UnsafeGetRefAt(clip);
        if (state.Kind != CellClipKind.Tiles)
        {
            return false;
        }
        ref readonly var tileClip = ref TileClips.UnsafeGetRefAt(state.Index);
        if (tileClip.IsSharp || tileClip.FillRule != fillRule || tileClip.Transform != transform || !tileClip.Path.HasSameContent(path))
        {
            return false;
        }
        clip = state.Outer;
        return state.IsOut;
    }

    // A shape that fills its own clip does not need it, and its edges are exact without it.
    private int LeaveClipOfSameShape(in GpuShape shape, int clip)
    {
        ref readonly var state = ref Clips.UnsafeGetRefAt(clip);
        return state.Kind == CellClipKind.Shape && ClipShapes.UnsafeGetRefAt(state.Index).HasSameFormula(shape) ? state.Outer : clip;
    }

    // Whether there was a place for the tiles of all clips. Without them, a clip hides everything in it.
    private bool HasAllClips()
    {
        foreach (ref readonly var clip in TileClips.AsSpan())
        {
            if (_clipBatch.GetResult(clip.Tiles).IsLeftOut)
            {
                return false;
            }
        }
        return true;
    }
}
