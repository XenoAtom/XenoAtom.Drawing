// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Turns the commands of a picture into what the shaders read. It creates no object of the GPU.</summary>
/// <param name="cache">What makes the tiles and keeps them.</param>
/// <param name="maxBufferSize">How many bytes a shader can read from a buffer. What does not fit is not drawn.</param>
/// <param name="images">What has the places of the images, or null for a frame builder without a renderer.</param>
/// <param name="maxTextures">How many textures a shader can read.</param>
/// <param name="device">Whose textures the application can draw, or null for none.</param>
internal sealed partial class FrameBuilder(TileCache cache, uint maxBufferSize = FrameBuilder.MinBufferSize, ImageCache? images = null, int maxTextures = 1, GraphicsDevice? device = null) : IDrawnPixels
{
    /// <summary>What every device offers at least for <c>maxBufferSize</c>.</summary>
    public const uint MinBufferSize = 1 << 27;

    private const int TileSize = TileBuilder.TileSize;

    // A smaller rectangle in a shape is not worth the quads around it.
    private const int MinInnerSize = 24;

    // The middle of a formula, and the four parts around it.
    private const int MaxInstancesPerFormula = 5;

    private readonly TileCache _cache = cache;
    private readonly ImageCache _images = images ?? new(4096);
    private int _maxInstances = GetMaxCount<GpuInstance>(maxBufferSize);
    private readonly int _maxDraws = Math.Min(GetMaxCount<GpuDraw>(maxBufferSize), GpuInstance.MaxDraws);
    private int _maxClips = GetMaxCount<GpuClip>(maxBufferSize);
    private int _maxShapes = GetMaxCount<GpuShape>(maxBufferSize);
    private readonly int _maxNewEdges = (int)(maxBufferSize / (uint)Unsafe.SizeOf<TileEdge>());
    private UnsafeList<WaitingTiles> _waiting = new();
    private UnsafeList<GpuInstance> _otherInstances = new();
    private int _laterInstances;
    private int _commandsLeft;
    private bool _hasDepth;
    private bool _isClipped;
    private BlurQuality _blurQuality;
    private ColorWay _colorWay;
    private Color _lastColor;
    private Vector4 _lastValues;

    /// <summary>Rectangles of whole pixels with an opaque paint. They need a target with a depth, and hide what is below them.</summary>
    public UnsafeList<GpuInstance> Solids = new();

    /// <summary>All others, which are blended in their order.</summary>
    public UnsafeList<GpuInstance> Instances = new();

    public UnsafeList<GpuDraw> Draws = new();
    public UnsafeList<GpuClip> Clips = new();
    public UnsafeList<GpuShape> Shapes = new();

    /// <summary>Gets how many bytes the last frame had in all lists, about. Those that are not counted have less than these.</summary>
    public long ListSize => (long)Unsafe.SizeOf<GpuInstance>() * (Solids.Count + (long)Instances.Count) + (long)Unsafe.SizeOf<GpuDraw>() * Draws.Count
        + (long)Unsafe.SizeOf<ClipState>() * _clips.Count + (long)Unsafe.SizeOf<GpuClip>() * Clips.Count + (long)Unsafe.SizeOf<GpuShape>() * Shapes.Count
        + (long)Unsafe.SizeOf<GpuPaint>() * Paints.Paints.Length + (long)Unsafe.SizeOf<GpuGradientStop>() * Paints.Stops.Count + (long)Unsafe.SizeOf<GpuCellEntry>() * Lists.Entries.Count
        + _graphListSize;

    /// <summary>Gets what is mixed: in the target, or in a layer while its content is added.</summary>
    public BlendSpace BlendSpace { get; private set; }

    /// <summary>Gets whether colors are clipped to sRGB before blending.</summary>
    public bool IsClipped => _isClipped;

    /// <summary>Gets both of what decides the numbers of a color.</summary>
    public ColorMixing Mixing => new(BlendSpace, _isClipped);

    /// <summary>The paints of the draws that are not one color.</summary>
    public readonly PaintTable Paints = new(maxBufferSize, new());

