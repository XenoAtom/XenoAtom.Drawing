// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The clips. One that is a formula is computed for each pixel. One that is a path has tiles, and most of them are completely inside or outside.
// So what is drawn is divided by these tiles here, and only pixels at the outline of the clip need it on the GPU. For this, each draw in such a
// clip has another one after it, for what is inside.
internal sealed partial class FrameBuilder
{
    // In tiles, a clip needs a second one without them.
    private const int MaxPartsPerClip = 2;

    /// <summary>How many shapes that are not rectangles can cut the same pixels. What is in more clips is hidden.</summary>
    internal const int MaxShapesPerClip = 64;

    // How many rows of a grid a frame looks at, and how many tiles in clips. Copies of a picture could do it again and again.
    private const int MaxLooks = 1 << 24;

    // A smaller rectangle is not worth to be divided: it is at most four tiles of the clip in each direction.
    private const int MinDividedSize = 48;

    private UnsafeList<ClipState> _clips = new();
    private UnsafeList<int> _clipIndices = new();
    private UnsafeList<TileClip> _tileClips = new();
    private int _clipsLeft;
    private int _looksLeft;
    private bool _hasClipShapes; // Whether a clip has a formula that is not a rectangle

    /// <summary>Gets how many clips of pictures hide something, without the ones around layers.</summary>
    public int UsedClipCount { get; private set; }

    /// <summary>Gets whether a clip of the frame has tiles. All others are formulas.</summary>
    public bool HasTileClips => _tileClips.Count > 0;

    private void BeginClips(Rect32 view)
    {
        _clips.Clear();
        _clipIndices.Clear();
        _tileClips.Clear();
        (_clipsLeft, _looksLeft, _hasClipShapes) = (_maxClips, MaxLooks, false);
        UsedClipCount = 0;
        AddClip(new ClipState { Rect = view, Pixels = view, Solid = view, Shape = GpuShape.None });
    }

    // Adds the clips of a picture, which follow each other. So the ones around a clip are already there.
    private bool TryAddClips(in PictureContent content, in Matrix3x2F64 matrix, int outerClip, out int firstClip)
    {
        firstClip = _clipIndices.Count;
        foreach (ref readonly var clip in content.Clips)
        {
            // A clip that hides nothing takes no place, but each copy of a picture has to look at it again.
            var count = content.GetPathCount(clip);
            if (_clipsLeft < count || _clips.Count > _maxClips - MaxPartsPerClip || Shapes.Count > _maxShapes - MaxPartsPerClip)
            {
                _clipIndices.UnsafeSetCount(firstClip);
                return false;
            }
            _clipsLeft -= count;
            var parent = GetClip(clip.Parent, firstClip, outerClip);
            var index = AddClip(content, clip, matrix, parent);
            _clipIndices.Add(index);
            UsedClipCount += index != parent && !_clips[index].Pixels.IsEmpty ? 1 : 0;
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
            return AddClipThatHidesAll();
        }
        if (clip.Kind == PictureClipKind.None || _clips[parent].Pixels.IsEmpty)
        {
            return parent;
        }

        var transform = content.GetTransform(clip.Transform) * matrix;
        if (!transform.TryInvert(out _))
        {
            return clip.Kind == PictureClipKind.Outside ? parent : AddClipThatHidesAll();
        }
        if (clip.Kind == PictureClipKind.Inside && clip.ShapeKind < PictureCommandKind.Path)
        {
            var shape = content.GetRoundedRect(clip.ShapeKind, clip.Shape);
            if (shape.IsRect && transform.IsAxisAligned)
            {
                var rect = _isSharp ? SharpEdges.Round(GetExactMatrixInTarget(transform).TransformBounds(shape.Rect)).Offset(_way) : transform.TransformBounds(shape.Rect);
                if (_isSharp && rect.IsEmpty)
                {
                    return AddClipThatHidesAll();
                }
                return AddClip(rect, ShapeFormula.RoundIn(rect), ref Unsafe.NullRef<GpuShape>(), parent);
            }
            if (!_isSharp && ShapeFormula.TryCreate(shape, transform, out var formula) && !(_isSeamless && formula.HasCurves))
            {
                return AddClip(formula.Bounds, ShapeFormula.RoundIn(formula.Inner), ref formula.Shape, parent);
            }
        }
        return AddTileClip(content, clip, transform, parent);
    }

