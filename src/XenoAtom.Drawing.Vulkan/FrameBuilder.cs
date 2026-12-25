// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Turns the commands of a picture into what the shaders read. It knows no object of the GPU.</summary>
/// <param name="cache">What makes the tiles and keeps them.</param>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer. What does not fit is not drawn.</param>
internal sealed class FrameBuilder(TileCache cache, uint maxBufferSize = FrameBuilder.MinBufferSize)
{
    /// <summary>What every device offers at least for <c>maxBufferSize</c>.</summary>
    public const uint MinBufferSize = 1 << 27;

    private const int TileSize = TileBuilder.TileSize;

    // A smaller rectangle in a shape is not worth the quads around it.
    private const int MinInnerSize = 24;

    // The middle of a formula, and the four parts around it.
    private const int MaxInstancesPerFormula = 5;

    private readonly TileCache _cache = cache;
    private readonly int _maxInstances = GetMaxCount<GpuInstance>(maxBufferSize);
    private readonly int _maxDraws = Math.Min(GetMaxCount<GpuDraw>(maxBufferSize), GpuInstance.MaxDraws);
    private readonly int _maxClips = GetMaxCount<GpuClip>(maxBufferSize);
    private readonly int _maxShapes = GetMaxCount<GpuShape>(maxBufferSize);
    private readonly int _maxNewEdges = GetMaxCount<TileEdge>(maxBufferSize);
    private UnsafeList<ClipState> _clips = new();
    private UnsafeList<int> _clipIndices = new();
    private UnsafeList<WaitingTiles> _waiting = new();
    private UnsafeList<GpuInstance> _otherInstances = new();
    private int _laterInstances;
    private bool _hasDepth;
    private bool _isEncoded;
    private bool _isClipped;
    private Color _lastColor;
    private Vector4 _lastValues;

    /// <summary>Rectangles of whole pixels with an opaque paint. They need a target with a depth, and hide what is below them.</summary>
    public UnsafeList<GpuInstance> Solids = new();

    /// <summary>All others, which are blended in their order.</summary>
    public UnsafeList<GpuInstance> Instances = new();

    public UnsafeList<GpuDraw> Draws = new();
    public UnsafeList<GpuClip> Clips = new();
    public UnsafeList<GpuShape> Shapes = new();

    /// <summary>The paints of the draws that are not one color.</summary>
    public readonly PaintTable Paints = new(maxBufferSize);

