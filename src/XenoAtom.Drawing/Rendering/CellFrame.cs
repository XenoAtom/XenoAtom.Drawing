// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>How the coverage of a <see cref="CellItem"/> is computed.</summary>
internal enum CellItemKind : byte
{
    /// <summary>A rectangle whose sides are horizontal and vertical.</summary>
    Rect,

    /// <summary>A formula, a <see cref="CellShape"/>.</summary>
    Shape,

    /// <summary>The tiles of a path, of a stroke or of a large glyph.</summary>
    Tiles,

    /// <summary>The image of a small glyph, a <see cref="CellGlyphPlace"/>.</summary>
    Glyph,

    /// <summary>
    /// A rectangle of whole pixels that changes what is below it: a <see cref="XenoAtom.Drawing.Backdrop"/>, which replaces it, or a
    /// <see cref="LayerOptions.BackdropFilter"/>, which is drawn over it.
    /// </summary>
    Backdrop,

    /// <summary>Nothing. The items until the end that belongs to it are drawn into pixels of their own.</summary>
    LayerStart,

    /// <summary>These pixels, a rectangle of whole ones.</summary>
    LayerEnd,
}

/// <summary>Something that a frame draws, in the order of the painter.</summary>
internal struct CellItem
{
    /// <summary>The color, multiplied by its alpha. With a paint, and for a layer, only the opacity, as alpha.</summary>
    public Vector4 Color;

    /// <summary>All pixels that it can touch. For tiles, they are not known.</summary>
    public Rect32 Pixels;

    /// <summary>The index of the rectangle, of the formula, of the result of the <see cref="TileBatch"/>, or of the place of the glyph.</summary>
    public int Index;

    /// <summary>The index of its clip, or 0 if none hides a part of it.</summary>
    public int Clip;

    /// <summary>
    /// 0 if it has one color. Otherwise, the paint in the <see cref="PaintTable"/> is the one before this, or for a layer and a backdrop, the filter in
    /// <see cref="CellFrame.Filters"/>.
    /// </summary>
    public int Paint;

    public CellItemKind Kind;

    /// <summary>For a layer and a backdrop, how it is mixed with what is below it. Everything else has <see cref="BlendMode.SourceOver"/>.</summary>
    public BlendMode BlendMode;

    public FillRule FillRule;

    /// <summary>
    /// Whether nothing can be seen through a pixel that it covers completely. For a layer, whether this is so where something opaque in it covers
    /// the pixel.
    /// </summary>
    public bool IsOpaque;

    /// <summary>Whether its coverage gets the weight of a text.</summary>
    public bool IsText;

    /// <summary>For a small glyph, whether each color of a pixel has a coverage of its own.</summary>
    public bool HasSubpixels;

    /// <summary>Whether it is left out in cells that its clip does not cut. There, another item draws the same.</summary>
    public bool IsOnlyCut;

    /// <summary>For the start of a layer, whether its pixels have samples. For a backdrop, whether it is the first item of such a layer.</summary>
    public bool IsSeamless;

    /// <summary>For the end of a layer, whether a cell that it covers can draw what is in it as if it was not in a layer.</summary>
    public bool ChangesNothing;

    /// <summary>For a layer, whether it gets the pattern against bands.</summary>
    public bool HasPattern;

    /// <summary>
    /// For the end of a layer, or the picture of one with steps, whether a backdrop has read what is below the layer: its own one, or one in it if it is open. This
    /// was one color for each pixel, so the pixels of a seamless layer around it have no samples any more.
    /// </summary>
    public bool HasBackdrop;

    /// <summary>Whether tiled edges in a seamless layer use exact canonical evaluation with zero widening margin (for cut plane pieces).</summary>
    public bool HasNoWidening;
}

/// <summary>What an item has in a row of cells.</summary>
internal struct CellRowItem
{
    public int Item;

    /// <summary>The next one below it in the same row, or -1.</summary>
    public int Next;

    /// <summary>For the end of a layer, the index of its start in the same row.</summary>
    public int FirstTile;
    public int TileCount;
    public int FirstSpan;
    public int SpanCount;
}

