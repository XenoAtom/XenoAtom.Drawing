// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Gpu;

#if METAL
namespace XenoAtom.Drawing.Metal;
#else
namespace XenoAtom.Drawing.Vulkan;
#endif

// What the backends have in common. Each one adds the constructors for its own textures.
public sealed partial class TextureImage : ImageSource
{
    private readonly TextureView? _view;
    private readonly PixelFormat _format;
    private readonly Lock _lock = new();

    // The changes since somebody has asked for them the last time, the only ones that are known.
    private long _revision = 1;
    private Rect32 _changes;
    private bool _isSeen;

    private TextureImage(Texture texture, TextureView? view, BitmapAlpha alpha)
    {
        ArgumentNullException.ThrowIfNull(texture);
        var name = view is null ? nameof(texture) : nameof(view);
        if (texture.Kind != TextureKind.Texture2D || texture.SampleCount != TextureSampleCount.Count1 || (texture.Usage & (TextureUsage.Sampled | TextureUsage.Cubemap)) != TextureUsage.Sampled)
        {
            throw new ArgumentException($"An image needs a 2D texture with one sample for each pixel and {nameof(TextureUsage)}.{nameof(TextureUsage.Sampled)}.", name);
        }
        _format = view?.Format ?? texture.Format;
        if (!IsSupported(_format))
        {
            throw new ArgumentException($"A renderer cannot draw a texture with the format {_format}.", name);
        }
        if (alpha is not (BitmapAlpha.Opaque or BitmapAlpha.PremultipliedLinear or BitmapAlpha.PremultipliedEncoded))
        {
            throw new ArgumentException("The colors of a texture must be multiplied by their alpha, or opaque.", nameof(alpha));
        }

        (Texture, _view, Alpha) = (texture, view, alpha);
        var level = (int)(view?.BaseMipLevel ?? 0);
        Size = new(Math.Max(1, (int)texture.Width >> level), Math.Max(1, (int)texture.Height >> level));
        Levels = (int)(view?.MipLevels ?? texture.MipLevels);
    }

    /// <summary>Gets what the alpha means.</summary>
    public BitmapAlpha Alpha { get; }

    /// <inheritdoc />
    public override Size32 Size { get; }

    /// <summary>
    /// Gets the image for a renderer that cannot read the texture, because it has another device or none, or because the texture is disposed. It is
    /// stretched to <see cref="Size"/>. The default is null: then such a renderer throws an exception.
    /// </summary>
    public Bitmap? Fallback { get; init; }

    /// <summary>
    /// Gets whether the pixels only change with <see cref="Invalidate()"/>. By default, it is <c>false</c>, and a <see cref="RedrawHistory"/> draws the image
    /// again in each frame. With <c>true</c>, it does so only after a call.
    /// </summary>
    public bool UsesExplicitInvalidation { get; init; }

    /// <summary>Says that all pixels have changed, or will have with the commands of the next frame. See <see cref="Invalidate(Rect32)"/>.</summary>
    public void Invalidate() => Invalidate(new Rect32(Point32.Zero, Size));

    /// <summary>Says that some pixels have changed, or will have with the commands of the next frame.</summary>
    /// <remarks>
    /// Any thread can call this. The change counts from the next <see cref="RedrawHistory.Update(Picture, in RenderOptions)"/> on. Without
    /// <see cref="UsesExplicitInvalidation"/>, it has no effect, because all pixels count as changed in each frame.
    /// </remarks>
    /// <param name="area">The pixels, where 0, 0 is the first one of the image. If it is empty, nothing has changed.</param>
    /// <exception cref="ArgumentOutOfRangeException">The area is not completely in the image.</exception>
    public void Invalidate(Rect32 area)
    {
        if (area.IsEmpty)
        {
            return;
        }
        if (!new Rect32(Point32.Zero, Size).Contains(area))
        {
            throw new ArgumentOutOfRangeException(nameof(area), area, $"The area has to be in the image of {Size.Width} × {Size.Height} pixels.");
        }
        lock (_lock)
        {
            _changes = _isSeen ? area : Rect32.Union(_changes, area);
            _revision += _isSeen ? 1 : 0;
            _isSeen = false;
        }
    }

