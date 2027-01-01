// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How long the GPU took for a frame of a <c>VulkanRenderer</c> or a <c>MetalRenderer</c>.</summary>
/// <param name="FrameNumber">The number of the frame, as in <see cref="RenderStatistics.FrameNumber"/>.</param>
/// <param name="Time">The time from the first command of the renderer to the end of its last one.</param>
public readonly record struct GpuFrameTime(long FrameNumber, TimeSpan Time);
