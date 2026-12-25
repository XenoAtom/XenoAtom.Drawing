// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Turns the commands of a picture into what the shaders read. It knows no object of the GPU.</summary>
/// <param name="tiler">What makes the tiles.</param>
internal sealed class FrameBuilder(PathTiler tiler)
{
    private const int TileSize = TileBuilder.TileSize;

    // A smaller rectangle in a shape is not worth a draw of its own.
    private const int MinSolidSize = 8;

    private readonly PathTiler _tiler = tiler;
    private readonly TileList _tiles = new();
    private readonly PathBuilder _path = new();
    private UnsafeList<ClipState> _clips = new();
    private UnsafeList<int> _clipIndices = new();
    private Rect32 _view;
    private bool _hasDepth;

    /// <summary>Rectangles of whole pixels with an opaque color. They need a target with a depth, and hide what is below them.</summary>
    public UnsafeList<GpuInstance> Solids = new();

    /// <summary>All others, which are blended in their order.</summary>
    public UnsafeList<GpuInstance> Instances = new();

    public UnsafeList<GpuDraw> Draws = new();
    public UnsafeList<GpuClip> Clips = new();
    public UnsafeList<GpuShape> Shapes = new();

    public ReadOnlySpan<TileEdge> Edges => _tiles.Edges.AsSpan();

