// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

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

    /// <summary>A <see cref="GlyphRun"/>, which has no stroke.</summary>
    Glyphs,
}

/// <summary>One call of a recorder.</summary>
internal readonly struct PictureCommand
{
    // The kind in the lowest 4 bits, then the rule.
    private readonly uint _kind;

    public readonly int Shape;
    public readonly int Stroke;
    public readonly int Transform;
    public readonly int Clip;

    // Not a Color, which is aligned like a vector and would leave a gap. A negative alpha marks a paint with a source: it is the opacity, and
    // the bits of the first number are the index of the source.
    private readonly Vector4 _color;

    /// <summary>Creates a command whose paint is a color.</summary>
    /// <param name="kind">What it draws.</param>
    /// <param name="fillRule">The rule for a path that is filled. One that does not exist counts as <see cref="FillRule.NonZero"/>.</param>
    /// <param name="shape">The index of its first number, or of its object.</param>
    /// <param name="stroke">The index of its stroke, starting with 1, or 0 to fill the shape.</param>
    /// <param name="transform">The index of its matrix, starting with 1, or 0 for the identity.</param>
    /// <param name="clip">The index of its clip, starting with 1, or 0 for none.</param>
    /// <param name="color">Its color. An alpha above 1 counts as 1.</param>
    public PictureCommand(PictureCommandKind kind, FillRule fillRule, int shape, int stroke, int transform, int clip, Color color)
    {
        _kind = (uint)kind | ((uint)(fillRule == FillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero) << 4);
        Shape = shape;
        Stroke = stroke;
        Transform = transform;
        Clip = clip;
        _color = Vector4.MinNative(color.ToLinear(), new(float.MaxValue, float.MaxValue, float.MaxValue, 1));
    }

    /// <summary>
    /// Creates a command whose paint has a source: the index of this object, and the opacity, which is above 0. The others are the same.
    /// </summary>
    public PictureCommand(PictureCommandKind kind, FillRule fillRule, int shape, int stroke, int transform, int clip, int source, float opacity)
        : this(kind, fillRule, shape, stroke, transform, clip, default(Color))
        => _color = new(BitConverter.Int32BitsToSingle(source), 0, 0, -Math.Min(opacity, 1));

    public PictureCommandKind Kind => (PictureCommandKind)(_kind & 0xF);

    public FillRule FillRule => (FillRule)(_kind >> 4);

    /// <summary>Whether the paint has a source. Then it has no color.</summary>
    public bool HasSource => _color.W < 0;

    /// <summary>The color of the paint, if it has no source.</summary>
    public Color Color => Color.FromLinear(_color);

    /// <summary>The index of the source in the objects of the picture, if there is one.</summary>
    public int Source => BitConverter.SingleToInt32Bits(_color.X);

    /// <summary>The opacity of the paint, or the alpha of its color.</summary>
    public float Opacity => Math.Abs(_color.W);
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

    /// <summary>Gets what has the colors of a command, if its paint has a source.</summary>
    public PaintSource GetSource(in PictureCommand command) => (PaintSource)Objects[command.Source];

    /// <summary>Gets whether nothing can be seen through a pixel that the command covers.</summary>
    public bool IsOpaque(in PictureCommand command) => command.Opacity >= 1 && (!command.HasSource || GetSource(command).IsOpaque);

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
