// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws pictures into memory, without a GPU and without a driver: for servers, tools, tests and shared memory.</summary>
/// <remarks>
/// <para>
/// For a single image, call <see cref="Picture.ToBitmap(Size32)"/>. Keep a renderer for many frames: it keeps its memory, so that it allocates
/// nothing any more after the first ones. If the last 600 frames needed much less list space than an earlier one, it frees all of it and begins again, as with
/// <see cref="Trim"/>. But what the last frame without a <see cref="RenderOptions.Area"/> needed stays, however many small areas are drawn after it.
/// There is nothing to dispose. Only one thread at a time can use a renderer.
/// </para>
/// <para>
/// A picture is drawn over what is in the target. With <see cref="RenderOptions.ContinuesTarget"/>, blend modes and backdrops read it too.
/// Otherwise, pixels that it does not touch are neither read nor written, and what an opaque shape hides is not read. With a <see cref="RenderOptions.Background"/>, all pixels are written and none is read. So do not clear the target before if there is a
/// background, or if the first thing in a picture fills all of it.
/// </para>
/// <para>
/// The pixels are the same ones as with the renderer for Vulkan, up to 1 of 255. Only where the contours of a path overlap, or where the edge of a shape
/// meets the one of a clip, single pixels can differ by up to three of the 16 samples that decide there. Where an image is enlarged, reduced or turned,
/// a place that is nearly in the middle between two others can be rounded to the other one, in about one of 20,000 pixels. The colors are computed
/// with floats, and are rounded once, at the end.
/// </para>
/// <para>
/// A picture that is too large for the memory of a frame, about 1 GB plus up to 512 MB of blur pixels, is drawn in parts, one after the other.
/// When the array for blurs grows, the old and new arrays can briefly take up to 1 GB together. Drawing in parts takes longer,
/// but every byte is the same. It is divided 64 times at most, and not below 16 × 16 pixels. What does not fit into a part then is left out, for example the
/// last ones of more than a million shapes in the same place. These are the same ones each time. What is below an opaque rectangle that covers the
/// whole part does not count. A picture is also drawn only up to its first 4,194,304 commands. The ones of a picture that it draws count each time.
/// </para>
/// <para>
/// By default, a <see cref="WritableBitmap"/> in a picture is copied before anything is drawn, and later only what has changed in it. So a picture can also be
/// drawn into a bitmap that it shows. Set <see cref="ReadsWritableBitmapsDirectly"/> to read its pixels directly under its lock instead. The renderer keeps any copies, and the smaller levels of images that are drawn below 0.71 of their size: a third more memory for
/// most formats. The ones of a <see cref="Bitmap"/> live as long as the bitmap, and all renderers share them.
/// </para>
/// <para>
/// The glyphs of a text up to 64 pixels are kept as images for the next frames, in up to 64 MB by default. If there are more, the oldest ones are not chosen: all
/// are forgotten and made again. With a <see cref="RenderOptions.SubpixelOrder"/>, the pixels below such a text are read.
/// </para>
/// <para>
/// What is in more than 64 clips or 64 layers is not drawn. Straight rectangles do not count as clips, and neither do rounded ones that hide nothing.
/// On a thread with a small stack, fewer pictures and layers fit into each other, and what is too deep for it is not drawn either.
/// </para>
/// <para>
/// A blur is drawn from all that it reads, also from what is outside of the target. All blurs of a picture can read 256 times as many pixels as the target
/// has, or 67,108,864 if this is more. The layers and backdrops after that are left out.
/// </para>
/// <para>
/// The time grows with the number of pixels that all shapes cover together, and a small picture can draw others very often. A program that draws
/// the pictures of somebody else can limit their work and pass a <see cref="CancellationToken"/> to stop a long frame.
/// </para>
/// </remarks>
public sealed partial class BitmapRenderer
{
    private readonly CacheBudgets _budgets;
    private readonly CellLimits _limits;
    private readonly int _costPerHelper;
    private CellShared _shared;
    private CellRenderer _renderer;
    private ListUse _listUse;
    private OutputPlan? _outputPlan;
    private bool _readsWritableBitmapsDirectly;
    private bool _isRendering;

