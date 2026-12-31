// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

public sealed partial class VideoImage
{
    /// <summary>Shows a frame whose planes are textures of the application. Nothing is copied.</summary>
    /// <remarks>
    /// The contract is that of a <see cref="TextureImage"/>: the pixels count when the GPU executes the commands of the renderer, the textures belong to the application, and
    /// after one of them is disposed, a renderer takes the <see cref="Fallback"/>. So a decoder can use a texture again when the frames with it are over on the GPU, and after
    /// the next call of this method.
    /// </remarks>
    /// <param name="textures">The textures.</param>
    /// <exception cref="ArgumentException">
    /// A texture is missing, has another format or usage, is too small, belongs to another device than the first one, or an alpha texture is given when
    /// <see cref="HasAlpha"/> is <c>false</c>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">A texture is disposed.</exception>
    public void SetTextures(in VideoTextures textures) => ShowTextures(textures);
}
