// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a command of a picture draws.</summary>
internal enum PictureCommandKind
{
    /// <summary>A rectangle: 4 numbers.</summary>
    Rect,

    /// <summary>A rounded rectangle with equal corners: 4 numbers, then the horizontal and the vertical radius.</summary>
    UniformRoundedRect,

    /// <summary>A <see cref="RoundedRectF64"/>: 12 numbers.</summary>
    RoundedRect,

    /// <summary>The ellipse in a rectangle: 4 numbers.</summary>
    Ellipse,

    /// <summary>A line, which always has a stroke: 4 numbers.</summary>
    Line,

    /// <summary>A <see cref="GeometryPath"/>.</summary>
    Path,

    /// <summary>Another <see cref="XenoAtom.Drawing.Picture"/>, which has neither a color nor a stroke.</summary>
    Picture,
}

/// <summary>One call of a recorder.</summary>
/// <param name="kind">What it draws.</param>
/// <param name="fillRule">The rule for a path that is filled.</param>
/// <param name="shape">The index of its first number, or of its object.</param>
/// <param name="stroke">The index of its stroke, starting with 1, or 0 to fill the shape.</param>
/// <param name="transform">The index of its matrix, starting with 1, or 0 for the identity.</param>
/// <param name="clip">The index of its clip, starting with 1, or 0 for none.</param>
/// <param name="color">Its color.</param>
internal readonly struct PictureCommand(PictureCommandKind kind, FillRule fillRule, int shape, int stroke, int transform, int clip, Color color)
{
    // The kind in the lowest 4 bits, then the rule.
    private readonly uint _kind = (uint)kind | ((uint)fillRule << 4);

    public readonly int Shape = shape;
    public readonly int Stroke = stroke;
    public readonly int Transform = transform;
    public readonly int Clip = clip;

    // Four numbers, because a Color is aligned like a vector and would leave a gap.
    private readonly float _r = color.R;
    private readonly float _g = color.G;
    private readonly float _b = color.B;
    private readonly float _a = color.A;

    public PictureCommandKind Kind => (PictureCommandKind)(_kind & 0xF);

    public FillRule FillRule => (FillRule)(_kind >> 4);

    public Color Color => Color.FromLinear(_r, _g, _b, _a);
}

/// <summary>A clip, inside of its parent.</summary>
/// <param name="kind">A rectangle or a rounded rectangle.</param>
/// <param name="shape">The index of its first number.</param>
/// <param name="transform">The index of its matrix, starting with 1, or 0 for the identity.</param>
/// <param name="parent">The index of the clip around it, starting with 1, or 0 for none.</param>
/// <param name="bounds">What can be seen through it and through all its parents, at most, in the space of the picture.</param>
internal readonly struct PictureClip(PictureCommandKind kind, int shape, int transform, int parent, RectF64 bounds)
{
    public readonly RectF64 Bounds = bounds;
    public readonly PictureCommandKind Kind = kind;
    public readonly int Shape = shape;
    public readonly int Transform = transform;
    public readonly int Parent = parent;
}

/// <summary>What was recorded, either in a <see cref="Picture"/> or still in a <see cref="PictureRecorder"/>.</summary>
internal readonly ref struct PictureContent
{
    public required ReadOnlySpan<PictureCommand> Commands { get; init; }
    public required ReadOnlySpan<double> Numbers { get; init; }
    public required ReadOnlySpan<Matrix3x2F64> Transforms { get; init; }
    public required ReadOnlySpan<PictureClip> Clips { get; init; }
    public required ReadOnlySpan<Stroke> Strokes { get; init; }
    public required ReadOnlySpan<object> Objects { get; init; }

    public Matrix3x2F64 GetTransform(int index) => index == 0 ? Matrix3x2F64.Identity : Transforms[index - 1];

    public ref readonly PictureClip GetClip(int index) => ref Clips[index - 1];

    public ref readonly Stroke GetStroke(int index) => ref Strokes[index - 1];

    public RectF64 GetRect(int shape) => new(Numbers[shape], Numbers[shape + 1], Numbers[shape + 2], Numbers[shape + 3]);

    public (PointF64 From, PointF64 To) GetLine(int shape) => (new(Numbers[shape], Numbers[shape + 1]), new(Numbers[shape + 2], Numbers[shape + 3]));

    /// <summary>Gets a rectangle, a rounded one or an ellipse, which are all rounded rectangles.</summary>
    public RoundedRectF64 GetRoundedRect(PictureCommandKind kind, int shape)
    {
        var rect = GetRect(shape);
        switch (kind)
        {
            case PictureCommandKind.UniformRoundedRect:
                return new(rect, GetSize(shape + 4));
            case PictureCommandKind.RoundedRect:
                return new(rect, GetSize(shape + 4), GetSize(shape + 6), GetSize(shape + 8), GetSize(shape + 10));
            case PictureCommandKind.Ellipse:
                return new(rect, rect.Size * 0.5);
            default:
                return rect;
        }
    }

    private SizeF64 GetSize(int index) => new(Numbers[index], Numbers[index + 1]);
}