    // Adds what is visible through a clip and the one around it: the bounds of its shape, the pixels in which it hides nothing, and the formula
    // of the shape if it is not a rectangle.
    private int AddClip(RectF64 rect, Rect32 solid, ref GpuShape shape, int parent)
    {
        if (_clips[parent].TileClip == 0)
        {
            return AddPartOfClip(rect, solid, ref shape, parent);
        }

        var inner = AddPartOfClip(rect, solid, ref shape, _clips[parent].Inner);
        switch (GetCell(_clips[inner].Pixels, _clips[parent].TileClip))
        {
            case ClipCell.Hidden:
                return AddClipThatHidesAll();
            case ClipCell.Inside:
                return inner;
        }
        var index = AddPartOfClip(rect, solid, ref shape, parent);
        if (index != parent)
        {
            _clips[index].Inner = inner;
        }
        return index;
    }

    private int AddPartOfClip(RectF64 rect, Rect32 solid, ref GpuShape shape, int parent)
    {
        var outer = _clips[parent];
        if (outer.Pixels.IsEmpty || solid.Contains(outer.Pixels))
        {
            return parent; // It changes nothing
        }

        rect = RectF64.Intersect(rect, outer.Rect);
        var clip = new ClipState { Rect = rect, Pixels = rect.RoundOut(), Solid = Rect32.Intersect(solid, outer.Solid), Shape = GpuShape.None, TileClip = outer.TileClip };
        if (!outer.Solid.Contains(clip.Pixels))
        {
            (clip.Shape, clip.ShapeCount) = (outer.Shape, outer.ShapeCount);
        }
        if (!Unsafe.IsNullRef(ref shape))
        {
            // The shader looks at all of them for each pixel.
            if (clip.ShapeCount == MaxShapesPerClip)
            {
                AddLimitOfClip(clip.Pixels);
                return AddClipThatHidesAll();
            }
            shape.Next = clip.Shape;
            Shapes.Add(shape);
            _hasClipShapes = true;
            (clip.Shape, clip.ShapeCount, clip.IsOwnShape, clip.Outer) = ((uint)Shapes.Count - 1, clip.ShapeCount + 1, true, parent);
        }
        return AddClip(clip);
    }

    // Adds a clip that is a path, that hides its inside, or that has no formula.
    private int AddTileClip(in PictureContent content, in PictureClip clip, in Matrix3x2F64 transform, int parent)
    {
        var outer = _clips[parent];
        var path = clip.ShapeKind.IsPath() ? content.GetPath(clip.ShapeKind, clip.Shape) : default;
        var isOut = clip.Kind == PictureClipKind.Outside;
        var hasPaths = clip.ShapeKind == PictureCommandKind.Paths;
        var bounds = hasPaths ? clip.Bounds : path.IsNone ? content.GetRect(clip.Shape) : path.Bounds;
        TilePlacement placement;
        if (_isSharp || hasPaths)
        {
            var matrix = GetExactMatrixInTarget(transform);
            var view = outer.Pixels.Offset(-_way);
            // Even when a corner of the common bounds overflows, individual paths can still be visible.
            var box = matrix.TransformBounds(bounds);
            placement = new(box.IsFinite ? box.RoundOut() : hasPaths ? view : Rect32.Empty, matrix, view, _way);
        }
        else
        {
            placement = new(bounds, null, transform, outer.Pixels);
        }
        if (placement.Visible.IsEmpty)
        {
            return isOut ? parent : AddClipThatHidesAll();
        }

        // What is drawn in the clip needs its tiles at once.
        var index = _isSharp ? GetSharpClip(content, clip, placement)
            : hasPaths ? _cache.GetClipTiles(content, clip, placement, isSharp: false)
            : path.IsNone
                ? _cache.GetClipTiles(content, new PictureCommand(clip.ShapeKind, FillRule.NonZero, clip.Shape, 0, 0, 0, default(Color)), placement)
                : _cache.GetClipTiles(path, clip.FillRule, placement);
        if (_cache[index].Job >= 0)
        {
            _cache.ShareTiles(index);
            AddLimit(_cache.MakeTiles(_maxNewEdges));
        }
        ref readonly var tiles = ref _cache[index];
        if (tiles.HasTooManyLines)
        {
            AddLimit(RenderLimitKinds.Paths);
            return AddClipThatHidesAll(); // Nobody knows what it hides, so what is in it is missing too
        }
        if (tiles.Region.IsEmpty)
        {
            return AddClipThatHidesAll(); // There is no place for the tiles
        }

        var place = new Size32(placement.X, placement.Y);
        var origin = tiles.Origin + place;
        _tileClips.Add(new() { Tiles = index, Origin = origin, Next = outer.TileClip, IsOut = isOut, IsSharp = _isSharp, Path = path, FillRule = clip.FillRule, Transform = transform });
        var tileClip = _tileClips.Count;
        switch (GetCell(outer.Pixels, _tileClips.UnsafeGetRefAt(tileClip - 1)))
        {
            case ClipCell.Hidden:
                return AddClipThatHidesAll();
            case ClipCell.Inside:
                return parent;
        }

        var pixels = isOut ? outer.Pixels : Rect32.Intersect(placement.Visible.Offset(place), outer.Pixels);

        // Only the shapes that can cut the same pixels count.
        if (outer.Solid.Contains(pixels))
        {
            (outer.Shape, outer.ShapeCount) = (GpuShape.None, 0);
        }
        else if (outer.ShapeCount == MaxShapesPerClip)
        {
            AddLimitOfClip(pixels);
            return AddClipThatHidesAll(); // Too much for a pixel
        }
        Shapes.Add(new() { X = origin.X, Y = origin.Y, Next = outer.Shape, Tiles = ((uint)tiles.Grid << 1) | (isOut ? 1u : 0) });

        // What is inside of all tiles needs no look at them. But a tile that is drawn there can reach beyond the clip.
        var inner = AddPartOfClip(pixels, pixels, ref Unsafe.NullRef<GpuShape>(), outer.TileClip == 0 ? parent : outer.Inner);
        return AddClip(new ClipState
        {
            Rect = RectF64.Intersect(pixels, outer.Rect),
            Pixels = pixels,
            Shape = (uint)Shapes.Count - 1,
            ShapeCount = outer.ShapeCount + 1,
            IsOwnShape = true,
            Outer = parent,
            Inner = inner,
            TileClip = tileClip,
        });
    }

