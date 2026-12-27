// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing;

/// <summary>Draws a picture, for the steps after it: an image, a mask or a pattern, as <c>feImage</c> of SVG.</summary>
/// <remarks>
/// <para>
/// The picture is in the space of the layer, and is drawn with the pixels of the target. So nothing is enlarged, and a bitmap in it has its place and its size from
/// the commands of the picture. To move it, record another one that draws it with a matrix.
/// </para>
/// <para>
/// It is a group: a blend mode or a backdrop in it only sees what the picture has drawn before. In a <see cref="LayerOptions.BackdropFilter"/>, it ends at the
/// <see cref="LayerOptions.BackdropArea"/>.
/// </para>
/// </remarks>
/// <example>
/// What the layer draws, only where a picture has something:
/// <code>
/// var masked = new BlendFilter(BlendMode.DestinationIn, below: LayerFilter.Source) { Input = new PictureFilter(mask) };
/// </code>
/// </example>
[DebuggerDisplay("Picture {Picture.Bounds}")]
public sealed class PictureFilter : LayerFilter
{
    /// <summary>Creates the step.</summary>
    /// <param name="picture">
    /// The picture. If it is so deep that no other picture can draw it, which <see cref="XenoAtom.Drawing.Picture.MaxDepth"/> says, nothing of the layer is drawn, and
    /// the <see cref="RenderResult"/> of each frame says so.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    public PictureFilter(Picture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Picture = picture;
    }

    /// <summary>Gets the picture.</summary>
    public Picture Picture { get; }

    internal override FilterNodeKind Kind => FilterNodeKind.Picture;

    internal override int InputCount => 0;

    internal override int NumberCount => 0;

    internal override void CopyNumbers(Span<double> numbers)
    {
    }
}
