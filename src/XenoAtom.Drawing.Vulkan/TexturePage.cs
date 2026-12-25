// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A texture that the shaders with images read: one with images, or one with layers.</summary>
internal abstract class TexturePage
{
    /// <summary>The last batch of <see cref="ImageBatches"/> that has the texture, and its place there.</summary>
    public long Batch;
    public int Slot;

    /// <summary>Gets what the shaders read, when it is on the GPU.</summary>
    public abstract BindableResource Resource { get; }
}