/// <summary>How much memory a frame can take. An area that needs more is divided, and drawn in parts.</summary>
/// <param name="Items">
/// How many things that are drawn, without the ones below an opaque rectangle over the whole area. There can be four times as many paints, because
/// an image in nine parts has ten.
/// </param>
/// <param name="Clips">
/// How many clips, where each layer is one too. Every part of a frame has all of them, so what is in more is left out, and the area is not divided.
/// </param>
/// <param name="Edges">How many edges and spans of tiles together, and as many again for clips.</param>
/// <param name="RowItems">How many items in rows, where one counts for each row that it touches, and a backdrop for each one that it reads too.</param>
/// <param name="Entries">How many items in the cells of one row, for each thread. A single cell can have more.</param>
/// <param name="GlyphBytes">How many bytes the images of small glyphs, which are kept for the next frames.</param>
/// <param name="SurfacePixels">How many pixels the pictures of blurs, together. One of them can have half of these.</param>
/// <param name="Divisions">
/// How often the area of a picture is divided. A small picture can draw others so often that each part needs too much, down to a single cell, and
/// every division goes through all commands again.
/// </param>
internal readonly record struct CellLimits(int Items, int Clips, int Edges, int RowItems, int Entries, int GlyphBytes, int SurfacePixels, int Divisions)
{
    /// <summary>The <see cref="SurfacePixels"/> of <see cref="Default"/>.</summary>
    public const int DefaultSurfacePixels = 1 << 25;

    /// <summary>Each amount of memory is about 200 MB, without the bitmaps. The glyphs have 64 MB, and the pictures of blurs up to 512 MB.</summary>
    public static CellLimits Default => new(1 << 20, 1 << 20, 1 << 25, 1 << 23, 1 << 24, 1 << 26, DefaultSurfacePixels, 64);

    /// <summary>
    /// Gets the limits for what is in a blurred layer, which is a frame of its own. Layers can be in each other, so each one has half of the memory. The
    /// commands and the clips of all of them count together.
    /// </summary>
    public CellLimits GetInner() => this with { Edges = Halve(Edges), RowItems = Halve(RowItems), Entries = Halve(Entries), GlyphBytes = Halve(GlyphBytes) };

    // A few megabytes are always there.
    private static int Halve(int limit) => Math.Max(limit / 2, Math.Min(limit, 1 << 20));
}

/// <summary>Turns the commands of a picture into what each row of cells of a <see cref="BitmapRenderer"/> draws.</summary>
/// <remarks>
/// It leaves out what the renderer for the GPU leaves out, and takes a formula where that one does. It moves a side of a rectangle that nobody
/// sees in the same way too.
/// </remarks>
internal sealed partial class CellFrame
{
    private const int TileSize = TileBuilder.TileSize;
    private const int TileShift = 4;

    // As many as the smallest device has for the renderer of the GPU.
    internal const int MaxCommands = 1 << 22;

    private readonly CellLimits _limits;
    private readonly CellShared _shared;
    private readonly PaintTable _paints;

    // The tiles of all shapes and clips lie on one grid, so that a cell has one tile of each.
    private readonly TileBatch _batch;
    private CellFrameOptions _options;

    // The pixels whose items are needed: the ones to draw, and what their backdrops read.
    private Rect32 _view;
    private RectF64 _viewRect;
    private int _commandsBeforeCheck;
    private int _laterCommands;
    private long _blurredPixelsLeft;
    private int _maxItems;
    private int _maxClips;
    private int _maxRowItems;
    private bool _isLimited;
    private bool _convertsColors;

    // The limits because of which items are missing. An opaque rectangle over the whole view removes them with the items below it, but not the ones of the
    // clips: later items can have the same clip.
    private RenderLimitKinds _itemLimits;
    private RenderLimitKinds _clipLimits;
    private RenderLimitKinds _reducedBy;
    private Color _lastColor;
    private Vector4 _lastValues;
    private Rect32 _bounds;

    public UnsafeList<CellItem> Items = new();
    public UnsafeList<CellShape> Shapes = new();
    public UnsafeList<RectF64> Rects = new();
    public UnsafeList<CellRowItem> RowItems = new();

    // For each row of cells of the view, its topmost item in RowItems, or -1.
    private UnsafeList<int> _rows = new();
    private int _firstRow;

    // Nested frames and pictures with a limit share the full count. Only the inner command loop sees one batch.
    private int CommandsLeft
    {
        get => _commandsBeforeCheck + _laterCommands;
        set
        {
            _commandsBeforeCheck = Cancellation is null ? value : Math.Min(value, FrameCancellation.Interval);
            _laterCommands = value - _commandsBeforeCheck;
        }
    }

    internal FrameCancellation? Cancellation => _shared.Cancellation;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool RefillCommands()
    {
        Cancellation?.Check();
        CommandsLeft = _laterCommands;
        return _commandsBeforeCheck > 0;
    }

    // How many places the first items need in all rows, at most, with the rows below backdrops. It is known before the rows are filled. No item needs more than
    // the view has rows, so nobody counts them as long as there are fewer than _sureItems.
    private int _rowItemCount;
    private int _countedItems;
    private int _sureItems;

    /// <summary>Creates a frame, which can be built again and again.</summary>
    /// <param name="limits">How much memory it can take.</param>
    public CellFrame(CellLimits limits) : this(limits, new(limits))
    {
    }

    /// <inheritdoc cref="CellFrame(CellLimits)"/>
    /// <param name="limits">How much memory it can take.</param>
    /// <param name="shared">What it shares with the frames of the blurred layers in it, and with the one around it.</param>
    public CellFrame(CellLimits limits, CellShared shared)
    {
        (_limits, _shared) = (limits, shared);
        _paints = new((uint)Math.Min((4L * limits.Items + PaintTable.PaintsOfParts) * Unsafe.SizeOf<GpuPaint>(), uint.MaxValue), shared.Pieces);
        _batch = new(TileBuilder.MaxEdgesPerTile, helperCount: 0, shared.CostPerHelper, hasSharedGrid: true);
        _clipBatch = new(TileBuilder.MaxEdgesPerTile, helperCount: 0, shared.CostPerHelper, hasSharedGrid: true);
        Glyphs = new(limits.GlyphBytes, shared.Paintings, shared.CostPerHelper);
    }

