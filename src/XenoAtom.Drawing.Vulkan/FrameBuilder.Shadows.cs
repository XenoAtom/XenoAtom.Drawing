// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// Shadows. Each one is a paint on a rectangle of whole pixels, so everything else sees it as a gradient.
internal sealed partial class FrameBuilder
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddShadow(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var (source, deviation) = content.GetShadow(command.Shape);
        ref readonly var state = ref _clips.UnsafeGetRefAt(clip);
        Unsafe.SkipInit(out ShadowFormula shadow);
        if (!shadow.TryInitialize(source, deviation, content.GetRect(command.Shape), transform, state.Rect, state.Pixels, GetMatrixOfPaint(transform), _wayOfPaints))
        {
            return;
        }
        var color = GetValues(command.Color);
        var paint = Paints.AddShadow(shadow.IsInner ? GpuPaintKind.InnerShadow : GpuPaintKind.Shadow, shadow.ToPaint, shadow.HalfSize, shadow.RadiusX, shadow.RadiusY, color);
        if (Paints.IsFull)
        {
            _commandsLeft = 0; // Finish this one
        }
        if (paint < 0)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }

        var firstDraw = Draws.Count;
        var (pixels, inner) = (shadow.Pixels, shadow.Inner);
        var draw = AddDraw(new(paint, _wayOfPaints.Width, _wayOfPaints.Height, -1), pixels.TopLeft, clip);
        if (inner.Width < MinInnerSize || inner.Height < MinInnerSize)
        {
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, draw, isOpaque: false, clip);
            AddShadowUse(pixels, draw, firstDraw, clip);
            return;
        }

        // Only the edge changes from pixel to pixel. The middle is one color, or nothing.
        AddAround(inner, pixels, draw, clip);
        AddShadowUse(pixels, draw, firstDraw, clip);
        if (!shadow.IsInner)
        {
            var isOpaque = false;
            if (TryReserveDraws(clip))
            {
                (draw, isOpaque) = (AddDraw(color, pixels.TopLeft, clip), content.IsOpaque(command));
            }
            AddSolid(inner.Offset(new(-pixels.Left, -pixels.Top)), pixels.TopLeft, draw, isOpaque, clip);
        }
    }

    private void AddShadowUse(Rect32 pixels, int draw, int firstDraw, int clip)
    {
        if (CanBeShadowArea(pixels, draw, clip))
        {
            Layers.AddUse(new() { Mode = BlendMode.SourceOver, Way = BlendWay.Area, FirstDraw = firstDraw, EndDraw = Draws.Count, Pixels = pixels, Group = Layers.AddGroup() });
            return;
        }
        AddEffect(pixels, Layers.AddGroup(), firstDraw);
    }

    private const int DefaultMinShadowAreaPixels = 64 * 64;

    private bool CanBeShadowArea(Rect32 pixels, int draw, int clip)
    {
        if (!(Draws[draw].Color.W < 0) || _isSeamless || _isBlended || HasTiles(clip))
        {
            return false;
        }
        ref readonly var state = ref _clips.UnsafeGetRefAt(clip);
        var visible = Rect32.Intersect(pixels, state.Pixels);
        var minPixels = MinAreaPixels == DefaultMinAreaPixels ? DefaultMinShadowAreaPixels : MinAreaPixels;
        return (long)visible.Width * visible.Height >= minPixels && state.Solid.Contains(visible) && visible.IntersectsWith(state.Drawn);
    }
}
