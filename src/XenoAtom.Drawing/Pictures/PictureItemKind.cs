// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the current item of a <see cref="PictureReader"/> draws or changes.</summary>
/// <remarks>Later versions can add kinds. Ignore an unknown one only if <see cref="PictureReader.CanSkip"/> is true.</remarks>
public enum PictureItemKind
{
    /// <summary>No current item.</summary>
    None,

    /// <summary>Fill a rectangle.</summary>
    FillRect,

    /// <summary>Stroke a rectangle.</summary>
    StrokeRect,

    /// <summary>Fill a rounded rectangle.</summary>
    FillRoundedRect,

    /// <summary>Stroke a rounded rectangle.</summary>
    StrokeRoundedRect,

    /// <summary>Fill an ellipse.</summary>
    FillEllipse,

    /// <summary>Stroke an ellipse.</summary>
    StrokeEllipse,

    /// <summary>Stroke a line.</summary>
    StrokeLine,

    /// <summary>Fill a path.</summary>
    Fill,

    /// <summary>Stroke a path.</summary>
    Stroke,

    /// <summary>Draw a nested picture.</summary>
    Picture,

    /// <summary>Draw a run of glyphs.</summary>
    Glyphs,

    /// <summary>Draw an image, possibly in nine parts.</summary>
    Image,

    /// <summary>Draw a blurred shadow.</summary>
    Shadow,

    /// <summary>Filter a rectangle of the picture below.</summary>
    Backdrop,

    /// <summary>Start a rectangular clip.</summary>
    ClipRect,

    /// <summary>Start a rounded rectangular clip.</summary>
    ClipRoundedRect,

    /// <summary>Start a clip by a path.</summary>
    ClipPath,

    /// <summary>Start a clip by the union of paths.</summary>
    ClipUnion,

    /// <summary>End the innermost clip.</summary>
    EndClip,

    /// <summary>Start a layer.</summary>
    Layer,

    /// <summary>End a layer.</summary>
    EndLayer,

    /// <summary>Start a scope with sharp edges.</summary>
    SharpEdges,

    /// <summary>End a scope with sharp edges.</summary>
    EndSharpEdges,

    /// <summary>Start a plane.</summary>
    Plane,

    /// <summary>End a plane.</summary>
    EndPlane,

    /// <summary>Start a mark with the caller's identifier.</summary>
    Mark,

    /// <summary>End a mark with the same identifier.</summary>
    EndMark,

    /// <summary>Start a space in which planes can cross.</summary>
    Space,

    /// <summary>End a space.</summary>
    EndSpace,
}
