// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public sealed partial class PictureRecorder
{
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
        var source = (shadow.IsInner ? shape.Inflate(-spread) : spread > 0 ? GetSpreadShape(shape, spread) : shape.Inflate(spread)).Offset(shadow.Offset);
        if (shadow.IsInner)
        {
            if (blur > 0 && !source.IsEmpty)
            {
                using (Clip(shape, transform))
                {
                    if (AddShadow(shape.Rect, source, blur * -0.5, shadow.Color, transform))
                    {
                        // The clip gives the original shape. The hole alone cannot say how its corners grew.
                        AddNumbers([shadow.Offset.Width, shadow.Offset.Height, spread]);
                    }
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
            AddShadow(source.Rect.Inflate(blur * (0.5 * ShadowFormula.Reach)), source, blur * 0.5, shadow.Color, transform);
        }
        else
        {
            FillRoundedRect(source, shadow.Color, transform);
        }
    }

    /// <summary>
    /// Gets the shape of an outer shadow that is larger than what throws it. If all radii grew by the spread, a corner that is almost sharp would
    /// become very round, and jump when its radius reaches 0. This is the rule of "Corner Shaping" in CSS Backgrounds and Borders 3: a radius below
    /// the spread grows by less, except where the corner has most of the side.
    /// </summary>
    private static RoundedRectF64 GetSpreadShape(in RoundedRectF64 shape, double spread)
    {
        var (width, height) = (shape.Rect.Width, shape.Rect.Height);
        return new RoundedRectF64(shape.Rect.Inflate(spread), Grow(shape.TopLeftRadius), Grow(shape.TopRightRadius), Grow(shape.BottomRightRadius), Grow(shape.BottomLeftRadius));

        SizeF64 Grow(SizeF64 radius)
        {
            if (radius.Width >= spread && radius.Height >= spread)
            {
                return new(radius.Width + spread, radius.Height + spread);
            }
            if (!(radius.Width > 0 && radius.Height > 0))
            {
                return default; // A sharp corner stays sharp
            }
            var part = 2 * Math.Min(radius.Width / width, radius.Height / height);
            var missing = part < 1 ? 1 - part * part * part : 0;
            return new(GrowLength(radius.Width, missing), GrowLength(radius.Height, missing));
        }

        double GrowLength(double length, double missing)
        {
            var rest = length < spread ? 1 - length / spread : 0;
            return length + spread * (1 - rest * rest * rest * missing);
        }
    }

    private bool AddShadow(RectF64 bounds, in RoundedRectF64 source, double deviation, Color color, in Matrix3x2F64 transform)
    {
        if (!TryAddBounds(bounds, color, transform))
        {
            return false;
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
        return true;
    }
}
