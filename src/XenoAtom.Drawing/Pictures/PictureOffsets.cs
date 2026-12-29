// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// Where the lists of one recorder begin in those of another one that gets its content. Each index in a command, in a clip or among the numbers moves by one of
/// these.
/// </summary>
internal readonly record struct PictureOffsets(int Numbers, int Transforms, int Strokes, int Objects, int Paths, int Runs, int Layers, int Planes, int Spaces)
{
    /// <summary>Moves the index of a matrix, which starts with 1. The identity stays 0.</summary>
    public int MoveTransform(int transform) => transform == 0 ? 0 : transform + Transforms;

    /// <summary>Moves a <see cref="PictureLayerFilter.Matrix"/>.</summary>
    public int MoveMatrix(int matrix) => matrix == 0 ? 0 : matrix > 0 ? matrix + Numbers : matrix - Numbers; // A graph has the complement of its index

    /// <summary>Moves the shape of a command, of a clip or of a part of a clip.</summary>
    public int MoveShape(PictureCommandKind kind, int shape) => shape + kind switch
    {
        PictureCommandKind.Path or PictureCommandKind.Glyphs or PictureCommandKind.Picture => Objects, // The bit of a picture with a limit stays
        PictureCommandKind.PathCopy => Paths,
        PictureCommandKind.GlyphsCopy => Runs,
        PictureCommandKind.Layer => Layers,
        PictureCommandKind.Plane => Planes,
        PictureCommandKind.Space => Spaces,
        _ => Numbers,
    };

    /// <summary>Moves a command.</summary>
    /// <param name="command">The command.</param>
    /// <param name="transform">The index of its matrix in the new list.</param>
    /// <param name="clip">The index of its clip in the new list.</param>
    public PictureCommand Move(in PictureCommand command, int transform, int clip)
        => command.WithIndices(MoveShape(command.Kind, command.Shape), command.Stroke == 0 ? 0 : command.Stroke + Strokes, Objects, transform, clip);

    /// <summary>Moves a clip.</summary>
    /// <param name="clip">The clip.</param>
    /// <param name="transform">The index of its matrix in the new list.</param>
    /// <param name="parent">The index of the clip around it in the new list.</param>
    /// <param name="bounds">What can be seen through it and through all its parents, at most.</param>
    public PictureClip Move(in PictureClip clip, int transform, int parent, RectF64 bounds)
        => new(clip.Kind, clip.ShapeKind, MoveShape(clip.ShapeKind, clip.Shape), clip.FillRule, transform, parent, bounds);
}
