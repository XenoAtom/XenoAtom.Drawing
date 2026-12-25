// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Turns the commands of a picture into what the shaders read. It creates no object of the GPU.</summary>
/// <param name="cache">What makes the tiles and keeps them.</param>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer. What does not fit is not drawn.</param>
/// <param name="images">What has the places of the images, or null for a frame builder without a renderer.</param>
/// <param name="maxTextures">How many textures a shader can read.</param>
/// <param name="device">Whose textures the application can draw, or null for none.</param>
internal sealed partial class FrameBuilder(TileCache cache, uint maxBufferSize = FrameBuilder.MinBufferSize, ImageCache? images = null, int maxTextures = 1, GraphicsDevice? device = null)
{
    /// <summary>What every device offers at least for <c>maxBufferSize</c>.</summary>
    public const uint MinBufferSize = 1 << 27;

    private const int TileSize = TileBuilder.TileSize;

    // A smaller rectangle in a shape is not worth the quads around it.
    private const int MinInnerSize = 24;

    // The middle of a formula, and the four parts around it.
    private const int MaxInstancesPerFormula = 5;

    // The left corners of a clip and the right ones can need a formula each.
    private const int MaxPartsPerClip = 2;

    /// <summary>How many shapes that are not rectangles can cut the same pixels. What is in more clips is hidden.</summary>
    internal const int MaxShapesPerClip = 64;

