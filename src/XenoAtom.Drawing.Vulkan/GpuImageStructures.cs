// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>An area of a level of an image that a compute shader writes. The shaders have the same structure.</summary>
/// <remarks>All pairs have x in the lower 16 bits, and y in the upper ones.</remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuImageJob
{
    /// <summary>The first pixel to write, in the level of the image.</summary>
    public uint Area;

    /// <summary>The end of the pixels to write.</summary>
    public uint AreaEnd;

    /// <summary>Where the level of the image begins in the texture.</summary>
    public uint Place;

    /// <summary>Where the larger level begins in its texture.</summary>
    public uint SourcePlace;

    /// <summary>The size of the larger level.</summary>
    public uint SourceSize;

    /// <summary>Where the pixels begin in the buffer, in numbers with 32 bits.</summary>
    public uint First;

    /// <summary>The distance between two rows there.</summary>
    public uint Stride;

    /// <summary>The <see cref="BitmapFormat"/> of the pixels, and their <see cref="BitmapAlpha"/> in the upper 16 bits.</summary>
    public uint Kind;

    /// <summary>Puts two numbers together.</summary>
    public static uint Pack(int x, int y) => (uint)x | (uint)y << 16;
}

/// <summary>A block of 16 × 16 pixels of a <see cref="GpuImageJob"/>.</summary>
/// <param name="job">The index of the job.</param>
/// <param name="place">The place of the block, in blocks from the start of the area.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GpuImageBlock(uint job, uint place)
{
    public readonly uint Job = job;
    public readonly uint Place = place;
}
