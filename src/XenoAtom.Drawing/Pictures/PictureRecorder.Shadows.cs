// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public sealed partial class PictureRecorder
{
    // How far a shadow can be seen from its shape, in standard deviations of its blur.
    private const double ReachOfShadow = 3;

    /// <summary>Draws the shadow of a rectangle with round corners, but not the rectangle.</summary>
    /// <param name="shape">The rectangle and its corners.</param>
    /// <param name="shadow">What the shadow looks like.</param>
    public void DrawShadow(in RoundedRectF64 shape, in Shadow shadow) => DrawShadow(shape, shadow, Matrix3x2F64.Identity);

    /// <summary>Draws the shadow of a rectangle with round corners, but not the rectangle.</summary>
    /// <remarks>
    /// <para>
    /// The shadow is also there where the shape hides it. For a transparent shape, put it in <see cref="ClipOut(in RoundedRectF64)"/>, or it can be
    /// seen through the shape.
    /// </para>
    /// <para>
    /// It needs no layer. Its cost depends on the pixels around its edge, and hardly on the blur: a shape that is several times as large as the blur
    /// has one color in its middle.
    /// </para>
    /// </remarks>
    /// <param name="shape">The rectangle and its corners. An empty one has no shadow. A circle is a square whose radius is half of its width.</param>
    /// <param name="shadow">What the shadow looks like.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture. It also changes the blur and the offset.</param>
    public void DrawShadow(in RoundedRectF64 shape, in Shadow shadow, in Matrix3x2F64 transform)
    {
        var (blur, spread) = (shadow.Blur, shadow.Spread);
        if (shape.IsEmpty || !(shadow.Offset.IsFinite && double.IsFinite(blur) && double.IsFinite(spread)))
        {
            return;
        }

        // What throws the shadow, or the hole into which an inner one falls.
        var source = shape.Inflate(new(shadow.IsInner ? -spread : spread)).Offset(shadow.Offset);
        if (shadow.IsInner)
        {
            if (blur > 0 && !source.IsEmpty)
            {
                using (Clip(shape, transform))
                {
                    AddShadow(shape.Rect, source, blur * -0.5, shadow.Color, transform);
                }
            }
            else
            {
                using (ClipOut(source, transform)) // An empty one hides nothing
                {
                    FillRoundedRect(shape, shadow.Color, transform);
                }
            }
        }
        else if (blur > 0 && !source.IsEmpty)
        {
            AddShadow(source.Rect.Inflate(blur * (0.5 * ReachOfShadow)), source, blur * 0.5, shadow.Color, transform);
        }
        else
        {
            FillRoundedRect(source, shadow.Color, transform);
        }
    }

    private void AddShadow(RectF64 bounds, in RoundedRectF64 source, double deviation, Color color, in Matrix3x2F64 transform)
    {
        if (!TryAddBounds(bounds, color, transform))
        {
            return;
        }
        var index = AddNumbers(bounds);
        AddNumbers(source.Rect);
        AddSize(source.TopLeftRadius);
        AddSize(source.TopRightRadius);
        AddSize(source.BottomRightRadius);
        AddSize(source.BottomLeftRadius);
        AddNumbers([deviation]);
        Add(PictureCommandKind.Shadow, index, 0, color, transform);
        _effects |= PictureEffects.HasSlowChanges;
    }
}