    /// <summary>Builds a frame.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="view">The pixels of the target.</param>
    /// <param name="hasDepth">Whether the target has a depth.</param>
    /// <param name="isEncoded">Whether the target gets the numbers of sRGB, and not linear light.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    public void Build(in PictureContent content, in Matrix3x2F64 matrix, Rect32 view, bool hasDepth, bool isEncoded = false, bool isClipped = false)
    {
        Solids.Clear();
        Instances.Clear();
        Draws.Clear();
        Clips.Clear();
        Shapes.Clear();
        _clips.Clear();
        _clipIndices.Clear();
        _waiting.Clear();
        _laterInstances = 0;
        (_hasDepth, _isEncoded, _isClipped) = (hasDepth, isEncoded, isClipped);
        (_lastColor, _lastValues) = (default, default);
        Paints.Begin(isEncoded, isClipped);
        AddClip(view, view, GpuShape.None);
        Add(content, matrix, 0);
        if (_waiting.Count > 0)
        {
            _cache.MakeTiles(_maxNewEdges);
            AddWaitingTiles();
        }
    }

    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip)
    {
        // The clips of the picture follow each other, so the ones around a clip are already there.
        var firstClip = _clipIndices.Count;
        foreach (ref readonly var clip in content.Clips)
        {
            if (_clips.Count >= _maxClips || Shapes.Count >= _maxShapes)
            {
                return;
            }
            _clipIndices.Add(AddClip(content, clip, matrix, clip.Parent == 0 ? outerClip : _clipIndices[firstClip + clip.Parent - 1]));
        }

        foreach (ref readonly var command in content.Commands)
        {
            var clip = command.Clip == 0 ? outerClip : _clipIndices[firstClip + command.Clip - 1];
            if (_clips[clip].Pixels.IsEmpty)
            {
                continue;
            }
            if (Draws.Count >= _maxDraws || Shapes.Count >= _maxShapes || Paints.IsFull || Math.Max(Instances.Count, Solids.Count) > _maxInstances - MaxInstancesPerFormula)
            {
                break;
            }

            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            switch (command.Kind)
            {
                case PictureCommandKind.Path:
                    AddPath((GeometryPath)content.Objects[command.Shape], content, command, transform, clip);
                    break;
                case PictureCommandKind.Picture:
                    var picture = (Picture)content.Objects[command.Shape];
                    if (!RectF64.Intersect(transform.TransformBounds(picture.Bounds), _clips[clip].Rect).IsEmpty)
                    {
                        Add(picture.Content, transform, clip);
                    }
                    break;
                default:
                    AddShape(content, command, transform, clip);
                    break;
            }
        }
        _clipIndices.UnsafeSetCount(firstClip);
    }

    private void AddShape(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ShapeFormula formula;
        bool isFormula;
        if (command.Kind == PictureCommandKind.Line)
        {
            var (from, to) = content.GetLine(command.Shape);
            isFormula = ShapeFormula.TryCreate(from, to, content.GetStroke(command.Stroke), transform, out formula);
        }
        else if (command is { Kind: PictureCommandKind.Rect, Stroke: 0 } && transform.IsAxisAligned)
        {
            AddRect(transform.TransformBounds(content.GetRect(command.Shape)), new(content, command, transform), clip);
            return;
        }
        else
        {
            var rect = content.GetRoundedRect(command.Kind, command.Shape);
            isFormula = command.Stroke == 0
                ? ShapeFormula.TryCreate(rect, transform, out formula)
                : ShapeFormula.TryCreate(rect, content.GetStroke(command.Stroke), transform, out formula);
        }

        if (isFormula)
        {
            AddFormula(formula, new(content, command, transform), clip);
        }
        else
        {
            AddShapeAsPath(content, command, transform, clip);
        }
    }

    private void AddPath(GeometryPath path, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        var placement = new TilePlacement(path.Bounds, stroke, transform, _clips[clip].Pixels);
        if (!placement.Visible.IsEmpty)
        {
            AddTiles(_cache.GetTiles(path, command.FillRule, stroke, placement), placement, new(content, command, transform), clip);
        }
    }

    private void AddShapeAsPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (from, to) = content.GetLine(command.Shape);
        var bounds = command.Kind == PictureCommandKind.Line ? RectF64.FromPoints(from, to) : content.GetRect(command.Shape);
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        var placement = new TilePlacement(bounds, stroke, transform, _clips[clip].Pixels);
        if (!placement.Visible.IsEmpty)
        {
            AddTiles(_cache.GetTiles(content, command, stroke, placement), placement, new(content, command, transform), clip);
        }
    }

    // A rectangle whose sides are horizontal and vertical, of any size.
    private void AddRect(RectF64 rect, in DrawPaint paint, int clip)
    {
        var visible = _clips[clip].Rect;
        if (RectF64.Intersect(rect, visible).IsEmpty)
        {
            return;
        }

        // A side that is outside of the clip can be anywhere, so let it be between two pixels.
        RectF64 all = _clips[clip].Pixels;
        rect = new(rect.Left <= visible.Left ? all.Left : rect.Left, rect.Top <= visible.Top ? all.Top : rect.Top,
            rect.Right >= visible.Right ? all.Right : rect.Right, rect.Bottom >= visible.Bottom ? all.Bottom : rect.Bottom);
        var pixels = rect.RoundOut();
        if (pixels == rect)
        {
            var draw = AddDraw(paint, pixels.TopLeft, clip);
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, paint.IsOpaque, clip);
        }
        else if (ShapeFormula.TryCreate(rect, Matrix3x2F64.Identity, out var formula))
        {
            AddFormula(formula, paint, clip);
        }
    }

    private void AddFormula(in ShapeFormula formula, in DrawPaint paint, int clip)
    {
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        var pixels = Rect32.Intersect(formula.Bounds.RoundOut(), clipState.Pixels);
        if (pixels.IsEmpty)
        {
            return;
        }

        var draw = AddDraw(paint, pixels.TopLeft, clip);
        var (shape, isTurned) = (Shapes.Count, formula.IsTurned);
        Shapes.Add(formula.Shape);

        // The formula is only needed around the middle of a large shape.
        var inner = Rect32.Intersect(RoundIn(formula.Inner), pixels);
        if (inner.Width < MinInnerSize || inner.Height < MinInnerSize)
        {
            AddPart(pixels);
            return;
        }
        AddPart(new(pixels.Left, pixels.Top, pixels.Right, inner.Top));
        AddPart(new(pixels.Left, inner.Top, inner.Left, inner.Bottom));
        AddPart(new(inner.Right, inner.Top, pixels.Right, inner.Bottom));
        AddPart(new(pixels.Left, inner.Bottom, pixels.Right, pixels.Bottom));
        if (!formula.IsHollow)
        {
            AddSolid(inner.Offset(new(-pixels.Left, -pixels.Top)), pixels.TopLeft, draw, paint.IsOpaque, clip);
        }

        void AddPart(Rect32 part)
        {
            if (!part.IsEmpty)
            {
                Instances.Add(GpuInstance.CreateShape(part.Left - pixels.Left, part.Top - pixels.Top, part.Width, part.Height, shape, isTurned, draw));
            }
        }
    }

    // The tiles that are not ready get their draw, which is their place in the order, and everything else later.
    private void AddTiles(int index, in TilePlacement placement, in DrawPaint paint, int clip)
    {
        var draw = AddDraw(paint, default, clip);
        var tiles = new WaitingTiles { Index = index, Place = new(placement.X, placement.Y), IsOpaque = paint.IsOpaque, Clip = clip, Draw = draw, InstanceCount = Instances.Count };
        if (_cache[index].Job < 0)
        {
            AddTiles(tiles);
        }
        else
        {
            _waiting.Add(tiles);
        }
    }

    // Puts the tiles that were not ready between the instances that were.
    private void AddWaitingTiles()
    {
        (Instances, _otherInstances) = (_otherInstances, Instances);
        Instances.Clear();
        var count = 0;
        foreach (ref readonly var tiles in _waiting.AsSpan())
        {
            AddReady(tiles.InstanceCount);
            AddTiles(tiles);
        }
        AddReady(_otherInstances.Count);

        void AddReady(int end)
        {
            var instances = _otherInstances.AsSpan()[count..end];
            count = end;
            _laterInstances = _otherInstances.Count - end;
            var first = Instances.Count;
            Instances.UnsafeSetCount(first + instances.Length);
            instances.CopyTo(Instances.AsSpan()[first..]);
        }
    }

    private void AddTiles(in WaitingTiles item)
    {
        ref var tiles = ref _cache[item.Index];
        var count = tiles.SolidCount + tiles.TileCount;
        if (count == 0 || count > _maxInstances - Math.Max(Instances.Count + _laterInstances, Solids.Count))
        {
            return;
        }

        var (isOpaque, clip, draw) = (item.IsOpaque, item.Clip, item.Draw);
        var origin = new Point32(tiles.Origin.X + item.Place.X, tiles.Origin.Y + item.Place.Y);
        Draws.UnsafeGetRefAt(draw) = Draws.UnsafeGetRefAt(draw).WithOrigin(origin);
        foreach (ref readonly var instance in _cache.GetSolids(tiles))
        {
            AddSolid(Rect32.FromSize((int)(instance.Place & 0xFFFF), (int)(instance.Place >> 16), (int)(instance.Data & 0xFFFF), (int)(instance.Data >> 16)), origin, draw, isOpaque, clip);
        }

        // The atlas only has whole pixels.
        var visible = _clips[clip].Pixels;
        var region = tiles.Region.Offset(new(item.Place.X, item.Place.Y));
        var instances = _cache.GetInstances(ref tiles, canUseAtlas: _clips[clip].Solid.Contains(Rect32.Intersect(region, visible)));
        count = Instances.Count;
        Instances.UnsafeSetCount(count + instances.Length);
        var result = Instances.AsSpan()[count..];
        if (visible.Contains(region))
        {
            GpuInstance.PlaceAll(instances, result, tiles.FirstEdge, draw);
        }
        else
        {
            Instances.UnsafeSetCount(count + GpuInstance.PlaceVisible(instances, result, tiles.FirstEdge, draw, visible.Offset(new(-origin.X, -origin.Y))));
        }
    }

    private int AddDraw(in DrawPaint paint, Point32 origin, int clip)
    {
        Draws.Add(new(paint.Source is null ? GetValues(paint.Color) : new(Paints.Add(paint.Source, paint.Matrix), 0, 0, -paint.Color.A), origin, clip));
        return Draws.Count - 1;
    }

    // What the target gets, multiplied by the alpha.
    private Vector4 GetValues(Color color)
    {
        if (!_isEncoded && !_isClipped)
        {
            return color.ToPremultiplied();
        }
        if (color != _lastColor)
        {
            _lastColor = color;
            var values = color.ToLinear();
            if (_isClipped)
            {
                // The GPU would do it too late, after the color is multiplied by the share of a pixel.
                values = Vector4.Clamp(values, Vector4.Zero, Vector4.One);
            }
            if (_isEncoded)
            {
                var (red, green, blue) = Color.FromLinear(values.X, values.Y, values.Z).ToSrgbF32();
                values = new(red, green, blue, values.W);
            }
            _lastValues = new(values.AsVector3() * values.W, values.W);
        }
        return _lastValues;
    }

    // Whole pixels, from the origin of their draw.
    private void AddSolid(Rect32 rect, Point32 origin, int draw, bool isOpaque, int clip)
    {
        var instance = GpuInstance.CreateSolid(rect.Left, rect.Top, rect.Width, rect.Height, draw);
        if (_hasDepth && isOpaque)
        {
            // The clip cuts it in the shader. What it only hides partly is blended.
            Solids.Add(instance);
            if (_clips.UnsafeGetRefAt(clip).Solid.Contains(rect.Offset(new(origin.X, origin.Y))))
            {
                return;
            }
        }
        Instances.Add(instance);
    }

    private int AddClip(in PictureContent content, in PictureClip clip, in Matrix3x2F64 matrix, int parent)
    {
        var outer = _clips[parent];
        if (clip.Bounds.IsEmpty)
        {
            return AddClip(default, default, GpuShape.None);
        }

        var transform = content.GetTransform(clip.Transform) * matrix;
        var shape = content.GetRoundedRect(clip.Kind, clip.Shape);
        if (shape.IsRect && transform.IsAxisAligned)
        {
            var rect = RectF64.Intersect(transform.TransformBounds(shape.Rect), outer.Rect);
            return AddClip(rect, Rect32.Intersect(RoundIn(rect), outer.Solid), outer.Shape);
        }
        if (!ShapeFormula.TryCreate(shape, transform, out var formula))
        {
            // Too large, or almost a line: its bounds are the best that there is.
            var bounds = transform.TransformBounds(shape.Rect);
            return AddClip(RectF64.Intersect(bounds, outer.Rect), default, outer.Shape);
        }
        formula.Shape.Next = outer.Shape;
        Shapes.Add(formula.Shape);
        return AddClip(RectF64.Intersect(formula.Bounds, outer.Rect), Rect32.Intersect(RoundIn(formula.Inner), outer.Solid), (uint)Shapes.Count - 1);
    }

    private int AddClip(RectF64 rect, Rect32 solid, uint shape)
    {
        _clips.Add(new() { Rect = rect, Pixels = rect.RoundOut(), Solid = solid, Shape = shape });
        Clips.Add(new(rect, solid, shape));
        return _clips.Count - 1;
    }

    private static int GetMaxCount<T>(uint bufferSize) where T : unmanaged => (int)Math.Min(bufferSize / (uint)Unsafe.SizeOf<T>(), Array.MaxLength / 2);

    // The pixels that are completely in a rectangle.
    private static Rect32 RoundIn(RectF64 rect) => new RectF64(Math.Ceiling(rect.Left), Math.Ceiling(rect.Top), Math.Floor(rect.Right), Math.Floor(rect.Bottom)).RoundOut();

    private struct WaitingTiles
    {
        /// <summary>The index in the cache.</summary>
        public int Index;

        /// <summary>By how many pixels they are moved.</summary>
        public Point32 Place;

        public bool IsOpaque;
        public int Clip;
        public int Draw;

        /// <summary>How many of the instances that were ready are below them.</summary>
        public int InstanceCount;
    }

    private struct ClipState
    {
        /// <summary>Nothing outside is visible.</summary>
        public RectF64 Rect;

        /// <summary>The pixels that <see cref="Rect"/> touches.</summary>
        public Rect32 Pixels;

        /// <summary>The pixels in which the clip hides nothing.</summary>
        public Rect32 Solid;

        /// <summary>The first shape that hides something too.</summary>
        public uint Shape;
    }
}