    /// <summary>Gets the cells to draw: their columns and rows, where the ones at 0 begin with the pixel 0.</summary>
    public Rect32 Cells { get; private set; }

    /// <summary>Gets how many items the cells of a row can have together. A row with more is drawn in parts.</summary>
    public int MaxEntries => _limits.Entries;

    /// <summary>Gets about how long one thread draws the <see cref="Cells"/>, in the units of <see cref="SharedWork"/>.</summary>
    public long CostOfRows => 5L * Cells.Width * Cells.Height + 20L * RowItems.Count;

    /// <summary>Gets a rectangle around all pixels that the frame can change.</summary>
    public Rect32 Bounds => _bounds;

    /// <summary>Gets whether there is no place for another item. Only an opaque rectangle over the whole view can still give some.</summary>
    public bool IsFull => _isLeftOut || (Items.Count >= _sureItems && !HasPlaceForItem()) || LacksPaintsOrGlyphs || (LacksMemory && !CanLackSurfaces);

    /// <summary>Gets the limits that count in the part of the frame that is built.</summary>
    public RenderResult Result => new() { OmittedBy = _itemLimits | _clipLimits | (LacksMemory ? RenderLimitKinds.LayerPixels : RenderLimitKinds.None), ReducedBy = _reducedBy };

    /// <summary>Gets how far the pixels are from the ones in which a blur begins, as <see cref="CellFrameOptions.Way"/>.</summary>
    public Size32 Way => _options.Way;

    /// <summary>Gets whether the last build only counted the commands of a layer that has no place or is not seen.</summary>
    public bool IsOnlyWalked => _options.IsLeftOut;

    /// <summary>Gets the paints that are not one color.</summary>
    public PaintTable Paints => _paints;

    /// <summary>Gets what makes the tiles.</summary>
    public TileBatch Batch => _batch;

    /// <summary>Gets the topmost item of a row of cells, or -1.</summary>
    /// <param name="row">The row. It is one of <see cref="Cells"/>.</param>
    public int GetTopItem(int row) => _rows[row - _firstRow];

    /// <summary>Gets whether a view can have so many pixels: up to a million on a side, and two billion together.</summary>
    public static bool CanSee(Rect32 pixels)
    {
        long columns = GetCellCount(pixels.Left, pixels.Right), rows = GetCellCount(pixels.Top, pixels.Bottom);
        return columns <= TileBuilder.MaxColumns && rows <= TileBuilder.MaxColumns && (columns + 2) * (rows + 1) <= TileBuilder.MaxCells;
    }

    private static int GetCellCount(int start, int end) => GetEndCell(end) - (start >> TileShift);

    // The last cells of the largest target end after the largest int.
    private static int GetEndCell(int end) => (int)((end + (long)TileSize - 1) >> TileShift);

    // How many rows of cells have some pixels.
    private static int CountRows(Rect32 pixels) => GetEndCell(pixels.Bottom) - (pixels.Top >> TileShift);

    // The columns and the rows of the cells that have some pixels.
    internal static Rect32 GetCellIndices(Rect32 pixels) => new(pixels.Left >> TileShift, pixels.Top >> TileShift, GetEndCell(pixels.Right), GetEndCell(pixels.Bottom));

    /// <summary>Gets the whole cells that have some pixels. Cells are always drawn completely, so a part of them is the same as in a complete frame.</summary>
    /// <param name="pixels">The pixels.</param>
    /// <param name="visible">All pixels of the target, in which the last cells can end.</param>
    public static Rect32 GetCells(Rect32 pixels, Rect32 visible)
    {
        return Rect32.Intersect(new(pixels.Left & -TileSize, pixels.Top & -TileSize, GetEnd(pixels.Right), GetEnd(pixels.Bottom)), visible);

        static int GetEnd(int end) => (int)Math.Min((end + (long)TileSize - 1) & -TileSize, int.MaxValue);
    }

