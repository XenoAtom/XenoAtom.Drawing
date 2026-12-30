// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

// The blend modes. What is mixed with another mode than SourceOver is a use of the plan: some draws that the renderer draws with another pipeline.
internal sealed partial class FrameBuilder
{
    // What was drawn at each level, to find out whether a mode has to wait for it.
    private readonly DrawnCells?[] _drawnCells = new DrawnCells?[LayerPlan.MaxDepth + 1];
    private UnsafeList<DrawRange> _newDraws = new();

    // Where the next draw begins in both lists, because the plan asks for the pixels of one draw after the other.
    private (int Draw, int Instance, int Solid) _nextPixels;

    /// <summary>Gets or sets whether the GPU can blend with two colors of a shader.</summary>
    public bool HasSecondColor { get; set; } = true;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddBlendedLayer(in PictureContent content, in PictureLayer layer, float opacity, in Matrix3x2F64 transform, int clip)
    {
        var (mode, area) = (layer.Style.BlendMode, _clips[clip].Pixels);
        var pixels = GetPixelsOfLayer(layer.GetContentInPixels(transform), content.Effects, clip);
        if (pixels.IsEmpty)
        {
            if (mode.ReachesOut())
            {
                AddTransparent(mode, area, clip);
            }
        }
        else if (content.Commands is [var command] && CanBlendDirectly(content, command, mode, transform, area))
        {
            command = command.MultiplyOpacity(opacity);
            AddBlendedShape(content with { Commands = new(in command) }, mode, Rect32.Intersect(pixels.Inflate(1), area), transform, clip);
        }
        else
        {
            var use = new LayerUse { Opacity = opacity, IsSeamless = layer.Style.IsSeamless, Mode = mode, Group = Layers.AddGroup(), Pixels = pixels, Area = mode.ReachesOut() ? area : pixels };
            AddLayerWithPage(content, use, transform, clip);
        }
    }

    // Whether the shape can be mixed without a page: less coverage or opacity must be the same as less of the change that the mode makes. This is
    // so for all modes, but some of them also change the pixels around the shape.
    private bool CanBlendDirectly(in PictureContent content, in PictureCommand command, BlendMode mode, in Matrix3x2F64 transform, Rect32 area)
    {
        if (!command.CanHaveOpacityOfLayer || PictureClip.CanHide(command.Clip, content.Clips))
        {
            return false;
        }
        if (!mode.ReachesOut())
        {
            return true;
        }
        if (command.Kind is not (PictureCommandKind.Rect or PictureCommandKind.Image) || command.Stroke != 0)
        {
            return false;
        }
        if (command.HasSource && FrameSlots.GetImage(content, command) is { IsLive: true } image && HasHoles(image))
        {
            return false; // It draws nothing, or only a part of its rectangle
        }
        var matrix = content.GetTransform(command.Transform) * transform;
        return matrix.IsAxisAligned && matrix.TransformBounds(content.GetRect(command.Shape)).Contains(new RectF64(area.Left, area.Top, area.Right, area.Bottom));
    }

    private void AddBlendedShape(in PictureContent content, BlendMode mode, Rect32 pixels, in Matrix3x2F64 transform, int clip)
    {
        if (!TryBeginBlending(mode, pixels, Layers.Level))
        {
            return;
        }
        var (firstDraw, hasDepth, isSeamless, target) = (Draws.Count, _hasDepth, _isSeamless, Paints.Target);
        (_hasDepth, _isSeamless, _isBlended, Paints.Target) = (false, false, true, GetPaintTarget(mode));
        Add(content, transform, clip);
        (_hasDepth, _isSeamless, _isBlended, Paints.Target) = (hasDepth, isSeamless, false, target);
        EndBlending(mode, pixels, Layers.AddGroup(), firstDraw);
    }

    // Mixes nothing with some pixels, which removes something from them.
    private void AddTransparent(BlendMode mode, Rect32 pixels, int clip)
    {
        if (TryBeginBlending(mode, pixels, Layers.Level))
        {
            var firstDraw = Draws.Count;
            AddSolid(new(0, 0, pixels.Width, pixels.Height), pixels.TopLeft, AddDraw(Vector4.Zero, pixels.TopLeft, clip), isOpaque: false, clip);
            EndBlending(mode, pixels, Layers.AddGroup(), firstDraw);
        }
    }

