// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public sealed partial class PictureRecorder
{
    /// <summary>Changes what was drawn until now in a rectangle with round corners, as if there was a glass over it.</summary>
    /// <param name="area">The rectangle and its corners.</param>
    /// <param name="backdrop">What changes.</param>
    public void DrawBackdrop(in RoundedRectF64 area, in Backdrop backdrop) => DrawBackdrop(area, backdrop, Matrix3x2F64.Identity);

    /// <summary>Changes what was drawn until now in a rectangle with round corners, as if there was a glass over it.</summary>
    /// <remarks>
    /// <para>
    /// It sees what this picture has drawn, or the layer around it. With <see cref="RenderOptions.ContinuesTarget"/> and no layer around it,
    /// it also sees the old target pixels. A blur sees the colors beside the rectangle too. At the edge of the target, or where a clip cuts the layer around it, it repeats the last pixels, because nothing is behind them.
    /// </para>
    /// <para>For another shape than a rectangle, put it in a clip.</para>
    /// </remarks>
    /// <param name="area">The rectangle and its corners. In an empty one, nothing changes. A circle is a square whose radius is half of its width.</param>
    /// <param name="backdrop">What changes.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture. It also changes the blur.</param>
    public void DrawBackdrop(in RoundedRectF64 area, in Backdrop backdrop, in Matrix3x2F64 transform)
    {
        if (area.IsEmpty || !double.IsFinite(backdrop.Blur) || backdrop.ColorMatrix is { IsFinite: false })
        {
            return;
        }
        var (deviation, matrix) = (Math.Max(backdrop.Blur, 0) * 0.5, AddColorMatrix(backdrop.ColorMatrix));
        if (deviation == 0 && matrix == 0)
        {
            return;
        }
        using (Clip(area, transform))
        {
            var bounds = transform.TransformBounds(area.Rect);
            if (backdrop.ColorMatrix is { FillsEmpty: true })
            {
                AddTransparent(bounds);
            }
            if (TryAddBounds(bounds))
            {
                var index = AddNumbers(area.Rect);
                AddNumbers([deviation, matrix, deviation > 0 && backdrop.BlurQuality is { } quality ? (double)(quality.Normalize() + 1) : 0]);
                Add(PictureCommandKind.Backdrop, index, 0, default(Color), transform);
                _effects |= PictureEffects.Blends | PictureEffects.HasModes | PictureEffects.HasBackdrop | (deviation > 0 ? PictureEffects.HasSlowChanges | PictureEffects.HasBlurredBackdrop : PictureEffects.None);
            }
        }
    }

    // The first command of a new layer.
    private void AddBackdropOfLayer(in RoundedRectF64 area, in PictureLayerFilter filter)
    {
        using (Clip(area))
        {
            if (TryAddBounds(area.Rect))
            {
                var index = AddNumbers(area.Rect);
                AddNumbers([0, filter.Matrix, 0]);
                Add(PictureCommandKind.BackdropOfLayer, index, 0, default(Color), Matrix3x2F64.Identity);
                GetNumbersOfGraph(filter, out var graph);
                _effects |= (graph.Blurs ? PictureEffects.HasSlowChanges : PictureEffects.None) | (graph.EffectsOfPictures & (PictureEffects.HasPlanes | PictureEffects.HasLimits));
            }
        }
    }

    // What a layer does with the pixels below it because of its backdrop. If its own filter reads what is beside a pixel, it reads the backdrop there too. And a
    // picture that a step draws can have such a backdrop in it.
    private PictureEffects GetEffectsOfBackdrop(in PictureCommand backdrop, in PictureLayerFilter filter)
    {
        GetNumbersOfGraph(new(0, (int)_numbers[backdrop.Shape + 5], null), out var graph);
        return PictureEffects.Blends | PictureEffects.HasBackdrop | (graph.EffectsOfPictures & PictureEffects.HasBlurredBackdrop) | (graph.ReadsNeighbors || filter.Deviation > 0 || filter.HasGraph ? PictureEffects.HasBlurredBackdrop : PictureEffects.None);
    }
}