    /// <summary>Builds a part of a frame. The pixels do not depend on how the frame is divided.</summary>
    /// <param name="content">What to draw.</param>
    /// <param name="options">How to draw it. They are the same for all parts.</param>
    /// <param name="view">
    /// The pixels to draw: whole cells, except at the right and the lower side of <see cref="CellFrameOptions.Visible"/>. <see cref="CanSee"/> must be true.
    /// </param>
    /// <param name="isLimited">
    /// Whether to leave out what needs more memory than there can be. Otherwise the result is <c>false</c> then, and the caller draws a smaller
    /// view, which needs less.
    /// </param>
    /// <param name="canLack">What is left out if it has no place, because <see cref="HelpsToDivide"/> says no.</param>
    /// <returns>Whether the frame can be drawn. Before that, the <see cref="Backdrops"/> need their pictures.</returns>
    public bool TryBuild(in PictureContent content, in CellFrameOptions options, Rect32 view, bool isLimited, CellMemory canLack = CellMemory.None)
    {
        Cancellation?.Check();
        _batch.Cancellation = _clipBatch.Cancellation = Glyphs.Cancellation = Cancellation;
        (_options, _isLimited, _canLack, _isCounting) = (options, isLimited, canLack, false);
        (_convertsColors, _lastValues) = (options.BlendSpace.IsEncoded() || options.IsClipped, default);
        FieldHelper.Clear(ref _lastColor);

        // The shaders get the weight as a byte.
        (TextWeight, _textLook) = (options.BlendSpace.IsEncoded() ? 0 : (float)Math.Round(options.Text.Weight * byte.MaxValue) / byte.MaxValue, options.Text.Look);
        if ((content.Effects & PictureEffects.Blends) != 0)
        {
            _textLook = _textLook with { Order = SubpixelOrder.None }; // What a mode sees has one alpha
        }
        var isDrawn = !options.IsLeftOut;
        _keepsGlyphs = _shared.GlyphRestartsLeft > 0;
        _batch.MaxHelpers = _clipBatch.MaxHelpers = Glyphs.MaxHelpers = Math.Min(_shared.MaxHelpers, TileBatch.MostHelpers);
        if (isDrawn && !CanLackSurfaces && ((content.Effects & PictureEffects.HasPlanes) != 0 || _shared.IsDivided) && !HasPlaceForPictures(content, view))
        {
            // Nothing is drawn for it. A page takes longer than all that is found before it, and a part of a frame that had no place often has none too.
            LacksMemory = true;
            return false;
        }
        var pixels = GetPixelsToBuild(content, view);
        // The batch has the inner limits of the root renderer, not the smaller ones of another nested frame.
        _canDeferBlurs = _shared.MaxHelpers > 0 && _shared.Limits == _limits;
        var divisions = (_shared.DivisionsLeft, _shared.LargeDivisionsLeft);
        AddAll(content, pixels, !isDrawn);
        if (isDrawn && _keepsGlyphs && Glyphs.IsFull)
        {
            // It has begun with the glyphs of other frames, and some can be below a cover. What is left out must not depend on them.
            _shared.GlyphRestartsLeft--;
            _keepsGlyphs = false;
            AddAll(content, pixels, isLeftOut: false);
        }
        if (_pendingBlurs.Count > 0 && !_shared.TryDrawPendingBlurs(this, content))
        {
            // An empty layer must give back its place before the next one. A split needs the frame's division budget.
            // Walk once more in drawing order before deciding to split. Other layers must not pay twice for their divisions.
            _canDeferBlurs = false;
            (_shared.DivisionsLeft, _shared.LargeDivisionsLeft) = divisions;
            AddAll(content, pixels, isLeftOut: false);
        }
        _backdropWalk = BackdropWalk.None; // No later walk needs what this frame has found
        Glyphs.Complete();
        Cells = GetCellIndices(view);
        if (!isDrawn)
        {
            return true;
        }
        if (MustBeDivided || (!CanSee(pixels) && !isLimited))
        {
            return false;
        }
        _clipBatch.Run(_limits.Edges);
        if (!HasAllClips())
        {
            if (!isLimited)
            {
                return false;
            }
            _clipLimits |= RenderLimitKinds.Shapes;
        }
        _batch.Run(_limits.Edges);
        _itemLimits |= _batch.HasTooManyLines || _clipBatch.HasTooManyLines || Glyphs.HasTooManyLines ? RenderLimitKinds.Paths : RenderLimitKinds.None;
        _reducedBy |= _batch.HasTooManyDashes ? RenderLimitKinds.Paths : RenderLimitKinds.None;
        return TryAddRows(isLimited);
    }

    private void AddAll(in PictureContent content, Rect32 view, bool isLeftOut)
    {
        Reset();
        (_view, _viewRect, _cut, _below, _openLayer, _backdropCount, _isInPainting) = (view, view, _options.Cut, null, 0, 0, false);
        (CommandsLeft, _blurredPixelsLeft) = (_options.MaxCommands, _options.MaxBlurredPixels);
        (_maxItems, _maxClips, _maxRowItems, _pictureCount, _batch.Picture, _clipBatch.Picture) = (_limits.Items, _limits.Clips, _limits.RowItems, 0, 0, 0);
        (_layerCount, _spaceDepth, _isLeftOut, _isSeamless, _isSharp, LayerDepth, SeamlessLevels, HasBackdrops) = (0, 0, isLeftOut, false, _options.HasSharpEdges, 0, 0, false);
        _firstRow = view.Top >> TileShift;
        _rows.UnsafeSetCount(GetCellCount(view.Top, view.Bottom));
        _rows.AsSpan().Fill(-1);
        BeginClips(_options.Visible);
        if (!_options.Matrix.IsFinite)
        {
            return;
        }
        if (_options.SeamlessBounds is { } bounds)
        {
            AddLayer(content, bounds, new() { Opacity = 1, IsSeamless = true }, _options.Matrix, Everything);
        }
        else
        {
            Add(content, _options.Matrix, Everything);
        }
    }

    /// <summary>Forgets the frame, but keeps the memory of its lists, and the glyphs.</summary>
    public void Clear()
    {
        _backdropWalk = BackdropWalk.None;
        Reset();
    }