    // For one that is in too many others, unless it hides everything anyway.
    private void AddLimitOfClip(Rect32 pixels)
    {
        if (!pixels.IsEmpty)
        {
            AddLimit(RenderLimitKinds.Nesting);
        }
    }

    private int AddClipThatHidesAll() => AddClip(new ClipState { Shape = GpuShape.None });

    // Adds a clip again, moved by whole pixels into another page of which only some pixels are drawn. No shape can be the one of its clip there.
    private int MoveClip(int index, Size32 way, Rect32 drawn)
    {
        var clip = _clips[index];
        var inner = clip.TileClip == 0 ? 0 : MoveClip(clip.Inner, way, drawn);
        return AddClip(new ClipState
        {
            Rect = clip.Rect.Offset(way), Pixels = clip.Pixels.Offset(way), Solid = clip.Solid.Offset(way),
            Shape = MoveShapes(clip.Shape, way), ShapeCount = clip.ShapeCount, TileClip = MoveTileClips(clip.TileClip, way), Inner = inner,
        }, drawn);
    }

    private uint MoveShapes(uint first, Size32 way)
    {
        var moved = first == GpuShape.None ? first : (uint)Shapes.Count;
        for (var next = first; next != GpuShape.None;)
        {
            var shape = Shapes[(int)next];
            next = shape.Next;
            shape.X += way.Width;
            shape.Y += way.Height;
            shape.Next = next == GpuShape.None ? next : (uint)Shapes.Count + 1;
            Shapes.Add(shape);
        }
        return moved;
    }

    private int MoveTileClips(int first, Size32 way)
    {
        var moved = first == 0 ? 0 : _tileClips.Count + 1;
        for (var next = first; next != 0;)
        {
            var clip = _tileClips[next - 1];
            next = clip.Next;
            clip.Origin += way;
            clip.Next = next == 0 ? 0 : _tileClips.Count + 2;
            _tileClips.Add(clip);
        }
        return moved;
    }

    // The builder needs all pixels of a clip, because what is visible decides about tiles and formulas. Only the GPU sees where the area ends.
    private int AddClip(in ClipState clip) => AddClip(clip, _cut);

