// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws pictures into memory, without a GPU and without a driver: for servers, tools, tests and shared memory.</summary>
/// <remarks>
/// <para>
/// For a single image, call <see cref="Picture.ToBitmap(int, int)"/>. Keep a renderer for many frames: it keeps its memory, so that it allocates
/// nothing any more after the first ones. There is nothing to dispose. Only one thread at a time can use a renderer.
/// </para>
/// <para>
/// A picture is drawn over what is in the target. Pixels that it does not touch are neither read nor written, and what an opaque shape hides is
/// not read. With a <see cref="RenderOptions.Background"/>, all pixels are written and none is read. So do not clear the target before if there is a
/// background, or if the first thing in a picture fills all of it.
/// </para>
/// <para>
/// The pixels are the same ones as with the renderer for Vulkan, up to 1 of 255. Only where the contours of a path overlap, or where the edge of a shape
/// meets the one of a clip, single pixels can differ by up to three of the 16 samples that decide there. Where an image is enlarged, reduced or turned,
/// a place that is nearly in the middle between two others can be rounded to the other one, in about one of 20,000 pixels. The colors are computed
/// with floats, and are rounded once, at the end.
/// </para>
/// <para>
/// A picture that is too large for the memory of a frame, about 1 GB, is drawn in parts, one after the other. This takes longer, but every
/// byte is the same. It is divided 64 times at most, and not below 16 × 16 pixels. What does not fit into a part then is left out, for example the
/// last ones of more than a million shapes in the same place. These are the same ones each time. What is below an opaque rectangle that covers the
/// whole part does not count. A picture is also drawn only up to its first 4,194,304 commands. The ones of a picture that it draws count each time.
/// </para>
/// <para>
/// A <see cref="WritableBitmap"/> in a picture is copied before anything is drawn, and later only what has changed in it. So a picture can also be
/// drawn into a bitmap that it shows. The renderer keeps the copies, and the smaller levels of images that are drawn smaller: a third more memory for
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
/// The time grows with the number of pixels that all shapes cover together, and a small picture can draw others very often. A program that draws
/// the pictures of somebody else has to limit them itself.
/// </para>
/// <para>
/// This renderer is not finished. So far it draws fills, strokes, text and shadows with colors, gradients and images, and pictures, clips, layers and
/// backdrops with them. With a layer or a backdrop that blurs, it throws a <see cref="NotImplementedException"/>.
/// </para>
/// </remarks>
public sealed class BitmapRenderer
{
    private const int TileSize = TileBuilder.TileSize;

    private readonly CellLimits _limits;
    private readonly CellFrame _frame;
    private readonly CellPainter _painter;
    private int _divisionsLeft;

    // The parts of the target that are not drawn yet. The last one is the next.
    private UnsafeList<Rect32> _parts = new();

    /// <summary>Creates a renderer. It gets its memory with the first pictures.</summary>
    public BitmapRenderer() : this(CellLimits.Default)
    {
    }

    /// <summary>Creates a renderer that takes another amount of memory at most.</summary>
    internal BitmapRenderer(CellLimits limits)
    {
        _limits = limits;
        _frame = new(limits);
        _painter = new(limits.Entries);
    }

    /// <summary>Draws a picture over the pixels of a bitmap.</summary>
    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(WritableBitmap target, Picture picture) => Render(target, picture, default);

