// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>One of several shapes that are a clip together: <see cref="PictureRecorder.Clip(ReadOnlySpan{ClipShape})"/>.</summary>
public readonly struct ClipShape : IEquatable<ClipShape>
{
    // With a flag, so that the matrix is Identity in a default value too
    private readonly Matrix3x2F64 _transform;
    private readonly bool _hasTransform;

    /// <summary>Creates a shape from a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public ClipShape(GeometryPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Path = path;
    }

    /// <summary>Creates a shape from a path that is still in its builder.</summary>
    /// <param name="path">
    /// The builder of the path. Every contour counts as closed. The shape only refers to it: <see cref="PictureRecorder.Clip(ReadOnlySpan{ClipShape})"/>
    /// copies the points that it has then.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    [OverloadResolutionPriority(-1)] // So that null still means a GeometryPath
    public ClipShape(PathBuilder path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Builder = path;
    }

    /// <summary>Gets the path, or <see langword="null"/> for a builder or the default value. A finished picture always gives a path.</summary>
    public GeometryPath? Path { get; }

    /// <summary>Gets the builder, or <see langword="null"/> for a path or the default value. A finished picture always gives a path.</summary>
    public PathBuilder? Builder { get; }

    /// <summary>Gets what is inside where contours of this shape overlap. The default is <see cref="FillRule.NonZero"/>.</summary>
    public FillRule FillRule { get; init; }

    /// <summary>
    /// Gets the matrix from the space of the path to the one of the clip. The default is <see cref="Matrix3x2F64.Identity"/>. With one that is not finite, or
    /// that cannot be inverted because it makes a line or a point of everything, the shape covers nothing.
    /// </summary>
    public Matrix3x2F64 Transform
    {
        get => _hasTransform ? _transform : Matrix3x2F64.Identity;
        init
        {
            _transform = value;
            _hasTransform = true;
        }
    }

    /// <summary>Returns whether another shape has the same path object or builder, the same rule and the same matrix.</summary>
    /// <param name="other">The other shape.</param>
    public bool Equals(ClipShape other)
        => ReferenceEquals(Path, other.Path) && ReferenceEquals(Builder, other.Builder) && FillRule == other.FillRule && Transform.Equals(other.Transform);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ClipShape other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Path, Builder, (int)FillRule, Transform);

    /// <summary>Compares two shapes with <see cref="Equals(ClipShape)"/>.</summary>
    public static bool operator ==(in ClipShape left, in ClipShape right) => left.Equals(right);

    /// <summary>Compares two shapes with <see cref="Equals(ClipShape)"/>.</summary>
    public static bool operator !=(in ClipShape left, in ClipShape right) => !left.Equals(right);
}
