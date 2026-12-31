// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Metal.Graphics;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Metal;

/// <summary>A texture of the application as an image: a 3D view, a camera, a surface of the system, or a picture that was drawn into a texture.</summary>
/// <remarks>
/// <para>
/// <b>Pixels.</b> They are the ones that the texture has when the GPU executes the commands of <see cref="MetalRenderer"/>. So the application
/// can write to the texture for each frame, with commands that come before these, and draw the same <see cref="Picture"/> again. If it changes
/// less often, set <see cref="UsesExplicitInvalidation"/>, and call <see cref="Invalidate()"/> after each change. A <see cref="RedrawHistory"/> then
/// does not draw it again in between.
/// </para>
/// <para>
/// <b>Colors.</b> A format with sRGB is decoded, and all others have linear light. If a texture without sRGB has encoded numbers, give a view of it with
/// the format for sRGB, from <c>newTextureViewWithPixelFormat</c>. With <see cref="BitmapAlpha.PremultipliedEncoded"/>, this is not needed. Only floats have linear light then.
/// </para>
/// <para>
/// <b>Lifetime.</b> The image keeps the texture until it is collected or until <see cref="Dispose"/>. After that, a renderer takes the <see cref="Fallback"/>, but what was
/// recorded before can still be submitted.
/// </para>
/// <para>
/// A renderer that cannot read the texture, such as one without a GPU, takes the <see cref="Fallback"/>. Without one, it throws before it draws anything.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var view = new TextureImage(sceneTexture, BitmapAlpha.Opaque);
/// recorder.DrawImage(view, new RectF64(0, 0, 640, 360));
/// </code>
/// </example>
public sealed partial class TextureImage : IDisposable
{
    /// <summary>Creates an image with all levels of a texture, or of a view of a texture.</summary>
    /// <param name="texture">
    /// The texture: 2D, with one layer and one sample, <c>MTLTextureUsageShaderRead</c>, and a format with red, green and blue as normalized numbers or as floats with
    /// up to 16 bits.
    /// </param>
    /// <param name="alpha">
    /// What the alpha means: <see cref="BitmapAlpha.Opaque"/>, where the alpha of the texture can be anything and counts as 1, or
    /// <see cref="BitmapAlpha.PremultipliedLinear"/>, which <see cref="MetalRenderer"/> draws into a transparent texture whose format has sRGB or
    /// floats. Many other programs multiply the colors after they were encoded, such as Core Animation: this is
    /// <see cref="BitmapAlpha.PremultipliedEncoded"/>, which needs a bit more time.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="texture"/> is null.</exception>
    /// <exception cref="ArgumentException">A renderer cannot draw such a texture, or the alpha is <see cref="BitmapAlpha.Straight"/>.</exception>
    public TextureImage(MTLTextureProtocol texture, BitmapAlpha alpha) : this(ExternalTexture.Create(texture, nameof(texture)), null, alpha)
    {
        var swizzle = texture.Swizzle();
        CheckSwizzle(IsColor(swizzle.red) && IsColor(swizzle.green) && IsColor(swizzle.blue) && !GivesColor(swizzle.alpha), nameof(texture));

        static bool IsColor(MTLTextureSwizzle channel) => channel != MTLTextureSwizzle.MTLTextureSwizzleAlpha;
        static bool GivesColor(MTLTextureSwizzle channel) => channel is MTLTextureSwizzle.MTLTextureSwizzleRed or MTLTextureSwizzle.MTLTextureSwizzleGreen or MTLTextureSwizzle.MTLTextureSwizzleBlue;
    }

    /// <summary>Creates an image with a texture of a renderer.</summary>
    internal TextureImage(Texture texture, BitmapAlpha alpha) : this(texture, null, alpha)
    {
        if (texture.ArrayLayers != 1)
        {
            throw new ArgumentException("The texture has several layers. Give a view of one of them.", nameof(texture));
        }
    }

    /// <summary>Creates an image with a part of a texture, or with another format, for tests.</summary>
    internal TextureImage(TextureView view, BitmapAlpha alpha) : this(GetTexture(view), view, alpha)
    {
        if (view.ArrayLayers != 1)
        {
            throw new ArgumentException("The view has several layers.", nameof(view));
        }
        var swizzle = view.Swizzle;
        CheckSwizzle(swizzle.Red != TextureComponent.Alpha && swizzle.Green != TextureComponent.Alpha && swizzle.Blue != TextureComponent.Alpha
            && swizzle.Alpha is not (TextureComponent.Red or TextureComponent.Green or TextureComponent.Blue), nameof(view));
    }

    /// <summary>Gets the texture of Metal. It belongs to the image: retain it to use it for longer.</summary>
    /// <exception cref="ObjectDisposedException">The image is disposed.</exception>
    public MTLTextureProtocol NativeTexture
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            return Texture.Native;
        }
    }

    /// <summary>Lets go of the texture now, and not when the image is collected. This is only useful for large textures that change often.</summary>
    public void Dispose()
    {
        if (Texture.IsExternal)
        {
            Texture.Dispose();
        }
    }

    /// <summary>Gets the texture.</summary>
    internal Texture Texture { get; }

    /// <summary>Gets the view of a test, or null if the image has the whole texture.</summary>
    internal TextureView? View => _view;

    // The texture unit decodes RGB before it exchanges channels. The shader must be able to undo that step on RGB alone.
    private void CheckSwizzle(bool keepsAlphaApart, string name)
    {
        if (Colors == ImageColors.DecodedAlpha && !keepsAlphaApart)
        {
            throw new ArgumentException("Use a view without sRGB to exchange alpha and color channels of encoded products.", name);
        }
    }

    private static Texture GetTexture(TextureView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Target;
    }
}