    // Between two walks of the same view the second one needs the backdrops found by the first.
    private void Reset()
    {
        if (Glyphs.WaitingCount > 0)
        {
            Glyphs.DiscardWaiting();
        }
        var size = ListSize;
        ClearItems();
        _paints.Begin(_options.BlendSpace, _options.IsClipped, _options.DitheredBits);
        Glyphs.ResetMaxSize();
        ClearClips();
        _shared.AddListSize(size + _batch.TakeListSize() + _clipBatch.TakeListSize());
        RowItems.Clear();
        _rows.Clear();
        _spaceRasterizedPlanes.Clear(); // A split group may have stopped in a child frame.
        ClearWalk();
        FieldHelper.Clear(ref _validPixels);
        ClearInner(); // Only an exception left something in it
        FieldHelper.Clear(ref _bounds);
    }

    // About how many bytes are in the lists, without the tiles. Those that are not counted have less than these. The glyphs are kept for other frames, so
    // they do not count, and neither do the lists that make them: new lists forget the glyphs, and what makes them again must not count as a large frame.
    private long ListSize => (long)Unsafe.SizeOf<CellItem>() * Items.Count + (long)Unsafe.SizeOf<CellShape>() * Shapes.Count + (long)Unsafe.SizeOf<RectF64>() * Rects.Count
        + (long)Unsafe.SizeOf<CellRowItem>() * RowItems.Count + (long)Unsafe.SizeOf<CellGlyphPlace>() * GlyphPlaces.Count + (long)Unsafe.SizeOf<CellClip>() * Clips.Count
        + (long)Unsafe.SizeOf<CellShape>() * ClipShapes.Count + (long)Unsafe.SizeOf<CellTileClip>() * TileClips.Count
        + (long)Unsafe.SizeOf<GpuPaint>() * _paints.Paints.Length + (long)Unsafe.SizeOf<GpuGradientStop>() * _paints.Stops.Count
        + (long)Unsafe.SizeOf<CellBackdrop>() * (Backdrops.Count + _allBackdrops.Count) + (long)Unsafe.SizeOf<WaitingLayer>() * _waitingLayers.Count
        + (long)Unsafe.SizeOf<PendingBlur>() * _pendingBlurs.Count + (long)Unsafe.SizeOf<FilterStep>() * _pendingSteps.Count
        + (long)Unsafe.SizeOf<(Rect32, RectF64)>() * _allPixelsOfPictures.Count + (_plan?.ListSize ?? 0);

    private void ClearItems()
    {
        (_itemLimits, _reducedBy) = (RenderLimitKinds.None, RenderLimitKinds.None);
        (_rowItemCount, _countedItems, _sureItems, DrawnLayerCount) = (0, 0, 0, 0);
        Items.Clear();
        Shapes.Clear();
        Rects.Clear();
        GlyphPlaces.Clear();
        Filters.Clear();
        ClearBlurs();
        ClearPlanes();
        _batch.Clear();
        _images.Clear();
        Glyphs.BeginFrame();
        if (Glyphs.IsFull || !_keepsGlyphs)
        {
            Glyphs.Clear();
        }
        _paints.Clear();
    }

    // Whether there is a place for something that can be seen. A part of a frame that is not limited is divided when it is full, and not drawn.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool HasPlace()
    {
        if (!IsFull)
        {
            return true;
        }
        AddLimit(RenderLimitKinds.Shapes);
        return false;
    }

    // Says that something is not drawn. In a layer that has no place itself, or that is not in the view, nothing is missing.
    private void AddLimit(RenderLimitKinds kind) => _itemLimits |= _isLeftOut ? RenderLimitKinds.None : kind;

    // Says what is missing in something that was drawn before this frame, and that it shows.
    private void AddLimits(RenderResult result)
    {
        if (!_isLeftOut)
        {
            (_itemLimits, _reducedBy) = (_itemLimits | result.OmittedBy, _reducedBy | result.ReducedBy);
        }
    }

    // Whether a shape without a place needs a look, because it is the first one that is missing if it can be seen. A picture can have millions after it.
    private bool IsFirstWithoutPlace => _isLimited && !_isLeftOut && (_itemLimits & RenderLimitKinds.Shapes) == 0;

    // Says that a command has no place, if something of it can be seen.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddLimitOf(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clip)
    {
        if (IsFirstWithoutPlace && !RectF64.Intersect(content.GetBoundsInPixels(command, matrix), GetView(clip)).IsEmpty)
        {
            _itemLimits |= RenderLimitKinds.Shapes;
        }
    }

