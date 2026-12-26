// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// Shadows. Each one is a paint on a rectangle of whole pixels.
internal sealed partial class CellFrame
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddShadow(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (source, deviation) = content.GetShadow(command.Shape);
        ref readonly var state = ref Clips.UnsafeGetRefAt(clip);
        var shadow = new ShadowFormula();
        var hasPlace = !IsFull;
        if ((!hasPlace && !IsFirstWithoutPlace)
            || !shadow.TryInitialize(source, deviation, content.GetRect(command.Shape), transform, state.Rect, state.Pixels, transform, default) || !shadow.Pixels.IntersectsWith(_view))
        {
            return;
        }
        if (!hasPlace)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }
        var color = GetValues(command.Color);
        var paint = _paints.AddShadow(shadow.IsInner ? GpuPaintKind.InnerShadow : GpuPaintKind.Shadow, shadow.ToPaint, shadow.HalfSize, shadow.RadiusX, shadow.RadiusY, color);
        if (paint < 0)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }

        // Only the edge changes from pixel to pixel. The middle is one color, or nothing. In whole cells, both do not meet in any.
        var edge = new CellItem { Kind = CellItemKind.Rect, Color = new(0, 0, 0, 1), Paint = paint + 1 };
        var (pixels, inner) = (shadow.Pixels, shadow.Inner);
        inner = new((inner.Left + TileSize - 1) & -TileSize, (inner.Top + TileSize - 1) & -TileSize, inner.Right & -TileSize, inner.Bottom & -TileSize);
        if (inner.Left >= inner.Right || inner.Top >= inner.Bottom)
        {
            AddPixels(edge, pixels, clip);
            return;
        }
        AddPixels(edge, new(pixels.Left, pixels.Top, pixels.Right, inner.Top), clip);
        AddPixels(edge, new(pixels.Left, inner.Top, inner.Left, inner.Bottom), clip);
        AddPixels(edge, new(inner.Right, inner.Top, pixels.Right, inner.Bottom), clip);
        AddPixels(edge, new(pixels.Left, inner.Bottom, pixels.Right, pixels.Bottom), clip);
        if (!shadow.IsInner)
        {
            AddPixels(new() { Kind = CellItemKind.Rect, Color = color, IsOpaque = content.IsOpaque(command) }, inner, clip);
        }
    }

    private void AddPixels(CellItem item, Rect32 pixels, int clip)
    {
        if (pixels.IntersectsWith(_view))
        {
            AddWholePixels(item, pixels, pixels, default, clip);
        }
    }
}
