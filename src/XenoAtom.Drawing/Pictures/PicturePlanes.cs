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
/// One child of a <see cref="PictureSpace"/> in recording order: either a single explicit <see cref="PictureCommandKind.Plane"/>
/// command or a contiguous range of non-plane commands forming an implicit flat plane at <c>z = 0</c> (stored as a range, never copied).
/// </summary>
internal readonly record struct PictureSpaceChild(
    int FirstCommand,
    int CommandCount,
    int FirstClip,
    int ClipCount,
    RectF64 Bounds,
    ClipReach ClipReach,
    PictureEffects Effects,
    bool IsExplicitPlane);

/// <summary>A recorded <see cref="PictureRecorder.Space()"/> backed by its <see cref="PictureLayer"/> and child descriptors.</summary>
internal readonly record struct PictureSpace(int LayerIndex, int FirstChild, int ChildCount);

/// <summary>
/// The planes and spaces of a picture, stored lazily on <see cref="PictureLayers"/> so 2D pictures allocate nothing for them.
/// </summary>
internal sealed class PicturePlanes
{
    public UnsafeList<PicturePlane> Planes = new();
    public UnsafeList<PictureSpace> Spaces = new();
    public UnsafeList<PictureSpaceChild> SpaceChildren = new();

    public int Count => Planes.Count;

    public int SpacesCount => Spaces.Count;

    public int Add(int layerIndex, in Matrix4x4F64 transform, in PlaneOptions options)
    {
        Planes.Add(new(layerIndex, transform, options));
        return Planes.Count - 1;
    }

    public int AddSpace(int layerIndex, ReadOnlySpan<PictureSpaceChild> children)
    {
        var firstChild = SpaceChildren.Count;
        PictureLayers.Append(ref SpaceChildren, children);
        Spaces.Add(new(layerIndex, firstChild, children.Length));
        return Spaces.Count - 1;
    }

    public void RemoveFrom(int planeCount, int spaceCount = 0)
    {
        if (planeCount < Planes.Count)
        {
            Planes.UnsafeSetCount(planeCount);
        }
        if (spaceCount < Spaces.Count)
        {
            SpaceChildren.UnsafeSetCount(Spaces[spaceCount].FirstChild);
            Spaces.UnsafeSetCount(spaceCount);
        }
    }

    /// <summary>Adds all planes and spaces of another picture after the ones that are here.</summary>
    /// <param name="other">The ones to add.</param>
    /// <param name="layers">How many layers were there before the ones of the other picture.</param>
    public void Append(PicturePlanes other, int layers)
    {
        var (planes, spaces, children) = (Planes.Count, Spaces.Count, SpaceChildren.Count);
        PictureLayers.Append(ref Planes, other.Planes.AsSpan());
        PictureLayers.Append(ref Spaces, other.Spaces.AsSpan());
        PictureLayers.Append(ref SpaceChildren, other.SpaceChildren.AsSpan()); // These count from their layer
        if (layers > 0)
        {
            foreach (ref var plane in Planes.AsSpan()[planes..])
            {
                plane = plane with { LayerIndex = plane.LayerIndex + layers };
            }
            foreach (ref var space in Spaces.AsSpan()[spaces..])
            {
                space = space with { LayerIndex = space.LayerIndex + layers, FirstChild = space.FirstChild + children };
            }
        }
    }

    public bool HasSameContent(PicturePlanes other)
        => Planes.AsSpan().SequenceEqual(other.Planes.AsSpan()) && Spaces.AsSpan().SequenceEqual(other.Spaces.AsSpan())
            && SpaceChildren.AsSpan().SequenceEqual(other.SpaceChildren.AsSpan());

    public PicturePlanes Copy() => new()
    {
        Planes = new(Planes.ToArray()),
        Spaces = new(Spaces.ToArray()),
        SpaceChildren = new(SpaceChildren.ToArray()),
    };
}