    private int AddClip(in ClipState clip, Rect32 cut)
    {
        _clips.Add(clip);
        _clips.UnsafeGetRefAt(_clips.Count - 1).Drawn = Rect32.Intersect(clip.Pixels, cut);
        Clips.Add(new(RectF64.Intersect(clip.Rect, cut), Rect32.Intersect(clip.Solid, cut), clip.Shape));
        return _clips.Count - 1;
    }

    // A path that fills its own clip. Without the clip, its edges are exact. In a clip that hides the path, nothing is left. The points decide, and not
    // the object, because a RedrawHistory compares them too.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool IsClippedByItself(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, ref int clip)
    {
        ref readonly var state = ref _clips.UnsafeGetRefAt(clip);
        ref readonly var tileClip = ref _tileClips.UnsafeGetRefAt(state.TileClip - 1);
        if (!state.IsOwnShape || Shapes[(int)state.Shape].Tiles == GpuShape.None || tileClip.IsSharp || tileClip.FillRule != command.FillRule || tileClip.Transform != transform
            || !tileClip.Path.HasSameContent(content.GetPath(command.Kind, command.Shape)))
        {
            return false;
        }
        clip = state.Outer;
        return tileClip.IsOut;
    }

    // A shape that fills its own clip does not need it, and its edges are exact without it. Only for a clip with a shape of its own.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int LeaveClipOfSameShape(in GpuShape shape, int clip)
    {
        ref readonly var state = ref _clips.UnsafeGetRefAt(clip);
        return Shapes.UnsafeGetRefAt((int)state.Shape).HasSameFormula(shape) ? state.Outer : clip;
    }

    // Most frames have no clip with tiles. They ask this for each shape several times, so for them it is only the count.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasTiles(int clip) => HasTileClips && _clips.UnsafeGetRefAt(clip).TileClip != 0;

    // Each draw in tiles has a second one, which also counts as a command.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryReserveInnerDraw(int clip)
    {
        if (HasTiles(clip))
        {
            if (_commandsLeft == 0)
            {
                return false;
            }
            _commandsLeft--;
        }
        return true;
    }

    // Adds the draw for what is inside of all tiles, after the one for what they cut. Returns the first of the two.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddInnerDraw(int clip)
    {
        var draw = Draws.Count - 1;
        Draws.Add(Draws.UnsafeGetRefAt(draw).WithClip(_clips.UnsafeGetRefAt(clip).Inner));
        if (draw != _cutDraws.End)
        {
            BeginCutDraws(draw);
        }
        _cutDraws.End = draw + 2;
        return draw;
    }

    private void SetOrigin(int draw, Point32 origin, int clip)
    {
        Draws[draw] = Draws[draw].WithOrigin(origin);
        if (HasTiles(clip))
        {
            Draws[draw + 1] = Draws[draw + 1].WithOrigin(origin);
        }
    }

    // Adds a rectangle of whole pixels, from the origin of its draw, in a clip with tiles.
    private void AddInTileClips(in PartInTiles part, Rect32 rect)
    {
        ref readonly var clip = ref _clips.UnsafeGetRefAt(part.Clip);
        rect = Rect32.Intersect(rect.Offset(new(part.Origin.X, part.Origin.Y)), clip.Drawn);
        if (rect.IsEmpty)
        {
            return;
        }
        if (part.IsTurned || (rect.Width < MinDividedSize && rect.Height < MinDividedSize))
        {
            var cell = GetCell(rect, clip.TileClip);
            if (cell != ClipCell.Hidden)
            {
                AddPart(part, rect, cell == ClipCell.Inside);
            }
            return;
        }
        Divide(part, rect, clip.TileClip, isInside: true);
    }