    // The methods that call themselves, through this one, for what is in a picture or a layer only do what they must: this one, AddNested, and the ones for a layer.
    // They stay on the stack for each level. All that calculates with rectangles and matrices is in methods that return before the next level: without SIMD, each
    // such calculation needs much of the stack, and a thread of Windows has 1.5 MB. LayerStackTests measures it.
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Add(in PictureContent content, in Matrix3x2F64 matrix, int outerClip)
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
        var isSharp = _isSharp;
        for (var i = 0; (i = AddUntilNested(content, matrix, firstClip, outerClip, isSharp, i, out var transform, out var clip)) < content.Commands.Length; i++)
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
    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddUntilNested(
        in PictureContent content, in Matrix3x2F64 matrix, int firstClip, int outerClip, bool isSharp, int index, out Matrix3x2F64 transformOfNested, out int clipOfNested)
    {
        Unsafe.SkipInit(out transformOfNested);
        clipOfNested = Nothing;
        var canHaveSlots = content.HasLiveImages;
        var commands = content.Commands;
        for (; index < commands.Length; index++)
        {
            ref readonly var command = ref commands[index];
            // A picture can draw two copies of another, down to 64 levels. Even invisible commands count, and as many in each part of a frame.
            if (_commandsBeforeCheck == 0 && !RefillCommands())
            {
                AddLimit(RenderLimitKinds.Shapes);
                return commands.Length;
            }
            _commandsBeforeCheck--;
            var clip = GetClip(command.Clip, firstClip, outerClip);
            if (clip == Nothing)
            {
                continue;
            }
            if (canHaveSlots && command.HasSource && TryAddSlot(content, command, matrix, clip))
            {
                continue;
            }
            var transform = command.Transform == 0 ? matrix : content.GetTransform(command.Transform) * matrix;
            if (isSharp && !command.Kind.HasCommands())
            {
                AddSharp(content, command, transform, clip);
            }
            else if (command.Kind <= PictureCommandKind.PathCopy || command.IsImage)
            {
                // An image is a rectangle with a paint.
                if ((command is { Kind: PictureCommandKind.Rect, Stroke: 0 } || command.IsImage) && transform.IsAxisAligned)
                {
                    AddRect(transform.TransformBounds(content.GetRect(command.Shape)), content, command, transform, clip);
                }
                else if (!IsFull)
                {
                    AddShapeOrPath(content, command, transform, clip);
                }
                else
                {
                    AddLimitOf(content, command, matrix, clip);
                }
            }
            else if (!command.Kind.HasCommands())
            {
                AddObject(content, command, transform, clip);
            }
            else if (command.Kind != PictureCommandKind.Picture || CanSeePicture(content, command, transform, clip))
            {
                (transformOfNested, clipOfNested) = (transform, clip);
                return index;
            }
        }
        return index;
    }

    // A blend mode in a picture can change pixels outside of its bounds. The view does not matter: the commands count in each part of a frame.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanSeePicture(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var picture = content.GetPicture(command);
        return (picture.Effects & PictureEffects.ReachesOut) != 0 || !RectF64.Intersect(picture.GetBoundsInPixels(transform), Clips[clip].Rect).IsEmpty;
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
                    AddRarePicture(content, command, transform, clip);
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

