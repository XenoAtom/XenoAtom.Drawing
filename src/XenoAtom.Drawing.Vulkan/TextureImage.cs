// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A texture of the application as an image: a 3D view, a video, or a picture that was drawn into a texture.</summary>
/// <remarks>
/// <para>
/// <b>Pixels.</b> They are the ones that the texture has when the GPU executes the commands of <see cref="VulkanRenderer"/>. So the application
/// can write to the texture for each frame, with commands that come before these, and draw the same <see cref="Picture"/> again.
/// </para>
/// <para>
/// <b>Colors.</b> A format with sRGB is decoded, and all others have linear light. If a texture without sRGB has encoded numbers, create it with
/// <see cref="TextureUsage.MutableFormat"/>, and give a view with the format for sRGB. A texture with several levels is drawn with them when it
/// gets smaller. Nobody else makes them: see <see cref="CommandBuffer.GenerateMipmaps(Texture)"/>.
/// </para>
/// <para>
/// <b>Lifetime.</b> The texture belongs to the application, and this object needs no disposal. After the texture is disposed, a renderer cannot
/// draw it any more, but what was recorded before can still be submitted. When the device is lost, create a texture and an image on the new
/// device, and record the pictures again.
/// </para>
/// <para>
/// A renderer that has drawn a texture with <see cref="BitmapAlpha.Opaque"/> can keep its memory until the renderer draws its next frame or is
/// disposed.
/// </para>
/// <para>
/// A renderer that cannot read the texture takes the <see cref="Fallback"/>. Without one, it throws before it draws anything.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque);
/// recorder.DrawImage(view, new RectF64(0, 0, 640, 360));
/// </code>
/// </example>
public sealed class TextureImage : ImageSource
{
    private readonly TextureView? _view;
    private readonly PixelFormat _format;

    /// <summary>Creates an image with all levels of a texture.</summary>
    /// <param name="texture">
    /// The texture: 2D, with one layer and one sample, <see cref="TextureUsage.Sampled"/>, and a format with red, green and blue as normalized
    /// numbers or as floats with up to 16 bits.
    /// </param>
    /// <param name="alpha">
    /// What the alpha means: <see cref="BitmapAlpha.Opaque"/>, where the alpha of the texture can be anything and counts as 1, or
    /// <see cref="BitmapAlpha.PremultipliedLinear"/>, which <see cref="VulkanRenderer"/> draws into a transparent texture whose format has sRGB or
    /// floats. If another program has multiplied the colors after they were encoded, as many do, neither value is right: convert the pixels before.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="texture"/> is null.</exception>
    /// <exception cref="ArgumentException">A renderer cannot draw such a texture, or the alpha is <see cref="BitmapAlpha.Straight"/>.</exception>
    public TextureImage(Texture texture, BitmapAlpha alpha) : this(texture, null, alpha)
    {
        if (texture.ArrayLayers != 1)
        {
            throw new ArgumentException("The texture has several layers. Give a view of one of them.", nameof(texture));
        }
    }

    /// <summary>Creates an image with a part of a texture, or with another format.</summary>
    /// <param name="view">A view of one layer. It belongs to the application, as the texture does.</param>
    /// <param name="alpha">What the alpha means: <see cref="BitmapAlpha.Opaque"/> or <see cref="BitmapAlpha.PremultipliedLinear"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="view"/> is null.</exception>
    /// <exception cref="ArgumentException">A renderer cannot draw such a texture, or the alpha is <see cref="BitmapAlpha.Straight"/>.</exception>
    public TextureImage(TextureView view, BitmapAlpha alpha) : this(GetTexture(view), view, alpha)
    {
        if (view.ArrayLayers != 1)
        {
            throw new ArgumentException("The view has several layers.", nameof(view));
        }
    }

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
        if (alpha is not (BitmapAlpha.Opaque or BitmapAlpha.PremultipliedLinear))
        {
            throw new ArgumentException("The colors of a texture must be multiplied by their alpha, or opaque.", nameof(alpha));
        }

        (Texture, _view, Alpha) = (texture, view, alpha);
        var level = (int)(view?.BaseMipLevel ?? 0);
        Size = new(Math.Max(1, (int)texture.Width >> level), Math.Max(1, (int)texture.Height >> level));
        Levels = (int)(view?.MipLevels ?? texture.MipLevels);
    }

    /// <summary>Gets the texture.</summary>
    public Texture Texture { get; }

    /// <summary>Gets what the alpha means.</summary>
    public BitmapAlpha Alpha { get; }

    /// <inheritdoc />
    public override Size32 Size { get; }

    /// <summary>
    /// Gets the image for a renderer that cannot read the texture, because it has another device or none, or because the texture is disposed. It is
    /// stretched to <see cref="Size"/>. The default is null: then such a renderer throws an exception.
    /// </summary>
    public Bitmap? Fallback { get; init; }

    /// <inheritdoc />
    internal override Bitmap? FallbackBitmap => Fallback;

    /// <inheritdoc />
    internal override bool IsOpaque => Alpha == BitmapAlpha.Opaque && Fallback is not { IsOpaque: false };

    /// <inheritdoc />
    internal override bool HasExtendedRange => _format is PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R11_G11_B10_Float;

    /// <summary>Gets the view of the application, or null if the image has the whole texture.</summary>
    internal TextureView? View => _view;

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

    /// <summary>Gets the number of levels.</summary>
    internal int Levels { get; }

    /// <summary>Gets whether the texture is disposed.</summary>
    internal bool IsDisposed => Texture.IsDisposed || _view is { IsDisposed: true };

    /// <inheritdoc />
    public override string ToString() => $"{nameof(TextureImage)} {Size.Width} × {Size.Height}, {_format}, {Alpha}";

    // All of them can be filtered on every device that has them.
    private static bool IsSupported(PixelFormat format) => format is
        PixelFormat.R8_G8_B8_A8_UNorm or PixelFormat.R8_G8_B8_A8_UNorm_SRgb or PixelFormat.B8_G8_R8_A8_UNorm or PixelFormat.B8_G8_R8_A8_UNorm_SRgb
        or PixelFormat.R10_G10_B10_A2_UNorm or PixelFormat.R5_G6_B5_UNorm or PixelFormat.R16_G16_B16_A16_Float or PixelFormat.R11_G11_B10_Float
        or PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgb_UNorm_SRgb or PixelFormat.BC1_Rgba_UNorm or PixelFormat.BC1_Rgba_UNorm_SRgb
        or PixelFormat.BC2_UNorm or PixelFormat.BC2_UNorm_SRgb or PixelFormat.BC3_UNorm or PixelFormat.BC3_UNorm_SRgb or PixelFormat.BC7_UNorm or PixelFormat.BC7_UNorm_SRgb;

    private static bool HasAlpha(PixelFormat format)
        => format is not (PixelFormat.R5_G6_B5_UNorm or PixelFormat.R11_G11_B10_Float or PixelFormat.BC1_Rgb_UNorm or PixelFormat.BC1_Rgb_UNorm_SRgb);

    private static Texture GetTexture(TextureView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Target;
    }
}