    // Divides a rectangle by the tiles of a clip, and then by those of the clips around it.
    private void Divide(in PartInTiles part, Rect32 rect, int tileClip, bool isInside)
    {
        if (tileClip == 0)
        {
            AddPart(part, rect, isInside);
            return;
        }

        const int size = TileSize;
        ref readonly var clip = ref _tileClips.UnsafeGetRefAt(tileClip - 1);
        ref readonly var tiles = ref _cache[clip.Tiles];
        var (columns, rows, origin) = (tiles.GridSize.Width, tiles.GridSize.Height, clip.Origin);
        var bottom = 0;
        for (var top = rect.Top; top < rect.Bottom && _looksLeft > 0; top = bottom)
        {
            // Above and below the grid, there is only one row.
            _looksLeft--;
            var row = (top - origin.Y) >> 4;
            bottom = Math.Min(row < 0 ? origin.Y : row >= rows ? rect.Bottom : origin.Y + (row + 1) * size, rect.Bottom);
            var cells = (uint)row < (uint)rows ? _cache.GetCells(tiles).Slice(row * columns, columns) : default;
            var right = 0;
            for (var left = rect.Left; left < rect.Right; left = right)
            {
                var column = (left - origin.X) >> 4;
                var cell = ClipCell.Hidden;
                if ((uint)column < (uint)cells.Length)
                {
                    cell = cells[column];
                    var length = cells[column..].IndexOfAnyExcept(cell);
                    right = length < 0 && cell == ClipCell.Hidden ? rect.Right : origin.X + (length < 0 ? cells.Length : column + length) * size;
                }
                else
                {
                    right = column < 0 && cells.Length > 0 ? origin.X : rect.Right;
                }
                right = Math.Min(right, rect.Right);
                if (cell is ClipCell.Edges or ClipCell.Coverage)
                {
                    Divide(part, new(left, top, right, bottom), clip.Next, isInside: false);
                }
                else if (cell == ClipCell.Inside != clip.IsOut)
                {
                    Divide(part, new(left, top, right, bottom), clip.Next, isInside);
                }
            }
        }
        if (_looksLeft <= 0 && bottom < rect.Bottom)
        {
            AddLimit(RenderLimitKinds.Shapes);
        }
    }

