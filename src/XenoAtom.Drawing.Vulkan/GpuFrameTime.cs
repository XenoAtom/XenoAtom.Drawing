// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>How long the GPU took for a frame of a <see cref="VulkanRenderer"/>.</summary>
/// <param name="FrameNumber">The <see cref="VulkanRenderer.FrameNumber"/> of the frame.</param>
/// <param name="Time">The time from the first command of the renderer to the end of its last one.</param>
public readonly record struct GpuFrameTime(long FrameNumber, TimeSpan Time);
