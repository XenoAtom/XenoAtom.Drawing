// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// The shapes in PictureRecorder.SharpEdges. They become rectangles of whole pixels, or tiles whose pixels have all of their color or nothing, which the
// shaders of all other tiles read. The renderer without a GPU has the same rules.
internal sealed partial class FrameBuilder
{
    // Whether what comes next has sharp edges, also in layers. Text, shadows and pictures have none.
    private bool _isSharp;

    private void AddSharp(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (command.Kind <= PictureCommandKind.PathCopy)
        {
            AddSharpShape(content, command, transform, clip);
            return;
        }
        _isSharp = command.IsImage || command.Kind is PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space;
        AddObject(content, command, transform, clip);
        _isSharp = true;
    }

    [SkipLocalsInit]
    private void AddSharpShape(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var matrix = GetExactMatrixInTarget(transform);
        if (SharpEdges.TryGetRect(content, command, matrix, out var rect))
        {
            AddRect(rect.Offset(_way), content, command, transform, clip); // Nothing if it is empty
            return;
        }
        var visible = _clips[clip].Pixels.Offset(-_way);
        if (command.Stroke != 0 && !content.GetStroke(command.Stroke).Dashes.IsEmpty)
        {
            visible = content.GetDashView(command, GetExactMatrixInTarget(_clipMatrix), visible);
        }
        var placement = new TilePlacement(SharpEdges.GetPixels(content, command, matrix), matrix, visible, _way);
        if (!placement.Visible.IsEmpty)
        {
            AddTiles(_cache.GetSharpTiles(content, command, placement, isClip: false), placement, content, command, transform, clip);
        }
    }

    // Finds the tiles of a clip that has none for itself in the cache.
    private int GetSharpClip(in PictureContent content, in PictureClip clip, in TilePlacement placement) => clip.ShapeKind == PictureCommandKind.Paths
        ? _cache.GetClipTiles(content, clip, placement, isSharp: true)
        : _cache.GetSharpTiles(content, new PictureCommand(clip.ShapeKind, clip.FillRule, clip.Shape, 0, 0, 0, default(Color)), placement, isClip: true);
}