    /// <summary>Builds a frame.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="view">The pixels of the target.</param>
    /// <param name="hasDepth">Whether the target has a depth.</param>
    public void Build(in PictureContent content, in Matrix3x2F64 matrix, Rect32 view, bool hasDepth)
    {
        Solids.Clear();
        Instances.Clear();
        Draws.Clear();
        Clips.Clear();
        Shapes.Clear();
        _clips.Clear();
        _clipIndices.Clear();
        _tiles.Clear();
        _view = view;
        _hasDepth = hasDepth;
        AddClip(view, view, GpuShape.None);
        Add(content, matrix, 0);
    }

    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip)
    {
        // The clips of the picture follow each other, so the ones around a clip are already there.
        var firstClip = _clipIndices.Count;
        foreach (ref readonly var clip in content.Clips)
        {
            _clipIndices.Add(AddClip(content, clip, matrix, clip.Parent == 0 ? outerClip : _clipIndices[firstClip + clip.Parent - 1]));
        }

        foreach (ref readonly var command in content.Commands)
        {
            var clip = command.Clip == 0 ? outerClip : _clipIndices[firstClip + command.Clip - 1];
            if (_clips[clip].Pixels.IsEmpty)
            {
                continue;
            }

            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            switch (command.Kind)
            {
                case PictureCommandKind.Path:
                    var path = (GeometryPath)content.Objects[command.Shape];
                    var isAdded = command.Stroke == 0
                        ? _tiler.TryAdd(path, command.FillRule, transform, _clips[clip].Pixels, _tiles, out var origin)
                        : _tiler.TryAdd(path, content.GetStroke(command.Stroke), transform, _clips[clip].Pixels, _tiles, out origin);
                    if (isAdded)
                    {
                        AddTiles(command, origin, clip);
                    }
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
            AddRect(transform.TransformBounds(content.GetRect(command.Shape)), command.Color, clip);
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
            AddFormula(formula, command.Color, clip);
        }
        else
        {
            AddShapeAsPath(content, command, transform, clip);
        }
    }

    private void AddShapeAsPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        _path.Clear();
        var bounds = content.GetRect(command.Shape);
        switch (command.Kind)
        {
            case PictureCommandKind.Line:
                var (from, to) = content.GetLine(command.Shape);
                _path.MoveTo(from).LineTo(to);
                bounds = RectF64.FromPoints(from, to);
                break;
            case PictureCommandKind.Rect:
                _path.AddRect(bounds);
                break;
            case PictureCommandKind.Ellipse:
                _path.AddEllipse(bounds);
                break;
            default:
                _path.AddRoundedRect(content.GetRoundedRect(command.Kind, command.Shape));
                break;
        }

        var isAdded = command.Stroke == 0
            ? _tiler.TryAdd(_path, bounds, isConvex: true, FillRule.NonZero, transform, _clips[clip].Pixels, _tiles, out var origin)
            : _tiler.TryAdd(_path, bounds, content.GetStroke(command.Stroke), transform, _clips[clip].Pixels, _tiles, out origin);
        if (isAdded)
        {
            AddTiles(command, origin, clip);
        }
    }

    // A rectangle whose sides are horizontal and vertical, of any size.
    private void AddRect(RectF64 rect, Color color, int clip)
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
            var draw = AddDraw(color, pixels.TopLeft, clip);
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, color, clip);
        }
        else if (ShapeFormula.TryCreate(rect, Matrix3x2F64.Identity, out var formula))
        {
            AddFormula(formula, color, clip);
        }
    }

    private void AddFormula(in ShapeFormula formula, Color color, int clip)
    {
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        var pixels = Rect32.Intersect(formula.Bounds.RoundOut(), clipState.Pixels);
        if (pixels.IsEmpty)
        {
            return;
        }

        var draw = AddDraw(color, pixels.TopLeft, clip);
        Instances.Add(GpuInstance.CreateShape(pixels.Width, pixels.Height, Shapes.Count, formula.IsTurned, draw));
        Shapes.Add(formula.Shape);
        if (_hasDepth && color.A >= 1)
        {
            var solid = Rect32.Intersect(RoundIn(formula.Solid), clipState.Solid);
            if (solid.Width >= MinSolidSize && solid.Height >= MinSolidSize)
            {
                Solids.Add(GpuInstance.CreateSolid(solid.Left - pixels.Left, solid.Top - pixels.Top, solid.Width, solid.Height, draw));
            }
        }
    }

    // Tiles that were just made.
    private void AddTiles(in PictureCommand command, Point32 origin, int clip)
    {
        var spans = _tiles.Spans.AsSpan();
        var tiles = _tiles.Tiles.AsSpan();
        if (spans.Length + tiles.Length > 0)
        {
            var draw = AddDraw(command.Color, origin, clip);
            foreach (ref readonly var span in spans)
            {
                AddSolid(Rect32.FromSize(span.Column * TileSize, span.Row * TileSize, span.Width * TileSize, TileSize), origin, draw, command.Color, clip);
            }

            var count = Instances.Count;
            Instances.UnsafeSetCount(count + tiles.Length);
            var instances = Instances.AsSpan()[count..];
            var fillRule = command.Stroke == 0 ? command.FillRule : FillRule.NonZero;
            for (var i = 0; i < tiles.Length; i++)
            {
                instances[i] = GpuInstance.CreateTile(tiles[i], fillRule, 0, draw);
            }
        }
        _tiles.Tiles.Clear();
        _tiles.Spans.Clear();
    }

    private int AddDraw(Color color, Point32 origin, int clip)
    {
        Draws.Add(new(color.ToPremultiplied(), origin, clip));
        return Draws.Count - 1;
    }

    // Whole pixels, from the origin of their draw.
    private void AddSolid(Rect32 rect, Point32 origin, int draw, Color color, int clip)
    {
        var instance = GpuInstance.CreateSolid(rect.Left, rect.Top, rect.Width, rect.Height, draw);
        if (_hasDepth && color.A >= 1)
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
        return AddClip(RectF64.Intersect(formula.Bounds, outer.Rect), Rect32.Intersect(RoundIn(formula.Solid), outer.Solid), (uint)Shapes.Count - 1);
    }

    private int AddClip(RectF64 rect, Rect32 solid, uint shape)
    {
        _clips.Add(new() { Rect = rect, Pixels = rect.RoundOut(), Solid = solid, Shape = shape });
        Clips.Add(new(rect, solid, shape));
        return _clips.Count - 1;
    }

    // The pixels that are completely in a rectangle.
    private static Rect32 RoundIn(RectF64 rect) => new RectF64(Math.Ceiling(rect.Left), Math.Ceiling(rect.Top), Math.Floor(rect.Right), Math.Floor(rect.Bottom)).RoundOut();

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