    // Adds a part that is completely inside of the tiles, or that they cut.
    private void AddPart(in PartInTiles part, Rect32 rect, bool isInside)
    {
        if (Math.Max(Instances.Count + _laterInstances, Solids.Count) >= _maxInstances)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }
        rect = rect.Offset(new(-part.Origin.X, -part.Origin.Y));
        var draw = isInside ? part.Draw + 1 : part.Draw;
        if (part.IsFormula)
        {
            Instances.Add(GpuInstance.CreateShape(rect.Left, rect.Top, rect.Width, rect.Height, part.Shape, part.IsTurned, draw));
        }
        else if (isInside)
        {
            AddSolid(rect, part.Origin, draw, part.IsOpaque, _clips[part.Clip].Inner);
        }
        else
        {
            Instances.Add(GpuInstance.CreateSolid(rect.Left, rect.Top, rect.Width, rect.Height, draw));
        }
    }

    // Adds the tiles of a shape in a clip with tiles.
    private void AddTilesInTileClips(ref CachedTiles tiles, in WaitingTiles item, Point32 origin)
    {
        var clip = _clips[item.Clip];
        var region = Rect32.Intersect(tiles.Region.Offset(item.Place), clip.Pixels);
        var instances = _cache.GetInstances(ref tiles, canUseAtlas: false);
        var instancesInside = _cache.GetInstances(ref tiles, canUseAtlas: !_isSeamless && _clips[clip.Inner].Solid.Contains(region));
        for (var i = 0; i < instances.Length; i++)
        {
            if (_looksLeft <= 0 || Instances.Count + _laterInstances >= _maxInstances)
            {
                AddLimit(RenderLimitKinds.Shapes);
                break;
            }
            ref readonly var instance = ref instances[i];
            var rect = Rect32.Intersect(Rect32.FromSize(origin.X + (int)(instance.Place & 0xFFFF), origin.Y + (int)(instance.Place >> 16), TileSize, TileSize), clip.Pixels);
            if (!rect.IntersectsWith(clip.Drawn))
            {
                _looksLeft--;
                continue;
            }
            switch (GetCell(rect, clip.TileClip))
            {
                case ClipCell.Hidden:
                    break;
                case ClipCell.Inside:
                    Instances.Add(instancesInside[i].WithPlace(tiles.FirstEdge, item.Draw + 1));
                    break;
                default:
                    Instances.Add(instance.WithPlace(tiles.FirstEdge, item.Draw));
                    break;
            }
        }
    }

    // What a clip with tiles, and the ones around it, show of some pixels: nothing, everything, or a part.
    private ClipCell GetCell(Rect32 pixels, int tileClip)
    {
        var result = ClipCell.Inside;
        while (tileClip != 0)
        {
            ref readonly var clip = ref _tileClips.UnsafeGetRefAt(tileClip - 1);
            var cell = GetCell(pixels, clip);
            if (cell == ClipCell.Hidden)
            {
                return cell;
            }
            if (cell != ClipCell.Inside)
            {
                result = cell;
            }
            tileClip = clip.Next;
        }
        return result;
    }

    private ClipCell GetCell(Rect32 pixels, in TileClip clip)
    {
        ref readonly var tiles = ref _cache[clip.Tiles];
        var (columns, rows) = (tiles.GridSize.Width, tiles.GridSize.Height);
        int left = (pixels.Left - clip.Origin.X) >> 4, top = (pixels.Top - clip.Origin.Y) >> 4;
        int right = (pixels.Right - 1 - clip.Origin.X) >> 4, bottom = (pixels.Bottom - 1 - clip.Origin.Y) >> 4;
        var isAround = left < 0 || top < 0 || right >= columns || bottom >= rows;
        (left, top, right, bottom) = (Math.Max(left, 0), Math.Max(top, 0), Math.Min(right, columns - 1), Math.Min(bottom, rows - 1));
        var result = ClipCell.Hidden;
        if (left <= right && top <= bottom)
        {
            // All cells must be the same as the first one, and as the ones around the grid.
            var cells = _cache.GetCells(tiles);
            result = cells[top * columns + left];
            if (result == ClipCell.Coverage || (isAround && result == ClipCell.Inside))
            {
                result = ClipCell.Edges;
            }
            for (var row = top; row <= bottom && result != ClipCell.Edges; row++)
            {
                _looksLeft--;
                if (_looksLeft <= 0 || cells.Slice(row * columns + left, right - left + 1).ContainsAnyExcept(result))
                {
                    result = ClipCell.Edges;
                }
            }
        }
        _looksLeft--;
        return !clip.IsOut || result == ClipCell.Edges ? result : result == ClipCell.Inside ? ClipCell.Hidden : ClipCell.Inside;
    }

    /// <summary>What a clip lets through.</summary>
    /// <remarks>The lists of the seamless layers compare all of its bytes, so each one belongs to a field.</remarks>
    internal struct ClipState
    {
        /// <summary>Nothing outside is visible.</summary>
        public RectF64 Rect;

        /// <summary>The pixels that <see cref="Rect"/> touches.</summary>
        public Rect32 Pixels;

        /// <summary>Those of them that the frame draws. In a complete frame, it is all of them.</summary>
        public Rect32 Drawn;

        /// <summary>The pixels in which the clip hides nothing. With tiles, only they know.</summary>
        public Rect32 Solid;

        /// <summary>The first shape that hides something too.</summary>
        public uint Shape;

        /// <summary>How many shapes there are from this one on.</summary>
        public int ShapeCount;

        /// <summary>Whether the first shape is the one of this clip, and not of one around it.</summary>
        public bool IsOwnShape
        {
            readonly get => _isOwnShape != 0;
            set => _isOwnShape = value ? 1u : 0;
        }

        private uint _isOwnShape;

        /// <summary>The clip around it, if it has a shape of its own.</summary>
        public int Outer;

        /// <summary>The innermost one of its clips with tiles, starting with 1, or 0 for none.</summary>
        public int TileClip;

        /// <summary>The same clip without all clips that have tiles, if there are some. It is right for the pixels that are inside of these.</summary>
        public int Inner;

        public uint Reserved0;
        public uint Reserved1;
    }

    /// <summary>A clip with tiles.</summary>
    private struct TileClip
    {
        /// <summary>The index in the cache.</summary>
        public int Tiles;

        /// <summary>The first pixel of the grid.</summary>
        public Point32 Origin;

        /// <summary>The one around it, starting with 1, or 0 for none.</summary>
        public int Next;

        /// <summary>Whether it hides what is inside.</summary>
        public bool IsOut;

        /// <summary>Whether it has sharp edges.</summary>
        public bool IsSharp;

        /// <summary>The path, or none for a rectangle.</summary>
        public PicturePath Path;

        public FillRule FillRule;
        public Matrix3x2F64 Transform;
    }

    /// <summary>What a rectangle of whole pixels in a clip with tiles belongs to.</summary>
    private readonly struct PartInTiles
    {
        public Point32 Origin { get; init; }

        /// <summary>The draw for what the tiles cut. The one for what is inside of them follows.</summary>
        public int Draw { get; init; }

        public int Clip { get; init; }

        /// <summary>Whether it is completely inside of a shape that hides what is below.</summary>
        public bool IsOpaque { get; init; }

        public bool IsFormula { get; init; }
        public bool IsTurned { get; init; }
        public int Shape { get; init; }
    }
}