    /// <summary>Draws a picture over the pixels of a bitmap.</summary>
    /// <remarks>
    /// The change of the bitmap is the rectangle around what is drawn. With a <see cref="RenderOptions.Background"/>, it is the one around the
    /// <see cref="RenderOptions.Area"/>, or everything. Nobody sees a half of the picture. If it draws nothing and has no background, or if the area is
    /// empty, the bitmap does not change.
    /// </remarks>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The options have a <see cref="RenderOptions.Area"/>, but no <see cref="RenderOptions.Background"/>.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(WritableBitmap target, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Render(target, picture.Content, options);
    }

    /// <summary>Draws a picture over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is the default value, which has no pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(BitmapSpan target, Picture picture) => Render(target, picture, default);

    /// <summary>Draws a picture over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is the default value, which has no pixels. Or the options have a <see cref="RenderOptions.Area"/>, but no
    /// <see cref="RenderOptions.Background"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(BitmapSpan target, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Render(target, picture.Content, options);
    }

    /// <summary>Draws what is in a recorder over the pixels of a bitmap.</summary>
    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(WritableBitmap target, PictureRecorder recorder) => Render(target, recorder, default);

    /// <summary>Draws what is in a recorder over the pixels of a bitmap.</summary>
    /// <inheritdoc cref="Render(WritableBitmap, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The options have a <see cref="RenderOptions.Area"/>, but no <see cref="RenderOptions.Background"/>.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target or an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(WritableBitmap target, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        Render(target, recorder.Content, options);
    }

    /// <summary>Draws what is in a recorder over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is the default value, which has no pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(BitmapSpan target, PictureRecorder recorder) => Render(target, recorder, default);

    /// <summary>Draws what is in a recorder over pixels that belong to somebody else.</summary>
    /// <param name="target">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is the default value, which has no pixels. Or the options have a <see cref="RenderOptions.Area"/>, but no
    /// <see cref="RenderOptions.Background"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback. Nothing is drawn.</exception>
    public void Render(BitmapSpan target, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        Render(target, recorder.Content, options);
    }

    private void Render(WritableBitmap target, in PictureContent content, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(target);
        var all = new Rect32(Point32.Zero, target.Size);
        var area = GetArea(all, options);
        if (area.IsEmpty)
        {
            return;
        }
        _divisionsLeft = _limits.Divisions;
        _parts.Clear();
        _frame.Begin(content);
        try
        {
            // The frame is built before the bitmap is locked, so that other threads wait only for the pixels.
            var isAtOnce = area.Count == 1 && CellFrame.CanSee(all);
            var pixels = GetBounds(area);
            var view = GetCells(pixels, all);
            if (isAtOnce && TryBuild(content, view, all, target.Format, options))
            {
                var changes = options.Background is null ? _frame.Bounds : pixels;
                if (!changes.IsEmpty)
                {
                    using var writer = target.LockWrite(changes);
                    DrawRows(writer.Target, pixels, options);
                }
                return;
            }

            using var allWriter = target.LockWrite(pixels);
            if (isAtOnce)
            {
                AddHalves(view);
                DrawParts(content, all, pixels, allWriter.Target, options);
            }
            else
            {
                Draw(content, all, area, allWriter.Target, options);
            }
        }
        finally
        {
            _frame.Clear();
        }
    }

    private void Render(BitmapSpan target, in PictureContent content, in RenderOptions options)
    {
        if (target.Size.Width <= 0)
        {
            throw new ArgumentException("The target has no pixels.", nameof(target));
        }
        var all = new Rect32(Point32.Zero, target.Size);
        var area = GetArea(all, options);
        if (area.IsEmpty)
        {
            return;
        }
        _divisionsLeft = _limits.Divisions;
        _parts.Clear();
        _frame.Begin(content);
        try
        {
            Draw(content, all, area, target, options);
        }
        finally
        {
            _frame.Clear();
        }
    }

    // The pixels of the target that are drawn.
    private static PixelArea GetArea(Rect32 all, in RenderOptions options)
    {
        if (!options.Area.IsEverything && options.Background is null)
        {
            throw new ArgumentException($"{nameof(RenderOptions)}.{nameof(RenderOptions.Area)} needs a {nameof(RenderOptions.Background)}. Without it, the picture would be drawn over its own old pixels.", nameof(options));
        }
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

    // The whole cells that have some pixels. Cells are always drawn completely, so a part of them is the same as in a complete frame.
    private static Rect32 GetCells(Rect32 pixels, Rect32 visible) => Rect32.Intersect(
        new(pixels.Left & -TileSize, pixels.Top & -TileSize, (int)Math.Min((pixels.Right + (long)TileSize - 1) & -TileSize, int.MaxValue), (int)Math.Min((pixels.Bottom + (long)TileSize - 1) & -TileSize, int.MaxValue)), visible);

    // A target that is wider or higher than a million pixels is divided into pictures of their own. Only its size says where, so that it always
    // gets the same pixels.
    private void Draw(in PictureContent content, Rect32 visible, in PixelArea area, BitmapSpan target, in RenderOptions options)
    {
        if (CellFrame.CanSee(visible))
        {
            for (var i = 0; i < area.Count; i++)
            {
                var pixels = Rect32.Intersect(area[i], visible);
                if (!pixels.IsEmpty)
                {
                    _parts.Add(GetCells(pixels, visible));
                    DrawParts(content, visible, pixels, target, options);
                }
            }
            return;
        }
        var (first, second) = Halve(visible, isBeside: visible.Width > visible.Height);
        Draw(content, first, area, target, options);
        Draw(content, second, area, target, options);
    }

    // Draws parts of whole cells. One for which there is not enough memory is halved. This does not change the pixels: all parts begin here, so they
    // also have the same stack. Only some pixels of their cells may be needed.
    private void DrawParts(in PictureContent content, Rect32 visible, Rect32 pixels, BitmapSpan target, in RenderOptions options)
    {
        while (_parts.Count > 0)
        {
            var view = _parts.RemoveLast();
            if (TryBuild(content, view, visible, target.Format, options))
            {
                DrawRows(target, pixels, options);
            }
            else
            {
                AddHalves(view);
            }
        }
    }

    // Fewer rows are always less memory, except if there are too many shapes: a million lines from the top to the bottom are in each row.
    private void AddHalves(Rect32 view)
    {
        _divisionsLeft--;
        var (first, second) = Halve(view, isBeside: view.Height <= TileSize || (_frame.IsFull && view.Width > view.Height));
        _parts.Add(second);
        _parts.Add(first);
    }

    // Two parts with whole cells, beside each other or one below the other.
    private static (Rect32 First, Rect32 Second) Halve(Rect32 area, bool isBeside)
    {
        if (isBeside)
        {
            var column = area.Left + (area.Width / 2 + TileSize - 1) / TileSize * TileSize;
            return (new(area.Left, area.Top, column, area.Bottom), new(column, area.Top, area.Right, area.Bottom));
        }
        var row = area.Top + (area.Height / 2 + TileSize - 1) / TileSize * TileSize;
        return (new(area.Left, area.Top, area.Right, row), new(area.Left, row, area.Right, area.Bottom));
    }

    // One cell is always drawn, and so is each part that cannot be divided any more. What needs more memory than there can be is left out in it.
    private bool TryBuild(in PictureContent content, Rect32 view, Rect32 visible, BitmapFormat format, in RenderOptions options)
    {
        var isLimited = _divisionsLeft == 0 || (view.Width <= TileSize && view.Height <= TileSize);
        var ditheredBits = format switch { BitmapFormat.RgbaF16Linear => 0, BitmapFormat.Rgb10Srgb => 10, _ => 8 };
        var text = new TextOptions(options.TextWeightCorrection, new(options.SubpixelOrder, options.IsSmallTextFitted));
        return _frame.TryBuild(content, options.Transform, view, visible, IsEncoded(options), isClipped: !format.IsLinear, ditheredBits, text, isLimited);
    }

    private void DrawRows(BitmapSpan target, Rect32 pixels, in RenderOptions options)
    {
        Vector4? background = options.Background is { } color ? CellFrame.GetValues(color, IsEncoded(options), isClipped: !target.Format.IsLinear) : null;
        var cells = new CellTarget(target, pixels, IsEncoded(options), background);
        for (var row = 0; row < _frame.RowCount; row++)
        {
            _painter.DrawRow(_frame, row, cells);
        }
    }

    private static bool IsEncoded(in RenderOptions options) => options.BlendSpace == BlendSpace.EncodedSrgb;

    /// <summary>Draws a picture into a new bitmap.</summary>
    internal static Bitmap Draw(in PictureContent content, int width, int height, in RenderOptions options)
    {
        const BitmapFormat format = BitmapFormat.Rgba8Srgb;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var size = new Size32(width, height);
        var pixels = new byte[BitmapMemory.GetLength(size, format, BitmapAlpha.Straight)];
        new BitmapRenderer().Render(new BitmapSpan(pixels, size, size.Width * format.BytesPerPixel, format, BitmapAlpha.Straight), content, options with { Background = options.Background ?? default(Color) });
        return Bitmap.FromArray(pixels, size, format, PixelKernels.IsOpaque8(pixels) ? BitmapAlpha.Opaque : BitmapAlpha.Straight);
    }
}
