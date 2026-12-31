// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Gpu;

// The calls without options
internal sealed partial class GpuRenderer
{
    /// <summary>See the member with this name of the public renderer.</summary>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, Picture picture) => Render(commands, framebuffer, picture, default);

    /// <summary>See the member with this name of the public renderer.</summary>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder) => Render(commands, framebuffer, recorder, default);
}
