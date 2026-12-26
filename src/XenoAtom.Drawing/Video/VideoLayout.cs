// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Codecs;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Which samples in the planes of a video belong to its picture.</summary>
internal readonly struct VideoLayout
{
    /// <summary>Creates a layout, or throws the exceptions of the constructors of <see cref="VideoConverter"/>.</summary>
    /// <param name="planeSize">The size of the brightness.</param>
    /// <param name="visibleArea">The part of it that is the picture.</param>
    /// <param name="format">What the numbers in the planes mean.</param>
    public VideoLayout(Size32 planeSize, Rect32 visibleArea, in VideoFormat format)
    {
        CheckSize(planeSize, nameof(planeSize));
        if (!new Rect32(Point32.Zero, planeSize).Contains(visibleArea))
        {
            throw new ArgumentOutOfRangeException(nameof(visibleArea), visibleArea, $"The visible area is empty, or not inside of the planes with {planeSize.Width} × {planeSize.Height} pixels.");
        }
        format.Validate(nameof(format));
        (PlaneSize, VisibleArea, Format) = (planeSize, visibleArea, format);
        ChromaPlaneSize = format.GetChromaSize(planeSize);
        ChromaArea = new(HasHalfWidth ? visibleArea.Left / 2 : visibleArea.Left, HasHalfHeight ? visibleArea.Top / 2 : visibleArea.Top,
            HasHalfWidth ? (visibleArea.Right - 1) / 2 + 1 : visibleArea.Right, HasHalfHeight ? (visibleArea.Bottom - 1) / 2 + 1 : visibleArea.Bottom);
    }

    /// <summary>Gets the size of the brightness, and of an alpha.</summary>
    public Size32 PlaneSize { get; }

    /// <summary>Gets the part of the brightness that is the picture.</summary>
    public Rect32 VisibleArea { get; }

    /// <summary>Gets what the numbers in the planes mean.</summary>
    public VideoFormat Format { get; }

    /// <summary>Gets the size of the planes with the color differences.</summary>
    public Size32 ChromaPlaneSize { get; }

    /// <summary>Gets the samples of the color differences that belong to visible pixels.</summary>
    public Rect32 ChromaArea { get; }

    /// <summary>Gets whether two pixels beside each other share a color difference.</summary>
    public bool HasHalfWidth => Format.Subsampling != ChromaSubsampling.Chroma444;

    /// <summary>Gets whether two rows share their color differences.</summary>
    public bool HasHalfHeight => Format.Subsampling == ChromaSubsampling.Chroma420;

    /// <summary>Throws if a bitmap cannot have this size.</summary>
    public static Size32 CheckSize(Size32 size, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, RowWriter.MaxWidth, name);
        return size;
    }

    /// <summary>Throws if a plane has too few bytes, or a stride is too short.</summary>
    public void Check(in VideoPlanes planes)
    {
        var length = PlaneSize.Width * Format.BytesPerSample;
        BitmapMemory.CheckSource(planes.Y, planes.StrideY, PlaneSize, length, nameof(planes), nameof(planes));
        if (!planes.Alpha.IsEmpty)
        {
            BitmapMemory.CheckSource(planes.Alpha, planes.StrideAlpha, PlaneSize, length, nameof(planes), nameof(planes));
        }
        var chromaLength = ChromaPlaneSize.Width * Format.BytesPerSample * (planes.HasPairs ? 2 : 1);
        BitmapMemory.CheckSource(planes.U, planes.StrideU, ChromaPlaneSize, chromaLength, nameof(planes), nameof(planes));
        if (!planes.HasPairs)
        {
            BitmapMemory.CheckSource(planes.V, planes.StrideV, ChromaPlaneSize, chromaLength, nameof(planes), nameof(planes));
        }
    }

    /// <summary>Gets how much the sample on the other side of a pixel counts, in each direction. With the sample of the pixel, the sum is 4, or 1 if no pixels share a sample.</summary>
    /// <param name="isOdd">Whether the pixel is the second one of its sample.</param>
    /// <remarks>
    /// A pixel is at the sample, in the middle to the next one, or a quarter beside it. See <see cref="ChromaPosition"/>.
    /// </remarks>
    public (int X, int Y) GetFarWeights(bool isOdd)
    {
        var atSample = isOdd ? 2 : 0;
        return (!HasHalfWidth ? 0 : Format.ChromaPosition == ChromaPosition.Center ? 1 : atSample, !HasHalfHeight ? 0 : Format.ChromaPosition != ChromaPosition.TopLeft ? 1 : atSample);
    }
}
