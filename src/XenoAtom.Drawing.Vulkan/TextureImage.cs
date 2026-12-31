// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A texture of the application as an image: a 3D view, a video, or a picture that was drawn into a texture.</summary>
/// <remarks>
/// <para>
/// <b>Pixels.</b> They are the ones that the texture has when the GPU executes the commands of <see cref="VulkanRenderer"/>. So the application
/// can write to the texture for each frame, with commands that come before these, and draw the same <see cref="Picture"/> again. If it changes
/// less often, set <see cref="UsesExplicitInvalidation"/>, and call <see cref="Invalidate()"/> after each change. A <see cref="RedrawHistory"/> then
/// does not draw it again in between.
/// </para>
/// <para>
/// <b>Colors.</b> A format with sRGB is decoded, and all others have linear light. If a texture without sRGB has encoded numbers, create it with
/// <see cref="TextureUsage.MutableFormat"/>, and give a view with the format for sRGB. With <see cref="BitmapAlpha.PremultipliedEncoded"/>, this is not
/// needed. Only floats have linear light then.
/// </para>
/// <para>
/// <b>Levels.</b> <see href="https://xenoatom.github.io/drawing/docs/vulkan/#textures-of-your-program">Supply each level</see>.
/// <see cref="CommandBuffer.GenerateMipmaps(Texture)"/> is right for linear products and opaque textures, not for encoded products.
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
public sealed partial class TextureImage
{
    /// <summary>Creates an image with all levels of a texture.</summary>
    /// <param name="texture">
    /// The texture: 2D, with one layer and one sample, <see cref="TextureUsage.Sampled"/>, and a format with red, green and blue as normalized
    /// numbers or as floats with up to 16 bits.
    /// </param>
    /// <param name="alpha">
    /// What the alpha means: <see cref="BitmapAlpha.Opaque"/>, where the alpha of the texture can be anything and counts as 1, or
    /// <see cref="BitmapAlpha.PremultipliedLinear"/>, which <see cref="VulkanRenderer"/> draws into a transparent texture whose format has sRGB or
    /// floats. Many other programs multiply the colors after they were encoded, such as a page with WebGL: this is
    /// <see cref="BitmapAlpha.PremultipliedEncoded"/>, which needs a bit more time.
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
    /// <param name="alpha">
    /// What the alpha means: <see cref="BitmapAlpha.Opaque"/>, <see cref="BitmapAlpha.PremultipliedLinear"/> or <see cref="BitmapAlpha.PremultipliedEncoded"/>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="view"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A renderer cannot draw such a texture, the alpha is <see cref="BitmapAlpha.Straight"/>, or a view with sRGB and
    /// <see cref="BitmapAlpha.PremultipliedEncoded"/> reads a color as alpha or alpha as a color.
    /// </exception>
    public TextureImage(TextureView view, BitmapAlpha alpha) : this(GetTexture(view), view, alpha)
    {
        if (view.ArrayLayers != 1)
        {
            throw new ArgumentException("The view has several layers.", nameof(view));
        }
        // The texture unit decodes RGB before it exchanges channels. The shader must be able to undo that step on RGB alone.
        var swizzle = view.Swizzle;
        if (Colors == ImageColors.DecodedAlpha && (swizzle.Red == TextureComponent.Alpha || swizzle.Green == TextureComponent.Alpha
            || swizzle.Blue == TextureComponent.Alpha || swizzle.Alpha is TextureComponent.Red or TextureComponent.Green or TextureComponent.Blue))
        {
            throw new ArgumentException("Use a view without sRGB to exchange alpha and color channels of encoded products.", nameof(view));
        }
    }

    /// <summary>Gets the texture.</summary>
    public Texture Texture { get; }

    /// <summary>Gets the view of the application, or null if the image has the whole texture.</summary>
    public TextureView? View => _view;

    private static Texture GetTexture(TextureView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Target;
    }
}
