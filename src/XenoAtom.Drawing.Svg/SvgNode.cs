// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>A part of a picture: a shape, or a group of other parts.</summary>
internal sealed class SvgNode
{
    private RectF64? _bounds;
    private bool _hasBounds;

    /// <summary>Gets the properties, or <c>null</c> for a group that only moves or cuts what is in it.</summary>
    public SvgStyle? Style { get; init; }

    /// <summary>Gets or sets the matrix to the space around the node. It can depend on what is in the node.</summary>
    public Matrix3x2F64 Transform { get; set; } = Matrix3x2F64.Identity;

    /// <summary>Gets what can be seen of the node, in the space around it.</summary>
    public RectF64? View { get; init; }

    /// <summary>Gets what 100 % is for a length in the node.</summary>
    public SizeF64 Viewport { get; init; }

    public GeometryPath? Path { get; init; }

    /// <summary>Gets the points for markers, if the element can have some.</summary>
    public SvgShape? Shape { get; init; }

    /// <summary>Gets the attribute <c>pathLength</c>: the length that the dashes assume.</summary>
    public double? PathLength { get; init; }

    /// <summary>Gets the glyphs of a piece of a text whose font has colors of its own. The <see cref="Path"/> has the outlines too, if there are some.</summary>
    public GlyphRun? Glyphs { get; init; }

    /// <summary>Gets the matrix from the glyphs to the space of the node.</summary>
    public Matrix3x2F64 GlyphTransform { get; init; }

    public SvgImage? Image { get; init; }

    /// <summary>Gets where the image can be seen.</summary>
    public RectF64 ImageRect { get; init; }

    /// <summary>Gets the matrix from the pixels of the image to the space of the node.</summary>
    public Matrix3x2F64 ImageTransform { get; init; }

    public IReadOnlyList<SvgNode> Children { get; init; } = [];

    /// <summary>Gets the bounds of a whole text: the lines in which its letters stand, and not their outlines. Its pieces and its groups have them too, as in browsers.</summary>
    public RectF64? TextBounds { get; init; }

    /// <summary>Gets whether the node is a piece of a text, which has no clip, opacity or filter of its own.</summary>
    public bool IsPiece => TextBounds is not null && Path is not null;

    /// <summary>Gets the bounds to which the paint of a shape or of a piece of a text is relative.</summary>
    public RectF64 PaintBounds => TextBounds ?? Path!.Bounds;

    /// <summary>Gets or sets whether something in the node mixes its colors in another way than usual, if somebody has asked.</summary>
    public bool? HasBlendMode { get; set; }

    /// <summary>Gets the bounds of all shapes without their strokes, in the space of the node, or <c>null</c> if there are none.</summary>
    public RectF64? GetBounds(SvgContext context)
    {
        if (!_hasBounds)
        {
            (_bounds, _hasBounds) = (GetBounds(Matrix3x2F64.Identity, context), true);
        }
        return _bounds;
    }

    private RectF64? GetBounds(in Matrix3x2F64 matrix, SvgContext context)
    {
        context.Spend(16);
        if (TextBounds is { } text)
        {
            return matrix.TransformBounds(text);
        }
        RectF64? bounds = null;
        if (Path is { IsEmpty: false } path)
        {
            if (matrix is { M12: 0, M21: 0 })
            {
                bounds = matrix.TransformBounds(path.Bounds);
            }
            else
            {
                context.Spend(path.Points.Length);
                bounds = path.Transform(matrix).Bounds;
            }
        }
        else if (Image is not null)
        {
            bounds = matrix.TransformBounds(ImageRect);
        }
        foreach (var child in Children)
        {
            if (child.GetBounds(child.Transform * matrix, context) is { } other)
            {
                // Lines count too, so this is no union of rectangles
                bounds = bounds is { } all ? new(PointF64.Min(all.TopLeft, other.TopLeft), PointF64.Max(all.BottomRight, other.BottomRight)) : other;
            }
        }
        return bounds;
    }
}
