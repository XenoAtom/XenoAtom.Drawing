// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// The shapes in PictureRecorder.SharpEdges. They become rectangles of whole pixels, or tiles whose pixels have all of their color or nothing.
internal sealed partial class CellFrame
{
    // Whether what comes next has sharp edges, also in layers. Text, shadows and pictures have none.
    private bool _isSharp;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddSharp(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (command.Kind > PictureCommandKind.PathCopy && !command.IsImage)
        {
            _isSharp = command.Kind is PictureCommandKind.Layer or PictureCommandKind.Plane or PictureCommandKind.Space;
            AddObject(content, command, transform, clip);
            _isSharp = true;
            return;
        }
        if (SharpEdges.TryGetRect(content, command, transform, out var rect))
        {
            if (!rect.IsEmpty)
            {
                AddRect(rect, content, command, transform, clip);
            }
            return;
        }
        if (IsFull)
        {
            AddLimitOf(content, command.WithTransform(0), transform, clip);
            return;
        }
        var pixels = SharpEdges.GetPixels(content, command, transform);
        if (IsVisible(pixels, clip))
        {
            var visible = Rect32.Intersect(Clips[clip].Pixels, pixels);
            if (command.Stroke != 0 && !content.GetStroke(command.Stroke).Dashes.IsEmpty)
            {
                visible = content.GetDashView(command, _clipMatrix, Rect32.Intersect(visible, _cut));
            }
            var index = _batch.AddSharp(content, command, transform, Rect32.Intersect(_view, visible), visible);
            AddItem(content, command, CellItemKind.Tiles, index, pixels, transform, clip);
        }
    }
}