    // Tests cancel at each check in turn.
    internal Action? OnCancellationCheck { set => _shared.OnCancellationCheck = value; }

    /// <summary>Creates a renderer. It gets its memory with the first pictures.</summary>
    public BitmapRenderer() : this(CellLimits.Default)
    {
    }

    /// <summary>Creates a renderer with budgets for its caches.</summary>
    /// <param name="budgets">What to keep between frames. Each unset budget uses the usual limit.</param>
    public BitmapRenderer(in CacheBudgets budgets) : this(CellLimits.Default, budgets: budgets)
    {
    }

    /// <summary>Creates a renderer that takes another amount of memory at most.</summary>
    /// <param name="limits">How much memory it can take.</param>
    /// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
    /// <param name="budgets">What to keep between frames.</param>
    internal BitmapRenderer(CellLimits limits, int costPerHelper = SharedWork.DefaultCostPerHelper, in CacheBudgets budgets = default)
    {
        (_limits, _costPerHelper) = (limits, costPerHelper);
        _budgets = budgets;
        _shared = CreateShared(Environment.ProcessorCount - 1);
        _renderer = new(limits, _shared);
    }

    /// <summary>Gets how often the last frame, or the last image in it, could still have been divided because of its memory.</summary>
    internal int DivisionsLeft => _shared.DivisionsLeft;

    /// <summary>Gets for how many pixels the last frame has drawn the pictures of blurs, graphs, planes and backdrops, also the ones that were drawn for nothing.</summary>
    internal long PixelsOfPictures => _shared.Surfaces.RentedPixels;

