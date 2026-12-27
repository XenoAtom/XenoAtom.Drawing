// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws pictures into memory, without a GPU and without a driver: for servers, tools, tests and shared memory.</summary>
/// <remarks>
/// <para>
/// For a single image, call <see cref="Picture.ToBitmap(int, int)"/>. Keep a renderer for many frames: it keeps its memory, so that it allocates
/// nothing any more after the first ones. If the last 120 frames needed much less than one before them, it frees all of it and begins again, as with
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
/// A picture that is too large for the memory of a frame, about 1 GB and 640 MB for its blurs, is drawn in parts, one after the other. This takes longer,
/// but every byte is the same. It is divided 64 times at most, and not below 16 × 16 pixels. What does not fit into a part then is left out, for example the
/// last ones of more than a million shapes in the same place. These are the same ones each time. What is below an opaque rectangle that covers the
/// whole part does not count. A picture is also drawn only up to its first 4,194,304 commands. The ones of a picture that it draws count each time.
/// </para>
/// <para>
/// A <see cref="WritableBitmap"/> in a picture is copied before anything is drawn, and later only what has changed in it. So a picture can also be
/// drawn into a bitmap that it shows. The renderer keeps the copies, and the smaller levels of images that are drawn below 0.71 of their size: a third more memory for
/// most formats. The ones of a <see cref="Bitmap"/> live as long as the bitmap, and all renderers share them.
/// </para>
/// <para>
/// The glyphs of a text up to 64 pixels are kept as images for the next frames, in up to 64 MB. If there are more, the oldest ones are not chosen: all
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
    private readonly CellLimits _limits;
    private readonly int _costPerHelper;
    private CellShared _shared;
    private CellRenderer _renderer;
    private ListUse _listUse;
    private OutputPlan? _outputPlan;

    // Tests cancel at each check in turn.
    internal Action? OnCancellationCheck { set => _shared.OnCancellationCheck = value; }

    /// <summary>Creates a renderer. It gets its memory with the first pictures.</summary>
    public BitmapRenderer() : this(CellLimits.Default)
    {
    }

    /// <summary>Creates a renderer that takes another amount of memory at most.</summary>
    /// <param name="limits">How much memory it can take.</param>
    /// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
    internal BitmapRenderer(CellLimits limits, int costPerHelper = SharedWork.DefaultCostPerHelper)
    {
        (_limits, _costPerHelper) = (limits, costPerHelper);
        _shared = new(limits, costPerHelper) { MaxHelpers = Environment.ProcessorCount - 1 };
        _renderer = new(limits, _shared);
    }

    /// <summary>Gets how often the last frame, or the last image in it, could still have been divided because of its memory.</summary>
    internal int DivisionsLeft => _shared.DivisionsLeft;

    /// <summary>Gets or sets how many threads draw a picture at most. At first, this is the number of processors.</summary>
    /// <remarks>
    /// <para>
    /// The thread that calls this renderer always draws. If a picture takes longer than about a tenth of a millisecond, threads of the
    /// <see cref="ThreadPool"/> help it, if they are free. None stays alive for this. The number does not change a single bit of the pixels. A server that
    /// draws many pictures at the same time sets 1: then each picture takes one thread, and all of them together the least time.
    /// </para>
    /// <para>
    /// For each thread that has helped, the renderer keeps about 200 KB, and 4 KB for each level of layers in each other, or 64 KB if the layer is seamless.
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

    /// <summary>Frees the memory that the next frame can get again: lists, images of glyphs, copies of bitmaps, and pictures of blurs.</summary>
    /// <remarks>
    /// Call it when nothing will be drawn for a while, or when the system asks for memory. A renderer only looks for old things when it draws, so without this
    /// call, it keeps what the last frames had. The next frame has the same pixels as without this call, but it takes as long as a first one. The garbage
    /// collector frees the memory when it runs next. <see cref="MaxThreads"/> stays.
    /// </remarks>
    public void Trim()
    {
        // A thread that comes too late to help can still have the old objects, so they are not changed.
        var shared = new CellShared(_limits, _costPerHelper) { MaxHelpers = _shared.MaxHelpers };
        (_renderer, _shared, _listUse) = (new(_limits, shared), shared, default);
    }

    /// <summary>Draws a picture over the pixels of a bitmap.</summary>
    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(WritableBitmap target, Picture picture) => Render(target, picture, default);

    /// <summary>Draws a picture over the pixels of a bitmap.</summary>
    /// <remarks>
    /// The change of the bitmap is the rectangle around what is drawn. With a <see cref="RenderOptions.Background"/>, it is the one around the
    /// <see cref="RenderOptions.Area"/>, or everything. Nobody sees a half of the picture. If it draws nothing and has no background, or if the area is
    /// empty, the bitmap does not change.
    /// </remarks>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The area needs a background or the options conflict with <see cref="RenderOptions.ContinuesTarget"/>.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(WritableBitmap target, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Render(target, picture.Content, options, options.GetSlots(picture));
    }

    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/summary|/returns|/exception"/>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">Stops preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(WritableBitmap target, Picture picture, in RenderOptions options, CancellationToken cancellationToken)
    {
        using var scope = _shared.BeginCancellation(cancellationToken);
        return Render(target, picture, options);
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
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is the default value, which has no pixels. Or the options have a <see cref="RenderOptions.Area"/>, but no
    /// <see cref="RenderOptions.Background"/>, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(BitmapSpan target, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Render(target, picture.Content, options, options.GetSlots(picture));
    }

    /// <inheritdoc cref="Render(BitmapSpan, Picture, in RenderOptions)" path="/summary|/returns|/exception"/>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">Stops preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(BitmapSpan target, Picture picture, in RenderOptions options, CancellationToken cancellationToken)
    {
        using var scope = _shared.BeginCancellation(cancellationToken);
        return Render(target, picture, options);
    }

    /// <summary>Draws what is in a recorder over the pixels of a bitmap.</summary>
    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(WritableBitmap target, PictureRecorder recorder) => Render(target, recorder, default);

    /// <summary>Draws what is in a recorder over the pixels of a bitmap.</summary>
    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The area needs a background or the options conflict with <see cref="RenderOptions.ContinuesTarget"/>.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(WritableBitmap target, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return Render(target, recorder.Content, options, options.GetSlots(recorder));
    }

    /// <inheritdoc cref="Render(WritableBitmap, PictureRecorder, in RenderOptions)" path="/summary|/returns|/exception"/>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">Stops preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(WritableBitmap target, PictureRecorder recorder, in RenderOptions options, CancellationToken cancellationToken)
    {
        using var scope = _shared.BeginCancellation(cancellationToken);
        return Render(target, recorder, options);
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
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is the default value, which has no pixels. Or the options have a <see cref="RenderOptions.Area"/>, but no
    /// <see cref="RenderOptions.Background"/>, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public RenderResult Render(BitmapSpan target, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return Render(target, recorder.Content, options, options.GetSlots(recorder));
    }

    /// <inheritdoc cref="Render(BitmapSpan, PictureRecorder, in RenderOptions)" path="/summary|/returns|/exception"/>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <param name="cancellationToken">Stops preparation and drawing. Code supplied by the caller can still run to completion.</param>
    /// <exception cref="OperationCanceledException">
    /// Cancellation was requested. An already cancelled token changes nothing. Otherwise the area can be partly drawn.
    /// Draw it again with its background, or discard the canvas with <see cref="RenderOptions.ContinuesTarget"/>.
    /// </exception>
    public RenderResult Render(BitmapSpan target, PictureRecorder recorder, in RenderOptions options, CancellationToken cancellationToken)
    {
        using var scope = _shared.BeginCancellation(cancellationToken);
        return Render(target, recorder, options);
    }

    private RenderResult RenderAll(WritableBitmap target, in PictureContent content, in RenderOptions options, FrameSlots? slots)
    {
        var all = new Rect32(Point32.Zero, target.Size);
        var area = GetArea(all, options);
        var output = OutputPlan.Resolve(target.Format, options, ref _outputPlan);
        var headroom = OutputPlan.GetEffectiveHeadroom(target.Format, options.Output);
        if (area.IsEmpty)
        {
            return default;
        }
        var extent = options.GetExtent(area, all.Size);
        try
        {
            _shared.Begin(content, all, BackdropArea.GetAreaToDraw(content, options.Transform, area, all, _shared.Cancellation), options, extent, slots, headroom);
            DrawPictureImages(options, headroom);
            var pixels = GetBounds(area);
            if (area.Count > 1 || ReadsBackdrop(content, options))
            {
                using var writer = target.LockWrite(pixels);
                Draw(content, all, area, writer.Target, options, output, headroom);
                return _renderer.Result.Add(content.Effects);
            }

            // The frame is built before the bitmap is locked, so that other threads wait only for the pixels.
            var frameOptions = GetFrameOptions(all, target.Format, options, output, headroom);
            var view = CellFrame.GetCells(pixels, all);
            if (!_renderer.TryBuild(content, frameOptions, view))
            {
                using var writer = target.LockWrite(pixels);
                _renderer.DrawHalves(content, frameOptions, view, GetCells(writer.Target, pixels, options, output));
                return _renderer.Result.Add(content.Effects);
            }
            var changes = options.Background is null ? _renderer.Frame.Bounds : pixels;
            if (!changes.IsEmpty)
            {
                using var writer = target.LockWrite(changes);
                _renderer.DrawRows(GetCells(writer.Target, pixels, options, output));
            }
            return _renderer.Result.Add(content.Effects);
        }
        finally
        {
            EndFrame(extent);
        }
    }

    private RenderResult RenderAll(BitmapSpan target, in PictureContent content, in RenderOptions options, FrameSlots? slots)
    {
        if (target.Size.Width <= 0)
        {
            throw new ArgumentException("The target has no pixels.", nameof(target));
        }
        var all = new Rect32(Point32.Zero, target.Size);
        var area = GetArea(all, options);
        var output = OutputPlan.Resolve(target.Format, options, ref _outputPlan);
        var headroom = OutputPlan.GetEffectiveHeadroom(target.Format, options.Output);
        if (area.IsEmpty)
        {
            return default;
        }
        var extent = options.GetExtent(area, all.Size);
        try
        {
            _shared.Begin(content, all, BackdropArea.GetAreaToDraw(content, options.Transform, area, all, _shared.Cancellation), options, extent, slots, headroom);
            DrawPictureImages(options, headroom);
            Draw(content, all, area, target, options, output, headroom);
            return _renderer.Result.Add(content.Effects);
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

    private void EndFrame(FrameExtent extent)
    {
        _renderer.Frame.Clear();
        _renderer.Result = default;
        _shared.EndFrame();
        _shared.Limiter.Clear();
        if (_listUse.EndFrame(_shared.TakeListSize(), extent))
        {
            Trim();
        }
    }

    // The pixels of the target that are drawn.
    private static PixelArea GetArea(Rect32 all, in RenderOptions options)
    {
        options.CheckTarget();
        return options.Area.Intersect(all);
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
                var old = new BitmapSpan(buffer.Span, target.Size, stride, target.Format, target.Alpha);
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
        return CellFrameOptions.Create(options.Transform, visible, blendSpace, isClipped, ditheredBits, text, headroom);
    }

    private static CellTarget GetCells(BitmapSpan target, Rect32 pixels, in RenderOptions options, OutputPlan? output = null, bool isEncodedFloat = false)
    {
        var blendSpace = options.BlendSpace.Normalize();
        var isClipped = output?.IsClipped(blendSpace) ?? OutputPlan.IsDefaultClipped(target.Format, blendSpace);
        Vector4? background = options.Background is { } color ? CellFrame.GetValues(color, blendSpace, isClipped) : null;
        return new(target, pixels, blendSpace, background, output, isEncodedFloat) { ContinuesTarget = options.ContinuesTarget };
    }

    /// <summary>Draws a picture into a new bitmap.</summary>
    internal static Bitmap Draw(in PictureContent content, int width, int height, in RenderOptions options, FrameSlots? slots, out RenderResult result)
    {
        options.CheckNewSrgbBitmap();
        const BitmapFormat format = BitmapFormat.Rgba8Srgb;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var size = new Size32(width, height);
        var pixels = new byte[BitmapMemory.GetLength(size, format, BitmapAlpha.Straight)];
        result = new BitmapRenderer().Render(new BitmapSpan(pixels, size, size.Width * format.BytesPerPixel, format, BitmapAlpha.Straight), content, options with { Background = options.Background ?? default(Color) }, slots);
        return Bitmap.FromArray(pixels, size, format, PixelKernels.IsOpaque8(pixels) ? BitmapAlpha.Opaque : BitmapAlpha.Straight);
    }
}
