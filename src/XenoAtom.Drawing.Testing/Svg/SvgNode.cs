namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>A part of a picture: a shape, or a group of other parts.</summary>
internal sealed class SvgNode
{
    /// <summary>Gets the properties, or <c>null</c> for a group that only moves or cuts what is in it.</summary>
    public SvgStyle? Style { get; init; }

    /// <summary>Gets the matrix to the space around the node.</summary>
    public Matrix3x2F64 Transform { get; init; } = Matrix3x2F64.Identity;

    /// <summary>Gets what can be seen of the node, in the space around it.</summary>
    public RectF64? View { get; init; }

    /// <summary>Gets what 100 % is for a length in the node.</summary>
    public SizeF64 Viewport { get; init; }

    public GeometryPath? Path { get; init; }

    /// <summary>Gets the attribute <c>pathLength</c>: the length that the dashes assume.</summary>
    public double? PathLength { get; init; }

    public Bitmap? Image { get; init; }

    /// <summary>Gets where the image can be seen.</summary>
    public RectF64 ImageRect { get; init; }

    /// <summary>Gets the matrix from the pixels of the image to the space of the node.</summary>
    public Matrix3x2F64 ImageTransform { get; init; }

    public IReadOnlyList<SvgNode> Children { get; init; } = [];

    /// <summary>Gets the bounds of a whole text: the lines in which its letters stand, and not their outlines. Each piece of the text has them too.</summary>
    public RectF64? TextBounds { get; init; }

    /// <summary>Gets whether the node is a piece of a text, which has no clip, opacity or filter of its own.</summary>
    public bool IsPiece => TextBounds is not null && Path is not null;

    /// <summary>Gets the bounds to which the paint of a shape or of a piece of a text is relative.</summary>
    public RectF64 PaintBounds => TextBounds ?? Path!.Bounds;

    /// <summary>Gets the bounds of all shapes without their strokes, after a matrix, or <c>null</c> if there are none.</summary>
    public RectF64? GetBounds(in Matrix3x2F64 matrix)
    {
        if (TextBounds is { } text)
        {
            return matrix.TransformBounds(text);
        }
        var bounds = Path is { IsEmpty: false } ? Path.Transform(matrix).Bounds : Image is not null ? matrix.TransformBounds(ImageRect) : (RectF64?)null;
        foreach (var child in Children)
        {
            if (child.GetBounds(child.Transform * matrix) is { } other)
            {
                // Lines count too, so this is no union of rectangles
                bounds = bounds is { } all ? new(PointF64.Min(all.TopLeft, other.TopLeft), PointF64.Max(all.BottomRight, other.BottomRight)) : other;
            }
        }
        return bounds;
    }
}