    /// <summary>Gets or sets how many threads draw a picture at most. At first, this is the number of processors.</summary>
    /// <remarks>
    /// <para>
    /// The thread that calls this renderer always draws. If a picture takes longer than about a tenth of a millisecond, threads of the
    /// <see cref="ThreadPool"/> help it, if they are free. None stays alive for this. The number does not change a single bit of the pixels. A server that
    /// draws many pictures at the same time sets 1: then each picture takes one thread, and all of them together the least time.
    /// </para>
    /// <para>
    /// For each thread that has helped, the renderer keeps about 200 KB, and 4 KB for each level of layers in each other, or 64 KB if the layer is seamless.
    /// A thread that draws small blurred layers in parallel can also keep two scratch pictures of up to 1 MB each.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The number is less than 1.</exception>
    public int MaxThreads
    {
        get => _shared.MaxHelpers + 1;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _shared.MaxHelpers = value - 1;
        }
    }

    /// <summary>
    /// Gets or sets whether each frame reads the pixels of a <see cref="WritableBitmap"/> directly while holding its lock, instead of copying them.
    /// At first, this is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// By default, the renderer copies every <see cref="WritableBitmap"/> before drawing and keeps that copy between frames, so other threads wait
    /// only for the copy. Enable this when the caller already keeps large bitmaps in memory (such as off-screen buffers composited at 1:1 into a display) and
    /// wants to avoid keeping a second full copy of their pixels.
    /// </para>
    /// <para>
    /// Output pixels are identical byte for byte. All referenced bitmaps (and the target when it is a <see cref="WritableBitmap"/>) are locked in a fixed global
    /// order so concurrent renderers never deadlock with each other. When a picture draws into a <see cref="WritableBitmap"/> that it also shows, that target bitmap is still
    /// copied so the renderer never reads while writing it. Reduced levels for bitmaps drawn smaller are allocated lazily only when needed, and
    /// <see cref="RenderStatistics.ImageCache"/> reports only memory owned by the renderer.
    /// </para>
    /// <para>
    /// A <see cref="WritableBitmap"/> lock is mutually exclusive: while a direct-read frame runs, both writers and other readers (such as <see cref="WritableBitmap.LockRead"/>,
    /// <see cref="WritableBitmap.Snapshot"/>, or another renderer) on other threads wait until the frame finishes. Do not enable this when other threads cannot wait for a full
    /// frame, when frames are slow, or when another thread holds locks on multiple <see cref="WritableBitmap"/> instances at once (which can invert the renderer's internal lock order).
    /// Callbacks invoked during rendering (such as a custom <see cref="GlyphSource"/>) must not lock any <see cref="WritableBitmap"/> used by the frame.
    /// <c>VulkanRenderer</c> always uploads bitmaps to its own GPU textures and does not have this option. <see cref="Trim"/> preserves this setting.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Changed while the renderer is drawing a frame.</exception>
    public bool ReadsWritableBitmapsDirectly
    {
        get => _readsWritableBitmapsDirectly;
        set
        {
            if (_isRendering)
            {
                throw new InvalidOperationException("ReadsWritableBitmapsDirectly cannot be changed while drawing a frame.");
            }
            _readsWritableBitmapsDirectly = value;
            _shared.ReadsWritableBitmapsDirectly = value;
        }
    }

    /// <summary>Frees the memory that the next frame can get again: lists, images of glyphs, copies of bitmaps, and pictures of blurs.</summary>
    /// <remarks>
    /// Call it when nothing will be drawn for a while, or when the system asks for memory. A renderer only looks for old things when it draws, so without this
    /// call, it keeps what the last frames had. Complete frames at full quality have the same pixels after a trim. The next frame takes as long as a first one.
    /// The garbage collector frees the memory when it runs next. <see cref="MaxThreads"/> and <see cref="ReadsWritableBitmapsDirectly"/> stay.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Called while the renderer is drawing a frame.</exception>
    public void Trim()
    {
        if (_isRendering)
        {
            throw new InvalidOperationException("The renderer cannot be trimmed while drawing a frame.");
        }
        TrimCore();
    }

    private void TrimCore()
    {
        // A thread that comes too late to help can still have the old objects, so they are not changed.
        _removals = Removals + new CacheRemovals(_shared.Images.EntryCount, _shared.Paintings.Count + GlyphCounts.Kept, CachedLayerBytes > 0 ? 1 : 0);
        var shared = CreateShared(_shared.MaxHelpers);
        (_renderer, _shared, _listUse) = (new(_limits, shared), shared, default);
    }

    /// <summary>Draws a picture over the pixels of a bitmap.</summary>
    /// <remarks>The bitmap reports the rectangle around the drawing as changed. If nothing is drawn, it does not change.</remarks>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(WritableBitmap target, Picture picture) => Render(target, picture, default);

    /// <summary>Draws a picture over the pixels of a bitmap.</summary>
    /// <remarks>
    /// The bitmap reports the rectangle around the drawing as changed. With a <see cref="RenderOptions.Background"/>, this covers the
    /// <see cref="RenderOptions.Area"/> or the whole bitmap. An empty area leaves it unchanged, as does a picture that draws nothing and has no background.
    /// </remarks>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">An optional token to stop preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The options conflict or the target does not support the requested output.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An output color setting is invalid.</exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(WritableBitmap target, Picture picture, in RenderOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Render(target, picture.Content, options, options.GetSlots(picture), cancellationToken);
    }

    /// <summary>Draws a picture over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is the default value, which has no pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(BitmapSpan target, Picture picture) => Render(target, picture, default);

    /// <summary>Draws a picture over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">An optional token to stop preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> has no pixels, the options conflict or the target does not support the requested output.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An output color setting is invalid.</exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(BitmapSpan target, Picture picture, in RenderOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Render(target, picture.Content, options, options.GetSlots(picture), cancellationToken);
    }

    /// <summary>Draws what is in a recorder over the pixels of a bitmap.</summary>
    /// <remarks>The bitmap reports the rectangle around the drawing as changed. If nothing is drawn, it does not change.</remarks>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(WritableBitmap target, PictureRecorder recorder) => Render(target, recorder, default);

    /// <summary>Draws what is in a recorder over the pixels of a bitmap.</summary>
    /// <remarks>
    /// The bitmap reports the rectangle around the drawing as changed. With a <see cref="RenderOptions.Background"/>, this covers the
    /// <see cref="RenderOptions.Area"/> or the whole bitmap. An empty area leaves it unchanged, as does a picture that draws nothing and has no background.
    /// </remarks>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">An optional token to stop preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The options conflict or the target does not support the requested output.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An output color setting is invalid.</exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(WritableBitmap target, PictureRecorder recorder, in RenderOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return Render(target, recorder.Content, options, options.GetSlots(recorder), cancellationToken);
    }

    /// <summary>Draws what is in a recorder over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is the default value, which has no pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(BitmapSpan target, PictureRecorder recorder) => Render(target, recorder, default);

    /// <summary>Draws what is in a recorder over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">An optional token to stop preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> has no pixels, the options conflict or the target does not support the requested output.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An output color setting is invalid.</exception>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(BitmapSpan target, PictureRecorder recorder, in RenderOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return Render(target, recorder.Content, options, options.GetSlots(recorder), cancellationToken);
    }

    private RenderResult RenderAll(WritableBitmap target, in PictureContent content, in RenderOptions options, FrameSlots? slots, OutputPlan? output)
    {
        var all = new Rect32(Point32.Zero, target.Size);
        var area = options.Area.Intersect(all);
        var headroom = OutputPlan.GetEffectiveHeadroom(target.Format, options.Output);
        BeginCounting(content, options, area, all);
        if (area.IsEmpty)
        {
            _ = Complete(default);
            EndCounting();
            return default;
        }
        var extent = options.GetExtent(area, all.Size);
        try
        {
            _shared.Begin(content, all, BackdropArea.GetAreaToDraw(content, options.Transform, area, all, _shared.Cancellation, options.BlurQuality), options, extent, slots, headroom, target);
            DrawPictureImages(options, headroom);
            var pixels = GetBounds(area);
            if (_shared.Images.TryGetLockedTarget(out var lockedTarget))
            {
                if (area.Count > 1 || ReadsBackdrop(content, options))
                {
                    _shared.Images.MarkTargetChanges(pixels);
                    Draw(content, all, area, lockedTarget, options, output, headroom);
                    return Complete(_renderer.Result.Add(content.Effects));
                }

                var directFrameOptions = GetFrameOptions(all, target.Format, options, output, headroom);
                var directView = CellFrame.GetCells(pixels, all);
                if (!_renderer.TryBuild(content, directFrameOptions, directView))
                {
                    _shared.Images.MarkTargetChanges(pixels);
                    _renderer.DrawHalves(content, directFrameOptions, directView, GetCells(lockedTarget, pixels, options, output));
                    return Complete(_renderer.Result.Add(content.Effects));
                }
                var directChanges = options.Background is null ? _renderer.Frame.Bounds : pixels;
                if (!directChanges.IsEmpty)
                {
                    _shared.Images.MarkTargetChanges(directChanges);
                    _renderer.DrawRows(GetCells(lockedTarget, pixels, options, output));
                }
                return Complete(_renderer.Result.Add(content.Effects));
            }
            if (area.Count > 1 || ReadsBackdrop(content, options))
            {
                using var writer = target.LockWrite(pixels);
                Draw(content, all, area, writer.Target, options, output, headroom);
                return Complete(_renderer.Result.Add(content.Effects));
            }

            // The frame is built before the bitmap is locked, so that other threads wait only for the pixels.
            var frameOptions = GetFrameOptions(all, target.Format, options, output, headroom);
            var view = CellFrame.GetCells(pixels, all);
            if (!_renderer.TryBuild(content, frameOptions, view))
            {
                using var writer = target.LockWrite(pixels);
                _renderer.DrawHalves(content, frameOptions, view, GetCells(writer.Target, pixels, options, output));
                return Complete(_renderer.Result.Add(content.Effects));
            }
            var changes = options.Background is null ? _renderer.Frame.Bounds : pixels;
            if (!changes.IsEmpty)
            {
                using var writer = target.LockWrite(changes);
                _renderer.DrawRows(GetCells(writer.Target, pixels, options, output));
            }
            return Complete(_renderer.Result.Add(content.Effects));
        }
        finally
        {
            EndFrame(extent);
        }
    }

    private RenderResult RenderAll(BitmapSpan target, in PictureContent content, in RenderOptions options, FrameSlots? slots, OutputPlan? output)
    {
        var all = new Rect32(Point32.Zero, target.Size);
        var area = options.Area.Intersect(all);
        var headroom = OutputPlan.GetEffectiveHeadroom(target.Format, options.Output);
        BeginCounting(content, options, area, all);
        if (area.IsEmpty)
        {
            _ = Complete(default);
            EndCounting();
            return default;
        }
        var extent = options.GetExtent(area, all.Size);
        try
        {
            _shared.Begin(content, all, BackdropArea.GetAreaToDraw(content, options.Transform, area, all, _shared.Cancellation, options.BlurQuality), options, extent, slots, headroom);
            DrawPictureImages(options, headroom);
            Draw(content, all, area, target, options, output, headroom);
            return Complete(_renderer.Result.Add(content.Effects));
        }
        finally
        {
            EndFrame(extent);
        }
    }

    // The pictures that the frame shows as images are complete before the frame begins.
    private void DrawPictureImages(in RenderOptions options, double? headroom = null)
    {
        var images = _shared.Images;
        foreach (ref readonly var step in images.Steps)
        {
            var (image, all) = (step.Image, new Rect32(Point32.Zero, step.Image.PixelSize));
            var picture = step.Picture.Content;
            var target = images.GetTarget(image);
            var pictureOptions = PictureImageState.GetOptions(image, options, image.GetMatrix(all.Size));
            Draw(picture, all, all, target, pictureOptions, output: null, headroom);
            images.SetDrawn(image, _renderer.Result.Add(picture.Effects));
            _renderer.Frame.Clear();
            _renderer.Result = default;
            _shared.BeginPicture();
        }
    }

    private CellShared CreateShared(int helpers)
        => new(_limits, _costPerHelper, _budgets.Layers) { MaxHelpers = helpers, ImageBudget = _budgets.Images, Counters = _counters, ReadsWritableBitmapsDirectly = _readsWritableBitmapsDirectly };

    /// <summary>Gets the bytes of image pixels kept by the renderer, including smaller levels.</summary>
    internal long CachedImageBytes => _shared.Images.Bytes;

    /// <summary>Gets the bytes of paintings and small glyphs, including those of nested frames.</summary>
    internal long CachedShapeBytes
    {
        get
        {
            var bytes = _shared.Paintings.Size;
            for (var renderer = _renderer; renderer is not null; renderer = renderer.Frame.Inner)
            {
                bytes += renderer.Frame.Glyphs.RetainedBytes;
            }
            return bytes;
        }
    }

    /// <summary>Gets the bytes of spare surfaces, including unused pixels in each array.</summary>
    internal long CachedLayerBytes => _shared.Surfaces.Capacity * LightSurface.BytesPerPixel;

    private void EndFrame(FrameExtent extent)
    {
        _renderer.Frame.Clear();
        _renderer.Result = default;
        _shared.EndFrame();
        _shared.Limiter.Clear();
        TrimCaches(extent);
        EndCounting();
    }

    private void TrimCaches(FrameExtent extent)
    {
        if (_listUse.EndFrame(_shared.TakeListSize(), extent))
        {
            TrimCore();
            return;
        }
        if (_budgets.Images is { } images)
        {
            _shared.Images.TrimTo(images);
        }
        if (_budgets.Shapes is { } shapes && CachedShapeBytes > shapes)
        {
            _shared.Paintings.TrimTo(shapes / 2);
            // Glyphs can use what the paintings leave. The outermost frames get first choice.
            var remaining = shapes - _shared.Paintings.Size;
            for (var renderer = _renderer; renderer is not null; renderer = renderer.Frame.Inner)
            {
                var glyphs = renderer.Frame.Glyphs;
                glyphs.TrimTo(remaining);
                remaining -= glyphs.RetainedBytes;
            }
        }
    }

    private static Rect32 GetBounds(in PixelArea area)
    {
        var bounds = area[0];
        for (var i = 1; i < area.Count; i++)
        {
            bounds = Rect32.Union(bounds, area[i]);
        }
        return bounds;
    }

    private void Draw(in PictureContent content, Rect32 all, in PixelArea area, BitmapSpan target, in RenderOptions options, OutputPlan? output, double? headroom)
    {
        var frameOptions = GetFrameOptions(all, target.Format, options, output, headroom);
        if (ReadsBackdrop(content, options))
        {
            // The picture of a backdrop has the old pixels, and is made before any row writes. A later part can also read what an earlier one has replaced.
            var cells = GetCells(target, all, options, output);
            if (_renderer.TryBuild(content, frameOptions, all, cells))
            {
                _renderer.DrawRows(cells);
            }
            else
            {
                var stride = target.Size.Width * target.Format.BytesPerPixel;
                using var buffer = new PooledBuffer<byte>(checked(stride * target.Size.Height));
                BitmapMemory.CopyRows(target.Pixels, target.Stride, buffer.Span, stride, stride, target.Size.Height);
                var old = new BitmapSpan(target.Size, target.Format, target.Alpha, buffer.Span, stride);
                _renderer.DrawHalves(content, frameOptions, all, cells, GetCells(old, all, options, output));
            }
            return;
        }
        for (var i = 0; i < area.Count; i++)
        {
            _renderer.Draw(content, frameOptions, area[i], GetCells(target, area[i], options, output));
        }
    }

    private static bool ReadsBackdrop(in PictureContent content, in RenderOptions options)
        => options.ContinuesTarget && (content.Effects & PictureEffects.HasBackdrop) != 0;

    private static CellFrameOptions GetFrameOptions(Rect32 visible, BitmapFormat format, in RenderOptions options, OutputPlan? output = null, double? headroom = null)
    {
        var blendSpace = options.BlendSpace.Normalize();
        var text = new TextOptions(options.TextWeightCorrection, new(options.TextOrder, options.IsSmallTextFitted));
        var isClipped = output?.IsClipped(blendSpace) ?? OutputPlan.IsDefaultClipped(format, blendSpace);
        var ditheredBits = output?.GetDitheredBits(format) ?? OutputPlan.GetDefaultDitheredBits(format);
        return CellFrameOptions.Create(options.Transform, visible, blendSpace, isClipped, ditheredBits, text, headroom, options.BlurQuality);
    }

    private static CellTarget GetCells(BitmapSpan target, Rect32 pixels, in RenderOptions options, OutputPlan? output = null, bool isEncodedFloat = false)
    {
        var blendSpace = options.BlendSpace.Normalize();
        var isClipped = output?.IsClipped(blendSpace) ?? OutputPlan.IsDefaultClipped(target.Format, blendSpace);
        Vector4? background = options.Background is { } color ? CellFrame.GetValues(color, blendSpace, isClipped) : null;
        return new(target, pixels, blendSpace, background, output, isEncodedFloat) { ContinuesTarget = options.ContinuesTarget };
    }

    /// <summary>Draws a picture into a new bitmap.</summary>
    internal static Bitmap Draw(in PictureContent content, Size32 size, in RenderOptions options, FrameSlots? slots, out RenderResult result)
    {
        options.CheckNewSrgbBitmap();
        const BitmapFormat format = BitmapFormat.Rgba8Srgb;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        var pixels = new byte[BitmapMemory.GetLength(size, format, BitmapAlpha.Straight)];
        result = new BitmapRenderer().Render(new BitmapSpan(size, format, BitmapAlpha.Straight, pixels), content, options with { Background = options.Background ?? default(Color) }, slots, default);
        return Bitmap.FromArray(pixels, size, format, PixelKernels.IsOpaque8(pixels) ? BitmapAlpha.Opaque : BitmapAlpha.Straight);
    }
}
