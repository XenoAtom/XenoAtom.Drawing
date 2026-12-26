// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The images of all glyphs of a run, for the matrix with which it was last drawn. A text that did not change is only copied.</summary>
internal sealed class RunImages
{
    private GpuInstance[] _instances = [];

    /// <summary>From the space of a glyph to pixels, without a translation.</summary>
    public Matrix3x2F64 Matrix;

    /// <summary>What the frame wanted for its texts.</summary>
    public GlyphLook TextLook;

    /// <summary>What the command wanted. Both, the matrix and the run give the <see cref="Look"/>, and the places to which the images were moved.</summary>
    public GlyphOptions Options;

    /// <summary>What else makes the images.</summary>
    public GlyphLook Look;

    /// <summary>The place of the run within a pixel.</summary>
    public PointF64 Fraction;

    /// <summary>The <see cref="TileCache.Generation"/> of the images.</summary>
    public int Generation;

    /// <summary>The pixels of all images, from the whole pixel in which the run has its origin.</summary>
    public Rect32 Bounds;

    /// <summary>Whether <see cref="Instances"/> has all glyphs. Otherwise, one of them has no image.</summary>
    public bool IsComplete;

    /// <summary>The number of glyphs that can be seen.</summary>
    public int Count;

    /// <summary>The images. Their places start at the upper left corner of <see cref="Bounds"/>, and their draw is 0.</summary>
    public ReadOnlySpan<GpuInstance> Instances => _instances.AsSpan(0, Count);

    /// <summary>Gets a place for all glyphs of the run.</summary>
    public Span<GpuInstance> GetPlace(int count)
    {
        if (_instances.Length < count)
        {
            _instances = new GpuInstance[count];
        }
        return _instances;
    }
}
