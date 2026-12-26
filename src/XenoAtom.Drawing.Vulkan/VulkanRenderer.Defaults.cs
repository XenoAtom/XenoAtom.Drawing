// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

// The calls without options
public sealed partial class VulkanRenderer
{
    /// <summary>Records the commands that draw a picture over what is in a framebuffer. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, Picture picture) => Render(commands, framebuffer, picture, default);

    /// <summary>Records the commands that draw what is in a recorder, over what is in a framebuffer. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder) => Render(commands, framebuffer, recorder, default);
}