    /// <inheritdoc />
    internal override Rect32 GetChangesSince(ref long revision)
    {
        var all = new Rect32(Point32.Zero, Size);
        if (IsDisposed)
        {
            // From now on, everybody sees the fallback, which never changes.
            var isKnown = revision == long.MaxValue;
            revision = long.MaxValue;
            return isKnown ? Rect32.Empty : all;
        }
        if (!UsesExplicitInvalidation)
        {
            return all;
        }
        lock (_lock)
        {
            var changes = revision == _revision ? Rect32.Empty : revision > 0 && revision == _revision - 1 ? _changes : all;
            (revision, _isSeen) = (_revision, true);
            return changes;
        }
    }

    /// <inheritdoc />
    internal override Bitmap? FallbackBitmap => Fallback;

    /// <inheritdoc />
    internal override bool CanBeKept => false;

    /// <inheritdoc />
    internal override bool IsOpaque => Alpha == BitmapAlpha.Opaque && Fallback is not { IsOpaque: false };

    /// <inheritdoc />
    internal override ImageColors Colors => SurfaceColors ?? (_format switch
    {
        PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R11_G11_B10_Float => ImageColors.Extended,
        _ when Alpha != BitmapAlpha.PremultipliedEncoded => ImageColors.Srgb,
        PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm_SRgb or PixelFormat.BC1_Rgb_UNorm_SRgb or PixelFormat.BC1_Rgba_UNorm_SRgb
            or PixelFormat.BC2_UNorm_SRgb or PixelFormat.BC3_UNorm_SRgb or PixelFormat.BC7_UNorm_SRgb => ImageColors.DecodedAlpha,
        _ => ImageColors.EncodedAlpha,
    });

    /// <summary>Gets what the shaders read.</summary>
    internal BindableResource Resource => _view is null ? Texture : _view;

    /// <summary>
    /// Gets the view with which the shaders read an alpha of 1 everywhere, or null if <see cref="Resource"/> is right as it is. Each renderer creates
    /// it for itself.
    /// </summary>
    internal TextureViewDescription? OpaqueView
    {
        get
        {
            // The view of the application can have a swizzle already.
            var swizzle = _view?.Swizzle ?? default;
            var isOne = swizzle.Alpha switch
            {
                TextureComponent.One => true,
                TextureComponent.Identity or TextureComponent.Alpha => !HasAlpha(_format),
                _ => false,
            };
            if (Alpha != BitmapAlpha.Opaque || isOne)
            {
                return null;
            }
            var description = _view is null
                ? new TextureViewDescription(Texture)
                : new(Texture, _format, _view.BaseMipLevel, _view.MipLevels, _view.BaseArrayLayer, _view.ArrayLayers);
            description.Swizzle = swizzle with { Alpha = TextureComponent.One };
            return description;
        }
    }

    /// <summary>Gets the recordings that need this version of a surface. Only the renderer creates these images.</summary>
    internal SurfaceReaders? SurfaceReaders { get; init; }

    /// <summary>Gets the colors of a surface texture, overriding what the format alone says. Only the renderer sets this.</summary>
    internal ImageColors? SurfaceColors { get; init; }

    /// <summary>Gets the number of levels.</summary>
    internal int Levels { get; }

    /// <summary>Gets whether the texture is disposed.</summary>
    internal bool IsDisposed => Texture.IsDisposed || _view is { IsDisposed: true };

    /// <inheritdoc />
    public override string ToString() => $"{nameof(TextureImage)} {Size.Width} × {Size.Height}, {_format}, {Alpha}";

    // All of them can be filtered on every device that has them.
    private static bool IsSupported(PixelFormat format) => format is
        PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm_SRgb
        or PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.B10_G10_R10_A2_UNorm or PixelFormat.R5_G6_B5_UNorm
        or PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R11_G11_B10_Float
        or PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgb_UNorm_SRgb or PixelFormat.BC1_Rgba_UNorm or PixelFormat.BC1_Rgba_UNorm_SRgb
        or PixelFormat.BC2_UNorm or PixelFormat.BC2_UNorm_SRgb or PixelFormat.BC3_UNorm or PixelFormat.BC3_UNorm_SRgb or PixelFormat.BC7_UNorm or PixelFormat.BC7_UNorm_SRgb;

    private static bool HasAlpha(PixelFormat format)
        => format is not (PixelFormat.R5_G6_B5_UNorm or PixelFormat.R11_G11_B10_Float or PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgb_UNorm_SRgb);
}