    /// <summary>Builds a frame.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="matrix">Moves the picture to pixels.</param>
    /// <param name="view">The pixels of the target.</param>
    /// <param name="hasDepth">Whether the target has a depth.</param>
    /// <param name="blendSpace">What the target mixes.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    /// <param name="bits">How many bits the final target has for a number, if gradients need a pattern against bands: 8, 10 or 0.</param>
    /// <param name="text">How glyphs are drawn.</param>
    /// <param name="area">The pixels of the target that it draws. What touches none of them is left out.</param>
    /// <param name="background">What the target gets below the picture, or null to keep what is there.</param>
    /// <param name="skipsFirst">Whether the first shape is left out: see <see cref="PictureBackground"/>.</param>
    /// <param name="headroom">The effective display headroom for gain maps and HDR roll-off, or null if none is set.</param>
    /// <param name="hasSharpEdges">Whether the frame is the page of a plane in a sharp scope.</param>
    /// <param name="blurQuality">How blurs balance speed against exactness when a layer, backdrop, or filter does not specify one.</param>
    public void Build(
        in PictureContent content, in Matrix3x2F64 matrix, Rect32 view, bool hasDepth, BlendSpace blendSpace = BlendSpace.Linear, bool isClipped = false, int bits = 0, TextOptions text = default,
        PixelArea area = default, Vector4? background = null, bool skipsFirst = false, double? headroom = null, bool hasSharpEdges = false, BlurQuality blurQuality = BlurQuality.Exact)
    {
        KeepLastFrame();
        _frame++;
        DrawnLayerCount = 0;
        Solids.Clear();
        Instances.Clear();
        _nextPixels = default;
        Draws.Clear();
        Clips.Clear();
        Shapes.Clear();
        _waiting.Clear();
        _rareDraws.Clear();
        _cutDraws = default;
        _steps.Clear(); // A glyph or an image in a filter can have thrown before the layer ended.
        _passes.Clear();
        ClearPlanes();
        _spaceDepth = 0;
        _openLayers.Clear();
        (_planCount, _openPlanSize, _graphListSize) = (0, 0, 0);
        _laterInstances = 0;
        (_commandsLeft, _pictureCount, _cache.Picture) = (_maxDraws, 0, 0);
        (_omittedBy, _reducedBy) = (RenderLimitKinds.None, RenderLimitKinds.None);
        (_hasDepth, _isSeamless, _isSharp, _isBlended, _headroom, _blurQuality) = (hasDepth, false, hasSharpEdges, false, headroom, blurQuality.Normalize());
        (_textWeightInLight, _textLook) = ((uint)Math.Round(text.Weight * byte.MaxValue), text.Look);
        SetMixing(new(blendSpace, isClipped));
        (_way, _wayOfPaints, _view) = (default, default, view.Size);
        Paints.Begin(blendSpace, isClipped, bits);
        Images.Begin();
        HasVideos = false;
        Layers.Begin(new(view.Width, view.Height));
        if (MaxLayerPixels >= 0)
        {
            Layers.SetMaxPixels(MaxLayerPixels);
        }
        if (PreparedPlanes is { OmittedBy: not RenderLimitKinds.None } preparedPlanes)
        {
            AddLimit(preparedPlanes.OmittedBy);
        }
        foreach (var cells in _drawnCells)
        {
            cells?.Segment = -1;
        }
        BeginArea(area, view);
        BeginClips(view);
        if (background is { } color)
        {
            AddBackground(color);
        }
        if (matrix.IsFinite)
        {
            Add(content, matrix, 0, skipsFirst);
        }
        if (_waiting.Count > 0 || _cache.HasWaitingImages)
        {
            AddLimit(_cache.MakeTiles(_maxNewEdges));
            _hasDepth = true; // Each one knows whether it can be opaque where it goes
            AddWaitingTiles();
        }
        if (HasVideos)
        {
            CompleteVideos();
        }
    }