    private readonly TileCache _cache = cache;
    private readonly ImageCache _images = images ?? new(4096);
    private readonly int _maxInstances = GetMaxCount<GpuInstance>(maxBufferSize);
    private readonly int _maxDraws = Math.Min(GetMaxCount<GpuDraw>(maxBufferSize), GpuInstance.MaxDraws);
    private readonly int _maxClips = GetMaxCount<GpuClip>(maxBufferSize);
    private readonly int _maxShapes = GetMaxCount<GpuShape>(maxBufferSize);
    private readonly int _maxNewEdges = (int)(maxBufferSize / (uint)Unsafe.SizeOf<TileEdge>());
    private UnsafeList<ClipState> _clips = new();
    private UnsafeList<int> _clipIndices = new();
    private UnsafeList<WaitingTiles> _waiting = new();
    private UnsafeList<GpuInstance> _otherInstances = new();
    private int _laterInstances;
    private int _commandsLeft;
    private int _clipsLeft;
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
    /// <param name="bits">How many bits the final target has for a number, if gradients need a pattern against bands: 8, 10 or 0.</param>
    /// <param name="text">How glyphs are drawn.</param>
    public void Build(in PictureContent content, in Matrix3x2F64 matrix, Rect32 view, bool hasDepth, bool isEncoded = false, bool isClipped = false, int bits = 0, TextOptions text = default)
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
        (_commandsLeft, _clipsLeft) = (_maxDraws, _maxClips);
        (_hasDepth, _isEncoded, _isClipped) = (hasDepth, isEncoded, isClipped);
        (_textWeight, _textLook) = (isEncoded ? 0 : (uint)Math.Round(text.Weight * byte.MaxValue), text.Look);
        (_lastColor, _lastValues) = (default, default);
        Paints.Begin(isEncoded, isClipped, bits);
        Images.Begin();
        AddClip(new ClipState { Rect = view, Pixels = view, Solid = view, Shape = GpuShape.None });
        if (matrix.IsFinite)
        {
            Add(content, matrix, 0);
        }
        if (_waiting.Count > 0 || _cache.HasWaitingImages)
        {
            _cache.MakeTiles(_maxNewEdges);
            AddWaitingTiles();
        }
    }

    // A frame can have 10,000 shapes, so their way through this loop is inlined, and what is rarer or larger is called. The attributes say so,
    // because the JIT alone decided it anew with each change of the loop, up to 25 % slower, and NativeAOT has no profile to decide with.
    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip)
    {
        // The clips of the picture follow each other, so the ones around a clip are already there.
        var firstClip = _clipIndices.Count;
        foreach (ref readonly var clip in content.Clips)
        {
            // A clip that hides nothing takes no place, but each copy of a picture has to look at it again.
            if (_clipsLeft == 0 || _clips.Count > _maxClips - MaxPartsPerClip || Shapes.Count > _maxShapes - MaxPartsPerClip)
            {
                return;
            }
            _clipsLeft--;
            _clipIndices.Add(AddClip(content, clip, matrix, clip.Parent == 0 ? outerClip : _clipIndices[firstClip + clip.Parent - 1]));
        }

        var hasFailedImages = _images.HasFailedImages;
        foreach (ref readonly var command in content.Commands)
        {
            // A picture can draw two copies of another, down to 64 levels. Even invisible commands count.
            if (_commandsLeft == 0)
            {
                break;
            }
            _commandsLeft--;
            var clip = command.Clip == 0 ? outerClip : _clipIndices[firstClip + command.Clip - 1];
            if (_clips[clip].Pixels.IsEmpty)
            {
                continue;
            }
            if (Shapes.Count >= _maxShapes || Math.Max(Instances.Count, Solids.Count) > _maxInstances - MaxInstancesPerFormula)
            {
                break;
            }
            if (hasFailedImages && command.HasSource && HasFailed(content, command))
            {
                continue;
            }

            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            switch (command.Kind)
            {
                case PictureCommandKind.Path:
                    AddPath((GeometryPath)content.Objects[command.Shape], content, command, transform, clip);
                    break;
                case PictureCommandKind.Picture:
                    AddPicture((Picture)content.Objects[command.Shape], transform, clip);
                    break;
                case PictureCommandKind.Glyphs:
                    AddGlyphs((GlyphRun)content.Objects[command.Shape], content, command, transform, clip);
                    break;
                case PictureCommandKind.Image or PictureCommandKind.ImageInParts:
                    AddImageShape(content, command, transform, clip);
                    break;
                default:
                    AddShape(content, command, transform, clip);
                    break;
            }
        }
        _clipIndices.UnsafeSetCount(firstClip);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddPicture(Picture picture, in Matrix3x2F64 transform, int clip)
    {
        if (!RectF64.Intersect(transform.TransformBounds(picture.OuterBounds), _clips[clip].Rect).IsEmpty)
        {
            Add(picture.Content, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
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
            AddRect(transform.TransformBounds(content.GetRect(command.Shape)), content, command, transform, clip);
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
            AddFormula(formula, content, command, transform, clip);
        }
        else
        {
            AddShapeAsPath(content, command, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddPath(GeometryPath path, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        var placement = new TilePlacement(path.Bounds, stroke, transform, _clips[clip].Pixels);
        if (!placement.Visible.IsEmpty)
        {
            AddTiles(_cache.GetTiles(path, command.FillRule, stroke, placement), placement, content, command, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddShapeAsPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (from, to) = content.GetLine(command.Shape);
        var bounds = command.Kind == PictureCommandKind.Line ? RectF64.FromPoints(from, to) : content.GetRect(command.Shape);
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        var placement = new TilePlacement(bounds, stroke, transform, _clips[clip].Pixels);
        if (!placement.Visible.IsEmpty)
        {
            AddTiles(_cache.GetTiles(content, command, stroke, placement), placement, content, command, transform, clip);
        }
    }

    // A rectangle whose sides are horizontal and vertical, of any size.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddRect(RectF64 rect, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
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
            var draw = AddDraw(content, command, transform, pixels.TopLeft, clip);
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, content.IsOpaque(command), clip);
        }
        else if (ShapeFormula.TryCreate(rect, Matrix3x2F64.Identity, out var formula))
        {
            AddFormula(formula, content, command, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddFormula(in ShapeFormula formula, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        var pixels = Rect32.Intersect(formula.Bounds.RoundOut(), clipState.Pixels);
        if (pixels.IsEmpty)
        {
            return;
        }

        var draw = AddDraw(content, command, transform, pixels.TopLeft, clip);
        var (shape, isTurned) = (Shapes.Count, formula.IsTurned);
        Shapes.Add(formula.Shape);

        // The formula is only needed around the middle of a large shape.
        var inner = Rect32.Intersect(RoundIn(formula.Inner), pixels);
        if (inner.Width < MinInnerSize || inner.Height < MinInnerSize)
        {
            Instances.Add(GpuInstance.CreateShape(0, 0, pixels.Width, pixels.Height, shape, isTurned, draw)); // Most shapes: they skip the checks of a part
            return;
        }
        AddPart(new(pixels.Left, pixels.Top, pixels.Right, inner.Top));
        AddPart(new(pixels.Left, inner.Top, inner.Left, inner.Bottom));
        AddPart(new(inner.Right, inner.Top, pixels.Right, inner.Bottom));
        AddPart(new(pixels.Left, inner.Bottom, pixels.Right, pixels.Bottom));
        if (!formula.IsHollow)
        {
            AddSolid(inner.Offset(new(-pixels.Left, -pixels.Top)), pixels.TopLeft, draw, content.IsOpaque(command), clip);
        }

        void AddPart(Rect32 part)
        {
            if (!part.IsEmpty)
            {
                Instances.Add(GpuInstance.CreateShape(part.Left - pixels.Left, part.Top - pixels.Top, part.Width, part.Height, shape, isTurned, draw));
            }
        }
    }

    // The tiles that are not ready get their draw, which is their place in the order, and everything else later, also the origin of the draw.
    private void AddTiles(int index, in TilePlacement placement, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var cached = ref _cache[index];
        var isReady = cached.Job < 0;
        var place = new Size32(placement.X, placement.Y);
        var draw = AddDraw(content, command, transform, isReady ? cached.Origin + place : default, clip);
        var tiles = new WaitingTiles { Index = index, Place = place, IsOpaque = content.IsOpaque(command), Clip = clip, Draw = draw, InstanceCount = Instances.Count };
        if (isReady)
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
            ref var draw = ref Draws.UnsafeGetRefAt(tiles.Draw);
            draw = draw.WithOrigin(_cache[tiles.Index].Origin + tiles.Place);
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
        var origin = tiles.Origin + item.Place;
        foreach (ref readonly var instance in _cache.GetSolids(tiles))
        {
            AddSolid(Rect32.FromSize((int)(instance.Place & 0xFFFF), (int)(instance.Place >> 16), (int)(instance.Data & 0xFFFF), (int)(instance.Data >> 16)), origin, draw, isOpaque, clip);
        }

        // The atlas only has whole pixels.
        var visible = _clips[clip].Pixels;
        var region = tiles.Region.Offset(item.Place);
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

    // The paint comes as the command that has it, with its picture and matrix. A struct for the three, or for the color, made a frame 4 % slower.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AddDraw(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, Point32 origin, int clip)
    {
        Draws.Add(new(command.HasSource ? AddPaint(content, command, transform) : GetValues(command.Color), origin, clip));
        return Draws.Count - 1;
    }

    // What a draw has instead of a color.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Vector4 AddPaint(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int glyphsLeft = 0)
    {
        var index = command.IsImage ? AddImage(content, command, transform)
            : content.GetSource(command) is ImagePattern pattern ? AddPattern(pattern, transform)
            : Paints.Add(content.GetSource(command), transform);
        if (Paints.IsFull)
        {
            // Finish this draw, including its glyphs, but never exceed the command budget.
            _commandsLeft = Math.Min(_commandsLeft, glyphsLeft);
        }
        return new(index, 0, 0, -command.Opacity);
    }

    // What the target gets, multiplied by the alpha.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector4 GetValues(Color color) => _isEncoded || _isClipped ? GetConvertedValues(color) : color.ToPremultiplied();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Vector4 GetConvertedValues(Color color)
    {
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
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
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
        => clip.Bounds.IsEmpty ? AddClipThatHidesAll() : AddClip(content.GetRoundedRect(clip.Kind, clip.Shape), content.GetTransform(clip.Transform) * matrix, parent);

    private int AddClip(in RoundedRectF64 shape, in Matrix3x2F64 transform, int parent)
    {
        if (shape.IsRect && transform.IsAxisAligned)
        {
            var rect = transform.TransformBounds(shape.Rect);
            return AddClip(rect, RoundIn(rect), ref Unsafe.NullRef<GpuShape>(), parent);
        }
        if (ShapeFormula.TryCreate(shape, transform, out var formula))
        {
            return AddClip(formula.Bounds, RoundIn(formula.Inner), ref formula.Shape, parent);
        }
        if (!transform.TryInvert(out _))
        {
            return AddClipThatHidesAll();
        }

        var hasLeftCorner = shape.TopLeftRadius != default || shape.BottomLeftRadius != default;
        if (hasLeftCorner && (shape.TopRightRadius != default || shape.BottomRightRadius != default))
        {
            // Corners that reach beside each other have no formula together, but the ones of a side do.
            var left = AddClip(new RoundedRectF64(shape.Rect, shape.TopLeftRadius, default, default, shape.BottomLeftRadius), transform, parent);
            return AddClip(new RoundedRectF64(shape.Rect, default, shape.TopRightRadius, shape.BottomRightRadius, default), transform, left);
        }

        // Too large, or almost a line: its bounds are the best that there is.
        return AddClip(transform.TransformBounds(shape.Rect), default, ref Unsafe.NullRef<GpuShape>(), parent);
    }

    // Adds what is visible through a clip and the one around it: the bounds of its shape, the pixels in which it hides nothing, and the formula
    // of the shape if it is not a rectangle.
    private int AddClip(RectF64 rect, Rect32 solid, ref GpuShape shape, int parent)
    {
        var outer = _clips[parent];
        if (outer.Pixels.IsEmpty || solid.Contains(outer.Pixels))
        {
            return parent; // It changes nothing
        }

        rect = RectF64.Intersect(rect, outer.Rect);
        var clip = new ClipState { Rect = rect, Pixels = rect.RoundOut(), Solid = Rect32.Intersect(solid, outer.Solid), Shape = GpuShape.None };
        if (!outer.Solid.Contains(clip.Pixels))
        {
            (clip.Shape, clip.ShapeCount) = (outer.Shape, outer.ShapeCount);
        }
        if (!Unsafe.IsNullRef(ref shape))
        {
            // The shader looks at all of them for each pixel.
            if (clip.ShapeCount == MaxShapesPerClip)
            {
                return AddClipThatHidesAll();
            }
            shape.Next = clip.Shape;
            Shapes.Add(shape);
            (clip.Shape, clip.ShapeCount) = ((uint)Shapes.Count - 1, clip.ShapeCount + 1);
        }
        return AddClip(clip);
    }

    private int AddClipThatHidesAll() => AddClip(new ClipState { Shape = GpuShape.None });

    private int AddClip(in ClipState clip)
    {
        _clips.Add(clip);
        Clips.Add(new(clip.Rect, clip.Solid, clip.Shape));
        return _clips.Count - 1;
    }

    // WriteTransient first takes a span of bytes, even on a device with larger buffers.
    internal static int GetMaxCount<T>(uint bufferSize) where T : unmanaged => (int)Math.Min(bufferSize, int.MaxValue) / Unsafe.SizeOf<T>();

    // The pixels that are completely in a rectangle.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Rect32 RoundIn(RectF64 rect) => new RectF64(Math.Ceiling(rect.Left), Math.Ceiling(rect.Top), Math.Floor(rect.Right), Math.Floor(rect.Bottom)).RoundOut();

    private struct WaitingTiles
    {
        /// <summary>The index in the cache.</summary>
        public int Index;

        /// <summary>By how many pixels they are moved.</summary>
        public Size32 Place;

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

        /// <summary>How many shapes there are from this one on.</summary>
        public int ShapeCount;
    }
}
