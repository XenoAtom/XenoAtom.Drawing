// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How a <see cref="DrawingSurface"/> mixes its colors and stores its pixels.</summary>
/// <remarks>
/// By default a surface uses 8 bits per channel in linear sRGB, which cuts colors outside of sRGB.
/// Set <see cref="IsFloat16"/> to keep colors outside of sRGB in any <see cref="BlendSpace"/>, or choose
/// <see cref="BlendSpace.EncodedDisplayP3"/> for an 8-bit Display P3 canvas.
/// </remarks>
public readonly record struct SurfaceOptions
{
    /// <summary>Gets what the surface mixes. By default it is linear light. An HTML canvas uses <see cref="BlendSpace.EncodedSrgb"/> or <see cref="BlendSpace.EncodedDisplayP3"/>.</summary>
    public BlendSpace BlendSpace { get; init; }

    /// <summary>Gets whether alpha stays one after each draw. By default, the surface has transparency.</summary>
    public bool IsOpaque { get; init; }

    /// <summary>
    /// Gets whether each channel is stored as a 16-bit float instead of 8 bits. Works with every <see cref="BlendSpace"/>:
    /// <see cref="BlendSpace.Linear"/> keeps wide-gamut and HDR light; encoded spaces keep numbers below 0 and above 1 with the mirrored sRGB curve.
    /// </summary>
    public bool IsFloat16 { get; init; }
}

/// <summary>Pixels that stay from one recording to the next. Create one with a renderer and use both on one thread at a time.</summary>
/// <remarks>
/// The first pixels are transparent, or black if <see cref="SurfaceOptions.IsOpaque"/> is set. Each recording draws over the old pixels,
/// as with <see cref="RenderOptions.ContinuesTarget"/>. A surface on the GPU submits its own commands, in order, without waiting.
/// Dispose it before its renderer.
/// </remarks>
public sealed partial class DrawingSurface : IDisposable
{
    private readonly SurfaceView _view;

    internal DrawingSurface(SurfaceView view) => _view = view;

    /// <summary>Gets the size in pixels.</summary>
    public Size32 Size => _view.Size;

    /// <summary>Gets the options chosen when the surface was created.</summary>
    public SurfaceOptions Options => _view.Options;

    /// <summary>Gets the same live image each time, for showing the surface in a picture.</summary>
    /// <remarks>
    /// Use the same kind of renderer and, on a GPU, the same device. The view goes with its surface. For an image that stays
    /// as it was, also for drawing into the surface itself, take a <see cref="Snapshot"/>.
    /// </remarks>
    public ImageSource View => _view;

    /// <summary>Draws the recording once over the old pixels. The recorder keeps its content. Open scopes draw as if they ended here.</summary>
    /// <remarks>For cancellable drawing, use a separate bitmap with a <see cref="BitmapRenderer"/> and a <see cref="CancellationToken"/>.</remarks>
    /// <param name="recorder">What to draw.</param>
    /// <returns>What the renderer omitted or reduced. If anything was omitted, nothing was drawn.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException">The recording shows the view of this surface.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the recording.</exception>
    /// <exception cref="ObjectDisposedException">The surface, its renderer or a required image is disposed.</exception>
    /// <exception cref="NotSupportedException">The renderer cannot read an image and it has no fallback.</exception>
    public RenderResult Render(PictureRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return _view.Draw(recorder.Content);
    }

    /// <summary>Draws a picture once over the old pixels.</summary>
    /// <param name="picture">What to draw.</param>
    /// <inheritdoc cref="Render(PictureRecorder)" path="/remarks|/returns|/exception[not(@cref='T:System.ArgumentNullException')]" />
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    public RenderResult Render(Picture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return _view.Draw(picture.Content);
    }

    /// <summary>Shares the pixels of this moment as an image that never changes.</summary>
    /// <remarks>The surface takes another place for its next write. The snapshot can outlive the surface, but not its GPU renderer.</remarks>
    /// <returns>The image. Dispose it after its last use.</returns>
    /// <exception cref="ObjectDisposedException">The surface or its renderer is disposed.</exception>
    public SurfaceSnapshot Snapshot() => new(_view.Acquire());

    /// <summary>Releases spare versions and unused read buffers. The current pixels, snapshots and outstanding reads stay valid.</summary>
    /// <exception cref="ObjectDisposedException">The surface or its renderer is disposed.</exception>
    public void Trim() => _view.Trim();

    /// <summary>Releases the surface. Pictures can no longer show its view. Snapshots and reads stay valid.</summary>
    public void Dispose() => _view.Close();
}

/// <summary>An image of one moment of a <see cref="DrawingSurface"/>. Keep it until the last render that uses it.</summary>
public sealed class SurfaceSnapshot : ImageSource, IDisposable
{
    private SurfacePixels? _pixels;

    internal SurfaceSnapshot(SurfacePixels pixels) => (_pixels, Size, IsOpaque, Colors) = (pixels, pixels.Size, pixels.IsOpaque, pixels.Colors);

    /// <summary>Gets the size in pixels.</summary>
    public override Size32 Size { get; }

    internal override bool IsOpaque { get; }
    internal override ImageColors Colors { get; }
    internal override bool IsSlot => true;

    internal override SlotState ReadSlot()
    {
        var pixels = _pixels;
        ObjectDisposedException.ThrowIf(pixels is null, this);
        return new(pixels.Acquire(), new(Point32.Zero, Size), 1);
    }

    /// <summary>Releases this image. A later render of a picture that needs it throws an <see cref="ObjectDisposedException"/>.</summary>
    /// <remarks>
    /// A <see cref="Picture"/> keeps the reference, not a copy. GPU commands already recorded by the renderer still work, even if they have not
    /// been submitted yet. Without this call, the memory of a snapshot on the GPU stays until the renderer is disposed.
    /// </remarks>
    public void Dispose() => Interlocked.Exchange(ref _pixels, null)?.EndRead();
}