    // The methods that call themselves, through this one, for what is in a picture or a layer only do what they must: this one, AddNested, and the ones for a layer.
    // They stay on the stack for each level. All that calculates with rectangles and matrices is in methods that return before the next level: without SIMD, each
    // such calculation needs much of the stack, and a thread has 1.5 MB. GpuLayerStackTests measures it. The renderer without a GPU does the same.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip, bool skipsFirst = false)
    {
        // Pictures and layers can be 64 deep in each other, and a thread can have too little stack for so many.
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            AddLimit(RenderLimitKinds.Nesting);
            return;
        }
        var firstClip = 0;
        Unsafe.SkipInit(out Matrix3x2F64 previousMatrix);
        if (!content.Clips.IsEmpty)
        {
            if (!TryAddClips(content, matrix, outerClip, out firstClip))
            {
                AddLimit(RenderLimitKinds.Shapes);
                return;
            }
            previousMatrix = _clipMatrix;
            _clipMatrix = matrix;
        }
        var i = 0;
        if (skipsFirst)
        {
            SkipFirst(content, content.Commands[0], matrix, GetClip(content.Commands[0].Clip, firstClip, outerClip));
            i = 1;
        }
        var isSharp = _isSharp;
        for (; (i = AddUntilNested(content, matrix, firstClip, outerClip, i, out var transform, out var clip)) < content.Commands.Length; i++)
        {
            ref readonly var command = ref content.Commands[i];
            _isSharp = isSharp && command.Kind != PictureCommandKind.Picture;
            AddNested(content, command, transform, clip);
            _isSharp = isSharp;
        }
        if (!content.Clips.IsEmpty)
        {
            _clipMatrix = previousMatrix;
            _clipIndices.UnsafeSetCount(firstClip);
        }
    }

    // Adds the commands from an index on, until one that has others in it and can be seen. Returns its index, its matrix and its clip, or the number of commands.
    // A frame can have 10,000 shapes, so their way through this loop is inlined, and what is rarer or larger is called. The attributes say so,
    // because the JIT alone decided it anew with each change of the loop, up to 25 % slower, and NativeAOT has no profile to decide with. The
    // loop itself is a call too, or it would share its registers with all that begins a frame.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddUntilNested<TFrame>(
        in PictureContent content, in Matrix3x2F64 matrix, int firstClip, int outerClip, int index, out Matrix3x2F64 transformOfNested, out int clipOfNested) where TFrame : struct
    {
        Unsafe.SkipInit(out transformOfNested);
        clipOfNested = 0;
        var checksImages = content.HasLiveImages || _images.HasFailedImages;
        var commands = content.Commands;
        for (; index < commands.Length; index++)
        {
            ref readonly var command = ref commands[index];
            // A picture can draw two copies of another, down to 64 levels. Even invisible commands count.
            if (_commandsLeft == 0)
            {
                AddLimit(RenderLimitKinds.Shapes);
                return commands.Length;
            }
            _commandsLeft--;
            var clip = GetClip(command.Clip, firstClip, outerClip);
            if (_clips[clip].Drawn.IsEmpty)
            {
                continue;
            }
            if ((typeof(TFrame) == typeof(PartialFrame) || (typeof(TFrame) == typeof(SharpFrame) && _isPartial)) && !TouchesArea(content, command, matrix, clip))
            {
                continue;
            }
            if (!TryReserveInnerDraw(clip))
            {
                AddLimit(RenderLimitKinds.Shapes);
                return commands.Length;
            }
            if (Shapes.Count >= _maxShapes || Math.Max(Instances.Count, Solids.Count) > _maxInstances - MaxInstancesPerFormula)
            {
                AddLimit(RenderLimitKinds.Shapes);
                return commands.Length;
            }
            if (checksImages && command.HasSource && TryAddSlot(content, command, matrix, clip))
            {
                continue;
            }

            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            if (typeof(TFrame) == typeof(SharpFrame) && !command.Kind.HasCommands())
            {
                AddSharp(content, command, transform, clip);
            }
            else if (command.Kind < PictureCommandKind.Path)
            {
                AddShape(content, command, transform, clip);
            }
            else if (command.Kind == PictureCommandKind.Path)
            {
                AddPath(content, command, transform, clip);
            }
            else if (AddObject(content, command, transform, clip))
            {
                (transformOfNested, clipOfNested) = (transform, clip);
                return index;
            }
        }
        return index;
    }

    // What has other commands in it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddNested(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        switch (command.Kind)
        {
            case PictureCommandKind.Picture:
                if (content.TryGetPlainPicture(command, out var picture))
                {
                    Add(picture.Content, transform, clip);
                }
                else
                {
                    AddRarePicture(content, command, transform, clip, skipsFirst: false);
                }
                break;
            case PictureCommandKind.Layer:
                AddLayer(content, command, transform, clip);
                break;
            case PictureCommandKind.Plane:
                AddPlane(content, command, transform, clip);
                break;
            default:
                AddSpace(content, command, transform, clip);
                break;
        }
    }

    // The clips use the matrix of the picture, before the move of an individual shape.
    private Matrix3x2F64 _clipMatrix;

    // Leaves out the first shape. If it is in another picture, all others in there are drawn.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SkipFirst(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (command.Kind == PictureCommandKind.Picture)
        {
            // The rest of the picture keeps its own edges, even when its first shape became the background.
            var isSharp = _isSharp;
            _isSharp = false;
            var transform = content.GetTransform(command.Transform) * matrix;
            if (content.TryGetPlainPicture(command, out var picture))
            {
                Add(picture.Content, transform, clip, skipsFirst: true);
            }
            else
            {
                AddRarePicture(content, command, transform, clip, skipsFirst: true);
            }
            _isSharp = isSharp;
        }
    }

    // Of a large map or a long page, most is outside of the window. The methods behind this question are large, so it does not get there.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsOutside(RectF64 bounds, int clip) => !bounds.Inflate(RoomOfGlyphs).IntersectsWith(_clips[clip].Rect);

    // A rectangle around what is neither a plain shape nor a path that is an object.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static RectF64 GetBounds(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        switch (command.Kind)
        {
            case PictureCommandKind.Picture:
                var picture = content.GetPicture(command);
                return picture.ClipReach.AddTo(picture.OuterBounds, transform);
            case PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy:
                return content.GetGlyphBounds(command);
            case PictureCommandKind.Layer:
                return GetBoundsOfLayer(content, command, transform);
            case PictureCommandKind.PathCopy:
                return GetBoundsOfCopy(content, command);
            case PictureCommandKind.Plane or PictureCommandKind.Space:
                return default;
            default:
                return content.GetRect(command.Shape);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static RectF64 GetBoundsOfLayer(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
        {
            ref readonly var layer = ref content.GetLayer(command);
            return layer.ClipReach.AddTo(content.GetOuterBounds(layer), transform);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static RectF64 GetBoundsOfCopy(in PictureContent content, in PictureCommand command)
        {
            var bounds = content.GetPath(command.Kind, command.Shape).Bounds;
            return command.Stroke == 0 ? bounds : bounds.Inflate(content.GetStroke(command.Stroke).GetReach(hasCorners: true));
        }
    }

    // Whether something whose bounds are outside of a clip changes pixels in it. The content knows whether to ask, and most have nothing that does.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool ReachesClip(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (command.Kind is PictureCommandKind.Plane or PictureCommandKind.Space)
        {
            return true;
        }
        var effects = command.Kind switch
        {
            PictureCommandKind.Picture => content.GetPicture(command).Effects,
            PictureCommandKind.Layer => content.GetOuterEffects(content.GetLayer(command)),
            _ => PictureEffects.None,
        };
        return (effects & PictureEffects.ReachesOut) != 0
            || ((effects & PictureEffects.LeavesBounds) != 0 && !IsOutside(effects.GetPixels(transform.TransformBounds(GetBounds(content, command, transform))), clip));
    }

    // A picture that is not in the commands: a glyph with colors.
    private void AddPicture(Picture picture, in Matrix3x2F64 transform, int clip)
    {
        var bounds = picture.GetBoundsInPixels(transform);
        if ((picture.Effects & ~PictureEffects.AlsoInLayers) != PictureEffects.None)
        {
            AddLayer(picture.Content, bounds, 1, isSeamless: false, transform, clip); // A glyph changes nothing below it
        }
        else if (!RectF64.Intersect(bounds, _clips[clip].Rect).IsEmpty)
        {
            Add(picture.Content, transform, clip);
        }
    }

    // What is neither a plain shape nor a path that is an object. Returns true, and adds nothing, if it has other commands in it and can be seen.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool AddObject(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (IsOutside(transform.TransformBounds(GetBounds(content, command, transform)), clip)
            && !((content.Effects & (PictureEffects.ReachesOut | PictureEffects.LeavesBounds | PictureEffects.HasPlanes)) != 0 && ReachesClip(content, command, transform, clip)))
        {
            return false;
        }

        switch (command.Kind)
        {
            case PictureCommandKind.PathCopy:
                AddCopyOrDashedPath(content, command, transform, clip);
                break;
            case PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy:
                AddGlyphs(content, command, transform, clip);
                break;
            case PictureCommandKind.Shadow:
                AddShadow(content, command, transform, clip);
                break;
            case PictureCommandKind.Backdrop:
            case PictureCommandKind.BackdropOfLayer when content.HasNoLayer:
                AddBackdrop(content, command, transform, clip);
                break;
            case PictureCommandKind.BackdropOfLayer:
                AddBackdropOfLayer(content, command, transform, clip);
                break;
            case PictureCommandKind.Picture or PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space:
                return true;
            default:
                AddImageShape(content, command, transform, clip);
                break;
        }
        return false;
    }

    // Without the first attribute, here and below, the compiler clears the whole formula for each shape before it is computed.
    [SkipLocalsInit]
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

        // The same curve in a path is several lines, and a formula would leave a seam beside these.
        if (isFormula && !(_isSeamless && formula.HasCurves))
        {
            AddFormula(formula, content, command, transform, clip);
        }
        else
        {
            AddShapeAsPath(content, command, transform, clip);
        }
    }

    // The place of a path needs its bounds too, so they are only moved to pixels once.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var path = (GeometryPath)content.Objects[command.Shape];
        var bounds = command.Stroke == 0
            ? TilePlacement.GetLocalBounds(path.Bounds, transform)
            : TilePlacement.GetLocalBounds(path.Bounds, content.GetStroke(command.Stroke), transform);
        if (!IsOutside(bounds.Offset(new(transform.M31, transform.M32)), clip))
        {
            AddPath(path, bounds, content, command, transform, clip);
        }
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddPath(GeometryPath path, RectF64 bounds, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        Stroke? stroke = null;
        if (command.Stroke != 0)
        {
            ref readonly var pen = ref content.GetStroke(command.Stroke);
            if (pen.DashArray is not null)
            {
                AddCopyOrDashedPath(content, command, transform, clip);
                return;
            }
            stroke = pen;
        }
        if (HasTiles(clip) && stroke is null && IsClippedByItself(content, command, transform, ref clip))
        {
            return;
        }
        var placement = new TilePlacement(bounds, transform, _clips[clip].Pixels);
        if (!placement.Visible.IsEmpty)
        {
            AddTiles(_cache.GetTiles(path, command.FillRule, stroke, placement), placement, content, command, transform, clip);
        }
    }

    // The same placement before and after the recorder makes a path of a copy.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddCopyOrDashedPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var path = content.GetPath(command.Kind, command.Shape);
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        if (HasTiles(clip) && stroke is null && IsClippedByItself(content, command, transform, ref clip))
        {
            return;
        }
        var view = _clips[clip].Pixels;
        if (stroke is { Dashes.IsEmpty: false })
        {
            view = content.GetDashView(command, _clipMatrix, view);
        }
        var placement = new TilePlacement(path.Bounds, stroke, transform, view, path.MaxContourLength);
        if (!placement.Visible.IsEmpty)
        {
            var tiles = path.Object is { } stored
                ? _cache.GetTiles(stored, command.FillRule, stroke, placement)
                : _cache.GetTilesOfCopy(path, command.FillRule, stroke, placement);
            CheckDashes(tiles);
            AddTiles(tiles, placement, content, command, transform, clip);
        }
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddShapeAsPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (from, to) = content.GetLine(command.Shape);
        var bounds = command.Kind == PictureCommandKind.Line ? RectF64.FromPoints(from, to) : content.GetRect(command.Shape);
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        var view = _clips[clip].Pixels;
        if (stroke is { Dashes.IsEmpty: false })
        {
            view = content.GetDashView(command, _clipMatrix, view);
        }
        var placement = new TilePlacement(bounds, stroke, transform, view);
        if (!placement.Visible.IsEmpty)
        {
            var tiles = _cache.GetTiles(content, command, stroke, placement);
            CheckDashes(tiles);
            AddTiles(tiles, placement, content, command, transform, clip);
        }
    }

    // A rectangle whose sides are horizontal and vertical, of any size.
    [SkipLocalsInit]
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
            var isOpaque = content.IsOpaque(command);
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, isOpaque, clip);
            if (IsLarge(pixels))
            {
                AddLargeArea(pixels, isOpaque, clip);
            }
        }
        else if (ShapeFormula.TryCreate(rect, Matrix3x2F64.Identity, out var formula))
        {
            AddFormula(formula, content, command, transform, clip);
        }
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddFormula(in ShapeFormula formula, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        if (clipState.IsOwnShape)
        {
            clip = LeaveClipOfSameShape(formula.Shape, clip);
            clipState = ref _clips.UnsafeGetRefAt(clip);
        }
        var pixels = Rect32.Intersect(formula.Bounds.RoundOut(), clipState.Pixels);
        if (pixels.IsEmpty)
        {
            return;
        }

        // The formula is only needed around the middle of a large shape.
        var inner = Rect32.Intersect(ShapeFormula.RoundIn(formula.Inner), pixels);
        if (HasTiles(clip) || (inner.Width >= MinInnerSize && inner.Height >= MinInnerSize))
        {
            AddFormulaInParts(formula, pixels, inner, content, command, transform, clip);
            return;
        }

        Draws.Add(new(GetValues(content, command, transform), pixels.TopLeft, clip));
        Shapes.AddByRef(formula.Shape);
        Instances.Add(GpuInstance.CreateShape(0, 0, pixels.Width, pixels.Height, Shapes.Count - 1, formula.IsTurned, Draws.Count - 1));
    }

    // A shape that is large or in a clip with tiles. The others are faster without this code beside them.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddFormulaInParts(
        in ShapeFormula formula, Rect32 pixels, Rect32 inner, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var draw = AddDraw(content, command, transform, pixels.TopLeft, clip);
        var part = new PartInTiles { Origin = pixels.TopLeft, Draw = draw, Clip = clip, IsFormula = true, IsTurned = formula.IsTurned, Shape = Shapes.Count };
        Shapes.AddByRef(formula.Shape);
        if (inner.Width < MinInnerSize || inner.Height < MinInnerSize)
        {
            AddFormulaPart(part, pixels);
            return;
        }

        AddFormulaPart(part, new(pixels.Left, pixels.Top, pixels.Right, inner.Top));
        AddFormulaPart(part, new(pixels.Left, inner.Top, inner.Left, inner.Bottom));
        AddFormulaPart(part, new(inner.Right, inner.Top, pixels.Right, inner.Bottom));
        AddFormulaPart(part, new(pixels.Left, inner.Bottom, pixels.Right, pixels.Bottom));
        if (!formula.IsHollow)
        {
            var isOpaque = content.IsOpaque(command);
            var isLarge = IsLarge(inner) && _commandsLeft > 0 && CanBeLargeArea(inner, draw, isOpaque, clip);
            if (isLarge)
            {
                // The edges need the other pipeline, so the inside has a draw of its own.
                _commandsLeft--;
                Draws.Add(Draws[draw]);
                draw = Draws.Count - 1;
            }
            AddSolid(inner.Offset(new(-pixels.Left, -pixels.Top)), pixels.TopLeft, draw, isOpaque, clip);
            if (isLarge)
            {
                AddLargeArea(inner, isOpaque, clip);
            }
        }
    }

    private void AddFormulaPart(in PartInTiles formula, Rect32 part)
    {
        if (part.IsEmpty)
        {
            return;
        }
        part = part.Offset(new(-formula.Origin.X, -formula.Origin.Y));
        if (HasTiles(formula.Clip))
        {
            AddInTileClips(formula, part);
            return;
        }
        Instances.Add(GpuInstance.CreateShape(part.Left, part.Top, part.Width, part.Height, formula.Shape, formula.IsTurned, formula.Draw));
    }

    // The tiles that are not ready get their draw, which is their place in the order, and everything else later, also the origin of the draw.
    private void AddTiles(int index, in TilePlacement placement, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var cached = ref _cache[index];
        var isReady = cached.Job < 0;
        var place = new Size32(placement.X, placement.Y);
        var draw = AddDraw(content, command, transform, isReady ? cached.Origin + place : default, clip);
        var tiles = new WaitingTiles { Index = index, Place = place, IsOpaque = _hasDepth && content.IsOpaque(command), Clip = clip, Draw = draw, InstanceCount = Instances.Count };
        if (isReady)
        {
            AddTiles(tiles);
        }
        else
        {
            AddWaiting(tiles);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddWaiting(in WaitingTiles tiles)
    {
        _cache.ShareTiles(tiles.Index);
        _waiting.Add(tiles with { Picture = (byte)Math.Min(_cache.Picture, byte.MaxValue) });
    }

    // Puts the tiles that were not ready between the instances that were.
    private void AddWaitingTiles()
    {
        (Instances, _otherInstances) = (_otherInstances, Instances);
        Instances.Clear();
        var (count, maxInstances) = (0, _maxInstances);
        foreach (ref readonly var tiles in _waiting.AsSpan())
        {
            _maxInstances = (int)PictureReserve.GetMaxOf(maxInstances, tiles.Picture);
            AddReady(tiles.InstanceCount);
            CheckDashes(tiles.Index);
            SetOrigin(tiles.Draw, _cache[tiles.Index].Origin + tiles.Place, tiles.Clip);
            AddTiles(tiles);
        }
        _maxInstances = maxInstances;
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

    // Check newly finished tiles and the two draws that can reuse a dashed stroke. Several builds share
    // the cache's frame number, so only the build that uses the tiles can report a reduction.
    private void CheckDashes(int index)
    {
        if (_cache[index].HasTooManyDashes)
        {
            _reducedBy |= RenderLimitKinds.Paths;
        }
    }

    private void AddTiles(in WaitingTiles item)
    {
        ref var tiles = ref _cache[item.Index];
        var count = tiles.SolidCount + tiles.TileCount;
        if (count == 0 || count > _maxInstances - Math.Max(Instances.Count + _laterInstances, Solids.Count))
        {
            AddLimitOf(tiles);
            return;
        }

        var (isOpaque, clip, draw) = (item.IsOpaque, item.Clip, item.Draw);
        var origin = tiles.Origin + item.Place;
        foreach (ref readonly var instance in _cache.GetSolids(tiles))
        {
            AddSolid(Rect32.FromSize((int)(instance.Place & 0xFFFF), (int)(instance.Place >> 16), (int)(instance.Data & 0xFFFF), (int)(instance.Data >> 16)), origin, draw, isOpaque, clip);
        }

        if (HasTiles(clip))
        {
            AddTilesInTileClips(ref tiles, item, origin);
            return;
        }

        // The atlas only has whole pixels, and a seamless layer needs their samples.
        var region = tiles.Region.Offset(item.Place);
        var instances = _cache.GetInstances(ref tiles, canUseAtlas: !_isSeamless && _clips[clip].Solid.Contains(Rect32.Intersect(region, _clips[clip].Pixels)));
        var visible = _clips[clip].Drawn;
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
        => AddDraw(GetValues(content, command, transform), origin, clip);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AddDraw(Vector4 color, Point32 origin, int clip, uint weight = 0)
    {
        Draws.Add(new(color, origin, clip, weight));
        return HasTiles(clip) ? AddInnerDraw(clip) : Draws.Count - 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector4 GetValues(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
        => command.HasSource ? AddPaint(content, command, transform) : GetValues(command.Color);

    // What a draw has instead of a color.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private Vector4 AddPaint(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int glyphsLeft = 0)
    {
        var matrix = GetMatrixOfPaint(transform);
        var index = command.IsImage ? AddImage(content, command, matrix)
            : content.GetSource(command) is ImagePattern pattern ? AddPattern(pattern, matrix)
            : Paints.Add(content.GetSource(command), matrix);
        if (Paints.IsFull)
        {
            // Finish this draw, including its glyphs, but never exceed the command budget.
            _commandsLeft = Math.Min(_commandsLeft, glyphsLeft);
            if (index < 0)
            {
                AddLimit(RenderLimitKinds.Shapes);
                return default; // Nothing: its colors have no place
            }
        }
        return new(index, _wayOfPaints.Width, _wayOfPaints.Height, -command.Opacity);
    }

    private void SetMixing(ColorMixing mixing)
    {
        (BlendSpace, _isClipped, Layers.Mixing) = (mixing.BlendSpace, mixing.IsClipped, mixing);
        _colorWay = mixing.BlendSpace == BlendSpace.EncodedDisplayP3 ? ColorWay.DisplayP3
            : mixing.BlendSpace == BlendSpace.EncodedSrgb || mixing.IsClipped ? ColorWay.Converted : ColorWay.Linear;
        _textWeight = mixing.BlendSpace.IsEncoded() ? 0 : _textWeightInLight;
        (_lastColor, _lastValues) = (default, default);
    }

    // For all that is added next: the content of a layer with a space of its own, or what is around it.
    private void ChangeMixing(ColorMixing mixing)
    {
        if (mixing != Mixing)
        {
            SetMixing(mixing);
            Paints.SetMixing(mixing);
        }
    }

    // What the target gets, multiplied by the alpha.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector4 GetValues(Color color)
        => _colorWay == ColorWay.Converted ? GetConvertedValues(color) : _colorWay == ColorWay.Linear ? color.ToPremultiplied() : GetDisplayP3Values(color);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Vector4 GetConvertedValues(Color color)
    {
        if (color != _lastColor)
        {
            _lastColor = color;
            _lastValues = CellFrame.GetValues(color, BlendSpace != BlendSpace.Linear, _isClipped);
        }
        return _lastValues;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Vector4 GetDisplayP3Values(Color color)
    {
        if (color != _lastColor)
        {
            _lastColor = color;
            _lastValues = CellFrame.GetDisplayP3Values(color, _isClipped);
        }
        return _lastValues;
    }

    private enum ColorWay : byte
    {
        /// <summary>Colors stay in linear light and are only multiplied by their alpha.</summary>
        Linear,

        /// <summary>Colors are clipped to sRGB or encoded as sRGB.</summary>
        Converted,

        /// <summary>Colors are converted to encoded Display P3.</summary>
        DisplayP3,
    }

    /// <summary>Gets the numbers of a color in a target, multiplied by its alpha.</summary>
    /// <param name="color">The color.</param>
    /// <param name="blendSpace">What the target mixes.</param>
    /// <param name="isClipped">Whether it only has numbers from 0 to 1.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)] // Each new color comes here. A call took 2 % more instructions for a frame of small shapes.
    public static Vector4 GetValues(Color color, BlendSpace blendSpace, bool isClipped) => CellFrame.GetValues(color, blendSpace, isClipped);

    // Whole pixels, from the origin of their draw.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddSolid(Rect32 rect, Point32 origin, int draw, bool isOpaque, int clip)
    {
        if (HasTiles(clip))
        {
            AddInTileClips(new() { Origin = origin, Draw = draw, Clip = clip, IsOpaque = isOpaque }, rect);
            return;
        }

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

    // WriteTransient first takes a span of bytes, even on a device with larger buffers.
    internal static int GetMaxCount<T>(uint bufferSize) where T : unmanaged => (int)Math.Min(bufferSize, int.MaxValue) / Unsafe.SizeOf<T>();

    private struct WaitingTiles
    {
        /// <summary>The index in the cache.</summary>
        public int Index;

        /// <summary>By how many pixels they are moved.</summary>
        public Size32 Place;

        public bool IsOpaque;

        /// <summary>The number of the picture with a limit that has them, at most 255, or 0. Tiles that are ready do not need it.</summary>
        public byte Picture;

        public int Clip;
        public int Draw;

        /// <summary>How many of the instances that were ready are below them.</summary>
        public int InstanceCount;
    }
}
