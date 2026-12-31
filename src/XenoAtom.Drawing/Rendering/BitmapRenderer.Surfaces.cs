// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

public sealed partial class BitmapRenderer
{
    /// <summary>Creates a transparent surface that mixes linear light.</summary>
    /// <param name="size">The width and height in pixels.</param>
    /// <returns>A surface that draws with this renderer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width or height is not positive.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    public DrawingSurface CreateSurface(Size32 size) => CreateSurface(size, default);

    /// <summary>Creates a surface that keeps its pixels in memory, for example when the application often reads them.</summary>
    /// <param name="size">The width and height in pixels.</param>
    /// <param name="options">How to store and mix the colors.</param>
    /// <returns>A surface that draws with this renderer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width or height is not positive.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The blend space does not exist.</exception>
    public DrawingSurface CreateSurface(Size32 size, in SurfaceOptions options) => new(new BitmapView(this, size, options));

    private sealed partial class BitmapView : SurfaceView
    {
        private readonly BitmapRenderer _renderer;

        public BitmapView(BitmapRenderer renderer, Size32 size, in SurfaceOptions options) : base(size, options)
        {
            _renderer = renderer;
            Current = CreatePixels();
        }

        protected override SurfacePixels CreatePixels()
        {
            var format = Options.IsFloat16 ? BitmapFormat.RgbaF16Linear
                : Options.BlendSpace.IsDisplayP3() ? BitmapFormat.Rgba8DisplayP3 : BitmapFormat.Rgba8Srgb;
            return new Pixels(new(Size, format, Storage)
            {
                IsEncodedFloat = Options.IsFloat16 && Options.BlendSpace.IsEncoded(),

                // The alpha of the bitmap already says how the colors are multiplied. With the flag of the shader, each pixel would be cut to sRGB once more.
                SurfaceColors = GetImageColors(Options) & ~ImageColors.EncodedAlpha,
            });
        }

        protected override RenderResult Render(SurfacePixels previous, SurfacePixels target, in PictureContent content)
        {
            var bitmap = (WritableBitmap)target.Image;
            var all = new Rect32(Point32.Zero, Size);
            var missing = target.Missing;
            if (previous != target && !missing.IsEmpty && !PictureBackground.Clears(content, all) && PictureBackground.Find(content, Matrix3x2F64.Identity, all) is null)
            {
                Copy(previous, bitmap, missing);
            }
            return _renderer.DrawSurface(bitmap, content, RenderOptions);
        }

        private sealed class Pixels(WritableBitmap image) : SurfacePixels(image);
    }

    // One batch is indivisible. For a single part we know all omissions before we begin to paint. For several, commit a copy at the end.
    private RenderResult DrawAllToSurface(WritableBitmap bitmap, in PictureContent content, in RenderOptions options, FrameSlots? slots)
    {
        var all = new Rect32(Point32.Zero, bitmap.Size);
        const FrameExtent extent = FrameExtent.Small;
        BeginCounting(content, options, all, all);
        try
        {
            _shared.Begin(content, all, all, options, extent, slots, target: bitmap);
            DrawPictureImages(options);
            var frame = GetFrameOptions(all, bitmap.Format, options);
            if (frame.BlendSpace.IsEncoded())
            {
                // The next recording reads these products. A pattern could leave color where alpha rounds to zero.
                frame.DitheredBits = 0;
            }
            if (_shared.Images.TryGetLockedTarget(out var lockedTarget))
            {
                return Complete(DrawSurfaceTarget(lockedTarget, bitmap.IsEncodedFloat, content, frame, all, options, out var lockedChanges, markChanges: true));
            }
            var writer = bitmap.LockWrite();
            var changes = Rect32.Empty;
            try
            {
                return Complete(DrawSurfaceTarget(writer.Target, bitmap.IsEncodedFloat, content, frame, all, options, out changes, markChanges: false));
            }
            finally
            {
                writer.End(changes);
            }
        }
        finally
        {
            EndFrame(extent);
        }
    }

    private RenderResult DrawSurfaceTarget(BitmapSpan target, bool isEncodedFloat, in PictureContent content, in CellFrameOptions frame, Rect32 all, in RenderOptions options, out Rect32 changes, bool markChanges)
    {
        changes = Rect32.Empty;
        var cells = GetCells(target, all, options, isEncodedFloat: isEncodedFloat);
        if (_renderer.TryBuild(content, frame, all, cells))
        {
            var result = _renderer.Result.Add(content.Effects);
            if (result.IsComplete && !_renderer.Frame.Bounds.IsEmpty)
            {
                if (markChanges)
                {
                    _shared.Images.MarkTargetChanges(_renderer.Frame.Bounds);
                }
                _renderer.DrawRows(cells);
                changes = _renderer.Frame.Bounds;
            }
            return result;
        }
        using var copy = new PooledBuffer<byte>(target.Pixels.Length);
        target.Pixels.CopyTo(copy.Span);
        var scratch = new BitmapSpan(target.Size, target.Format, target.Alpha, copy.Span, target.Stride);
        _renderer.DrawHalves(content, frame, all, GetCells(scratch, all, options, isEncodedFloat: isEncodedFloat), cells);
        var split = _renderer.Result.Add(content.Effects);
        if (split.IsComplete)
        {
            if (markChanges)
            {
                _shared.Images.MarkTargetChanges(all);
            }
            copy.Span.CopyTo(target.Pixels);
            changes = all;
        }
        return split;
    }
}