    // What is neither a shape nor an image, and has no other commands in it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddObject(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        switch (command.Kind)
        {
            case PictureCommandKind.Glyphs or PictureCommandKind.GlyphsCopy:
                AddGlyphs(content, command, transform, clip);
                break;
            case PictureCommandKind.Backdrop:
            case PictureCommandKind.BackdropOfLayer when content.HasNoLayer:
                AddBackdrop(content, command, transform, clip);
                break;
            case PictureCommandKind.BackdropOfLayer:
                AddBackdropOfLayer(content, command, transform, clip);
                break;
            default:
                AddShadow(content, command, transform, clip);
                break;
        }
    }

    [SkipLocalsInit]
    private void AddShapeOrPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (command.Kind.IsPath())
        {
            AddPath(content, command, transform, clip);
            return;
        }
        ShapeFormula formula;
        bool isFormula;
        if (command.Kind == PictureCommandKind.Line)
        {
            var (from, to) = content.GetLine(command.Shape);
            isFormula = ShapeFormula.TryCreate(from, to, content.GetStroke(command.Stroke), transform, out formula);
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

    private void AddPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var path = content.GetPath(command.Kind, command.Shape);
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        if (stroke is null && IsClippedByItself(path, command.FillRule, transform, ref clip))
        {
            return;
        }
        if (GetPixels(path.Bounds, stroke, transform, clip) is { IsEmpty: false } pixels)
        {
            var job = _batch.Add(path, command.FillRule, stroke, transform, GetView(clip));
            AddTiles(content, command, job, stroke, pixels, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddShapeAsPath(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (from, to) = content.GetLine(command.Shape);
        var bounds = command.Kind == PictureCommandKind.Line ? RectF64.FromPoints(from, to) : content.GetRect(command.Shape);
        Stroke? stroke = command.Stroke == 0 ? null : content.GetStroke(command.Stroke);
        if (GetPixels(bounds, stroke, transform, clip) is { IsEmpty: false } pixels)
        {
            var job = _batch.Add(content, command, transform, GetView(clip));
            AddTiles(content, command, job, stroke, pixels, transform, clip);
        }
    }

    private void AddTiles(in PictureContent content, in PictureCommand command, int job, in Stroke? stroke, Rect32 pixels, in Matrix3x2F64 transform, int clip)
    {
        if (stroke is { Dashes.IsEmpty: false })
        {
            // A blur may need only part of its first cell.
            _batch.TrySetDashView(job, content.GetDashView(command, _clipMatrix, Rect32.Intersect(Clips[clip].Pixels, _cut)));
        }
        AddItem(content, command, CellItemKind.Tiles, job, pixels, transform, clip);
    }

    // The pixels that get tiles. A tile is the same one in each view, up to the last bit.
    private Rect32 GetView(int clip) => Rect32.Intersect(Clips[clip].Pixels, _view);

    // The pixels of a shape or its stroke, also the ones that its clip hides. Empty if none can be seen in the view.
    private Rect32 GetPixels(RectF64 bounds, in Stroke? stroke, in Matrix3x2F64 transform, int clip)
    {
        bounds = stroke is null ? transform.TransformBounds(bounds) : PathTiler.GetStrokeBounds(bounds, stroke.GetValueOrDefault(), transform);
        if (!bounds.IsFinite || RectF64.Intersect(bounds, _viewRect).IsEmpty)
        {
            return Rect32.Empty;
        }
        var pixels = bounds.RoundOut();
        return IsVisible(pixels, clip) ? pixels : Rect32.Empty;
    }

    // Whether a clip shows some of the pixels in the view.
    private bool IsVisible(Rect32 pixels, int clip) => Rect32.Intersect(pixels, Clips[clip].Pixels).IntersectsWith(_view);

    // A rectangle whose sides are horizontal and vertical, of any size.
    private void AddRect(RectF64 rect, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        rect = LeaveClipWithoutShape(rect, ref clip);
        if (RectF64.Intersect(rect, _viewRect).IsEmpty)
        {
            return;
        }
        if (clip == Everything && rect.Contains(_viewRect) && content.IsOpaque(command) && _layerCount == 0 && !_isInPainting && !_isLeftOut)
        {
            // Nobody sees what is below it. In a layer, the rest of the layer stays, so only the painter leaves it out.
            ClearItems();
        }
        var pixels = rect.RoundOut();
        if (IsVisible(pixels, clip) && HasPlace())
        {
            AddItem(content, command, CellItemKind.Rect, AddRect(rect), pixels, transform, clip);
        }
    }

    // Cuts a rectangle by its clip if this is a rectangle too. Then it needs no clip any more.
    private RectF64 LeaveClipWithoutShape(RectF64 rect, ref int clip)
    {
        ref readonly var state = ref Clips.UnsafeGetRefAt(clip);
        if (state.Shape != 0)
        {
            return rect;
        }
        clip = Everything;
        return RectF64.Intersect(rect, state.Rect);
    }

    // A side that is outside of the view can be anywhere, so let it be at the end of the view: then the cells there are covered completely.
    private int AddRect(RectF64 rect)
    {
        Rects.Add(new(rect.Left <= _viewRect.Left ? _viewRect.Left : rect.Left, rect.Top <= _viewRect.Top ? _viewRect.Top : rect.Top,
            rect.Right >= _viewRect.Right ? _view.Right + TileSize : rect.Right, rect.Bottom >= _viewRect.Bottom ? _view.Bottom + TileSize : rect.Bottom));
        return Rects.Count - 1;
    }

    private void AddFormula(in ShapeFormula formula, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var shape = _isSeamless ? CellSamples.GetLarger(formula.Shape) : formula.Shape;
        clip = LeaveClipOfSameShape(shape, clip);
        var pixels = formula.Bounds.RoundOut();
        if (IsVisible(pixels, clip))
        {
            Shapes.Add(new(shape));
            AddItem(content, command, CellItemKind.Shape, Shapes.Count - 1, pixels, transform, clip);
        }
    }

    private void AddItem(in PictureContent content, in PictureCommand command, CellItemKind kind, int index, Rect32 pixels, in Matrix3x2F64 transform, int clip)
    {
        AddItem(CreateItem(content, command, transform), kind, index, pixels, clip);
    }

    // What an item gets from its command: all but its place and its clip.
    private CellItem CreateItem(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform)
    {
        var paint = -1;
        if (command.HasSource && (paint = AddPaint(content, command, transform)) < 0)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return default; // Nothing: its colors have no place
        }
        return new()
        {
            Color = command.HasSource ? new(0, 0, 0, command.Opacity) : GetValues(command.Color),
            Paint = paint + 1,
            FillRule = command.Kind.IsPath() && command.Stroke == 0 ? command.FillRule : FillRule.NonZero,
            IsOpaque = content.IsOpaque(command),
        };
    }

    // Adds an item. The pixels are all that it can draw, also outside of its clip and of the view, unless something else has cut it already.
    private void AddItem(CellItem item, CellItemKind kind, int index, Rect32 pixels, int clip)
    {
        // In most lists that scroll, the clip only cuts the first and the last lines. An item that reaches out of its clip needs it, also if the clip ends
        // with whole pixels, because its cells do not. If the view decided this, the last bit of a pixel would depend on how a frame is divided. An item
        // that is only for cut cells needs its clip to find them.
        ref readonly var state = ref Clips.UnsafeGetRefAt(clip);
        var isInClip = state.Solid.Contains(Rect32.Intersect(pixels, Clips.UnsafeGetRefAt(Everything).Pixels));
        pixels = Rect32.Intersect(Rect32.Intersect(pixels, state.Pixels), _view);
        if (isInClip && !item.IsOnlyCut)
        {
            clip = Everything;
        }
        _bounds = Rect32.Union(_bounds, pixels);
        (item.Kind, item.Index, item.Pixels, item.Clip) = (kind, index, pixels, clip);
        Items.Add(item);
    }

    // What the cells get, multiplied by the alpha.
    private Vector4 GetValues(Color color)
    {
        if (!_convertsColors)
        {
            return color.ToPremultiplied();
        }
        if (color != _lastColor)
        {
            _lastColor = color;
            _lastValues = GetValues(color, _options.BlendSpace, _options.IsClipped);
        }
        return _lastValues;
    }

    /// <summary>Gets the numbers that a cell has for a color, multiplied by its alpha.</summary>
    /// <param name="color">The color.</param>
    /// <param name="blendSpace">What the cells mix.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector4 GetValues(Color color, BlendSpace blendSpace, bool isClipped)
        => blendSpace == BlendSpace.EncodedDisplayP3 ? GetDisplayP3Values(color, isClipped) : GetValues(color, blendSpace != BlendSpace.Linear, isClipped);

    /// <summary>Gets the numbers of a color in linear light or encoded sRGB, multiplied by its alpha.</summary>
    /// <param name="color">The color.</param>
    /// <param name="isEncoded">Whether the target mixes the encoded numbers of sRGB.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector4 GetValues(Color color, bool isEncoded, bool isClipped)
    {
        var values = color.ToLinear();
        if (isClipped)
        {
            values = Vector4.Clamp(values, Vector4.Zero, Vector4.One);
        }
        if (isEncoded)
        {
            var (red, green, blue) = Color.FromLinear(values.X, values.Y, values.Z).ToEncodedSrgb();
            values = new(red, green, blue, values.W);
        }
        return new(values.AsVector3() * values.W, values.W);
    }

    /// <summary>Gets the numbers of a color in encoded Display P3, multiplied by its alpha.</summary>
    /// <param name="color">The color.</param>
    /// <param name="isClipped">Whether the target only has numbers from 0 to 1.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Vector4 GetDisplayP3Values(Color color, bool isClipped)
    {
        var values = color.ToLinear();
        var (red, green, blue) = ColorSpaces.FromLinear(ColorSpace.DisplayP3, values.X, values.Y, values.Z);
        values = new((float)red, (float)green, (float)blue, values.W);
        if (isClipped)
        {
            values = Vector4.Clamp(values, Vector4.Zero, Vector4.One);
        }
        return new(values.AsVector3() * values.W, values.W);
    }

    // Puts each item on top of the rows that it touches.
    private bool TryAddRows(bool isLimited)
    {
        _openLayers.Clear();
        var backdropCount = 0;
        var count = Items.Count;
        var interval = Cancellation is null ? count : FrameCancellation.BatchSize(_rows.Count);
        for (var start = 0; start < count; start += interval)
        {
            if (start != 0)
            {
                Cancellation?.Check();
            }
            if (!TryAddRows(start, Math.Min(start + interval, count), ref backdropCount, isLimited))
            {
                return isLimited;
            }
        }
        return true;
    }

    private bool TryAddRows(int start, int endItem, ref int backdropCount, bool isLimited)
    {
        for (var i = start; i < endItem; i++)
        {
            ref readonly var item = ref Items.UnsafeGetRefAt(i);
            int row = (item.Pixels.Top >> TileShift) - _firstRow, end = GetEndCell(item.Pixels.Bottom) - _firstRow;
            if (item.Kind == CellItemKind.LayerEnd)
            {
                AddEndToRows(i, item.BlendMode.ReachesOut(), row, end);
                continue;
            }
            if (RowItems.Count > _limits.RowItems - (end - row)
                || (backdropCount < Backdrops.Count && Backdrops.UnsafeGetRefAt(backdropCount).Item == i && !TryAddRowsBelow(ref Backdrops.UnsafeGetRefAt(backdropCount++))))
            {
                if (isLimited)
                {
                    EndLayersInRows(i);
                    _itemLimits |= RenderLimitKinds.Shapes;
                }
                return false;
            }
            if (item.Kind == CellItemKind.LayerStart)
            {
                AddStartToRows(i, row, end);
                continue;
            }
            if (item.Kind != CellItemKind.Tiles)
            {
                for (; row < end; row++)
                {
                    AddToRow(row, new() { Item = i });
                }
                continue;
            }

            // The tiles and the spans come row by row.
            var result = _batch.GetResult(item.Index);
            if (result.IsLeftOut)
            {
                if (!isLimited)
                {
                    return false;
                }
                _itemLimits |= RenderLimitKinds.Shapes;
            }
            var tiles = result.Tiles;
            var spans = result.Spans;
            var firstRow = (result.Origin.Y >> TileShift) - _firstRow;
            for (int tile = 0, span = 0; tile < tiles.Length || span < spans.Length;)
            {
                row = Math.Min(tile < tiles.Length ? tiles[tile].Row : int.MaxValue, span < spans.Length ? spans[span].Row : int.MaxValue);
                var (firstTile, firstSpan) = (tile, span);
                while (tile < tiles.Length && tiles[tile].Row == row)
                {
                    tile++;
                }
                while (span < spans.Length && spans[span].Row == row)
                {
                    span++;
                }
                AddToRow(firstRow + row, new() { Item = i, FirstTile = firstTile, TileCount = tile - firstTile, FirstSpan = firstSpan, SpanCount = span - firstSpan });
            }
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddToRow(int row, CellRowItem item)
    {
        ref var top = ref _rows.UnsafeGetRefAt(row);
        item.Next = top;
        top = RowItems.Count;
        RowItems.Add(item);
    }
}