    // The same for the pixels of an area that are not in a rectangle of it.
    private void AddTransparentAround(Rect32 inner, Rect32 area, int clip)
    {
        if (inner == area)
        {
            return;
        }
        if (!TryReserveDraws(clip))
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }
        AddAround(inner, area, AddDraw(Vector4.Zero, area.TopLeft, clip), clip);
    }

    // The pixels of an area that are not in a rectangle of it. The area begins at the origin of the draw.
    private void AddAround(Rect32 inner, Rect32 area, int draw, int clip)
    {
        var (origin, width, height) = (area.TopLeft, area.Width, area.Height);
        inner = inner.Offset(new(-origin.X, -origin.Y));
        AddPart(new(0, 0, width, inner.Top));
        AddPart(new(0, inner.Top, inner.Left, inner.Bottom));
        AddPart(new(inner.Right, inner.Top, width, inner.Bottom));
        AddPart(new(0, inner.Bottom, width, height));

        void AddPart(Rect32 part)
        {
            if (!part.IsEmpty)
            {
                AddSolid(part, origin, draw, isOpaque: false, clip);
            }
        }
    }

    /// <summary>Prepares a level for draws with another mode: they can need what is below them, and they are not seamless.</summary>
    /// <returns>Whether the frame can have them, and draws one of the pixels.</returns>
    private bool TryBeginBlending(BlendMode mode, Rect32 pixels, int level)
    {
        pixels = Rect32.Intersect(pixels, _cut);
        return !pixels.IsEmpty
            && (Layers.IsSeamless(level) || (BlendUse.GetWay(mode, HasSecondColor) == BlendWay.Copy && IsDrawn(pixels, level)) ? Layers.TryInterrupt(level, Draws.Count) : true);
    }

    private void EndBlending(BlendMode mode, Rect32 pixels, int group, int firstDraw)
    {
        if (Draws.Count > firstDraw)
        {
            Layers.AddUse(new()
            {
                Mode = mode, Way = BlendUse.GetWay(mode, HasSecondColor), FirstDraw = firstDraw, EndDraw = Draws.Count, Pixels = Rect32.Intersect(pixels, _cut), Group = group,
            });
        }
        if (_isSeamless)
        {
            Layers.ContinueSeamless(Draws.Count);
        }
    }

    // The last draws have an effect, so they need the shader that can draw everything. The ones of the blend modes can do so too.
    private void AddEffect(Rect32 pixels, int group, int firstDraw)
    {
        if (!_isBlended)
        {
            Layers.AddUse(new() { Mode = BlendMode.SourceOver, Way = BlendWay.Effect, FirstDraw = firstDraw, EndDraw = Draws.Count, Pixels = pixels, Group = group });
        }
    }

    // A pattern against bands is for the last target, and must not go through a formula.
    private GpuPaintTarget GetPaintTarget(BlendMode mode)
        => mode != BlendMode.SourceOver && BlendUse.GetWay(mode, HasSecondColor) == BlendWay.Copy ? Paints.Target & ~GpuPaintTarget.Dithered : Paints.Target;

    // Whether something was drawn over some pixels of a level, or near them, since its segment has begun.
    private bool IsDrawn(Rect32 pixels, int level)
    {
        var cells = _drawnCells[level] ??= new();
        _newDraws.Clear();
        Layers.GetNewDraws(level, cells, Draws.Count, ref _newDraws);
        foreach (var range in _newDraws.AsSpan())
        {
            AddInstances(Instances.AsSpan());
            AddInstances(Solids.AsSpan());

            // Of the tiles that are not ready, only the size is known.
            var waiting = _waiting.AsSpan();
            for (var i = FindWaiting(range.First); i < waiting.Length && waiting[i].Draw < range.End; i++)
            {
                cells.Add(Rect32.Intersect(_cache[waiting[i].Index].Region.Offset(waiting[i].Place), _clips[waiting[i].Clip].Pixels));
            }

            void AddInstances(ReadOnlySpan<GpuInstance> instances)
            {
                foreach (ref readonly var instance in instances[ImageBatches.Find(range.First, instances)..ImageBatches.Find(range.End, instances)])
                {
                    cells.Add(GetPixels(instance));
                }
            }
        }
        return cells.Contains(pixels);
    }

    // The ones that it changes, in the page or the target where it goes.
    private Rect32 GetPixels(in GpuInstance instance)
    {
        ref readonly var draw = ref Draws[instance.DrawIndex];
        return instance.Bounds.Offset(new Size32(draw.X, draw.Y));
    }

    /// <inheritdoc />
    int IDrawnPixels.GetPixels(int draw, ref UnsafeList<Rect32> pixels)
    {
        SortSolids();

        // The instances of the two draws in a clip with tiles are mixed. And glyphs, or the inside and the edges of a large shape, have one paint for several
        // draws. Only the first of these binds its texture for the pass.
        ref readonly var first = ref Draws[draw];
        var end = draw + (HasTiles((int)first.Clip) ? 2 : 1);
        if (first.Color.W < 0)
        {
            while (end < Draws.Count && Draws[end].Color is { W: < 0 } color && color.X == first.Color.X)
            {
                end++;
            }
        }
        if (_nextPixels.Draw != draw)
        {
            _nextPixels = (draw, ImageBatches.Find(draw, Instances.AsSpan()), ImageBatches.Find(draw, Solids.AsSpan()));
        }
        _nextPixels = (end, AddInstances(Instances.AsSpan(), _nextPixels.Instance, ref pixels), AddInstances(Solids.AsSpan(), _nextPixels.Solid, ref pixels));
        return end;

        int AddInstances(ReadOnlySpan<GpuInstance> instances, int index, ref UnsafeList<Rect32> pixels)
        {
            for (; index < instances.Length && instances[index].DrawIndex < end; index++)
            {
                pixels.Add(GetPixels(instances[index]));
            }
            return index;
        }
    }

    private int FindWaiting(int draw)
    {
        var (first, end) = (0, _waiting.Count);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            if (_waiting[middle].Draw < draw)
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }
        return first;
    }

    // How a layer is drawn when it is finished.
    private struct LayerUse
    {
        public float Opacity;
        public bool IsSeamless;
        public BlendMode Mode;

        /// <summary>What its uses have in common.</summary>
        public int Group;

        /// <summary>How it is mixed with what is around it. Only a layer with steps needs it: these can mix in another way.</summary>
        public ColorMixing Mixing;

        /// <summary>The pixels of the layer.</summary>
        public Rect32 Pixels;

        /// <summary>The pixels that it changes: more than its own for some modes.</summary>
        public Rect32 Area;
    }
}
