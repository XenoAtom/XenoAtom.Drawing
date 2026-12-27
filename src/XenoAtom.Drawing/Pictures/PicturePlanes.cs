// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A plane recorded in a picture: its inner layer, its 4×4 matrix, and its options.</summary>
/// <param name="LayerIndex">The index of the plane's content in <see cref="PictureLayers.Layers"/>.</param>
/// <param name="Transform">The 4×4 matrix from plane coordinates to picture coordinates.</param>
/// <param name="Options">How the plane is drawn.</param>
internal readonly record struct PicturePlane(int LayerIndex, Matrix4x4F64 Transform, PlaneOptions Options);

/// <summary>
/// The planes of a picture, stored lazily on <see cref="PictureLayers"/> so pictures without planes allocate nothing for them.
/// </summary>
internal sealed class PicturePlanes
{
    public UnsafeList<PicturePlane> Planes = new();

    public int Count => Planes.Count;

    public int Add(int layerIndex, in Matrix4x4F64 transform, in PlaneOptions options)
    {
        Planes.Add(new(layerIndex, transform, options));
        return Planes.Count - 1;
    }

    public void RemoveFrom(int count)
    {
        if (count < Planes.Count)
        {
            Planes.UnsafeSetCount(count);
        }
    }

    public void Append(PicturePlanes other, int layerOffset)
    {
        var source = other.Planes.AsSpan();
        var start = Planes.Count;
        Planes.UnsafeSetCount(start + source.Length);
        var destination = Planes.AsSpan()[start..];
        if (layerOffset == 0)
        {
            source.CopyTo(destination);
            return;
        }
        for (var i = 0; i < source.Length; i++)
        {
            destination[i] = source[i] with { LayerIndex = source[i].LayerIndex + layerOffset };
        }
    }

    public PicturePlanes Copy() => new() { Planes = new(Planes.ToArray()) };
}
