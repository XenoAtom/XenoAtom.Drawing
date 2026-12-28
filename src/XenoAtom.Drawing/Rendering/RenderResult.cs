// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a renderer says about a frame: whether it has everything that is in the picture.</summary>
/// <remarks>
/// <para>
/// No picture makes a renderer fail because it is too large. What goes over one of its limits is omitted, or is drawn in a lower quality, and this result
/// says so. The limits are far beyond what a program draws itself. So look at the result if you draw the pictures of somebody else, and in your tests.
/// </para>
/// <para>
/// It can also name a limit that makes no difference, because what is missing is outside of the view or below an opaque shape. With a
/// <see cref="RenderOptions.Area"/>, a limit that only counts beside this area can be missing.
/// </para>
/// </remarks>
public readonly record struct RenderResult
{
    /// <summary>Gets the limits because of which something of the picture is missing in the frame.</summary>
    public RenderLimitKinds OmittedBy { get; init; }

    /// <summary>Gets the limits because of which something was drawn in a lower quality than usual. Nothing is missing because of them.</summary>
    public RenderLimitKinds ReducedBy { get; init; }

    /// <summary>Gets whether everything was drawn. The quality can still be lower than usual.</summary>
    public bool IsComplete => OmittedBy == RenderLimitKinds.None;

    /// <summary>Gets whether everything that was drawn has its usual quality. Something can still be missing.</summary>
    public bool HasFullQuality => ReducedBy == RenderLimitKinds.None;

    /// <summary>Adds the limits of another part of the frame.</summary>
    internal RenderResult Add(in RenderResult other) => new() { OmittedBy = OmittedBy | other.OmittedBy, ReducedBy = ReducedBy | other.ReducedBy };

    /// <summary>Adds what the picture itself lacks, because the recorder had no place for it.</summary>
    internal RenderResult Add(PictureEffects effects)
        => (effects & (PictureEffects.LacksPicture | PictureEffects.IsCut)) == 0 ? this : this with
        {
            OmittedBy = OmittedBy
                | ((effects & PictureEffects.LacksPicture) != 0 ? RenderLimitKinds.Nesting : RenderLimitKinds.None)
                | ((effects & PictureEffects.IsCut) != 0 ? RenderLimitKinds.Work : RenderLimitKinds.None),
        };
}

/// <summary>The kinds of limits that a frame can reach.</summary>
/// <remarks>
/// Later versions can have more kinds. So look for the ones that you mean with <see cref="Enum.HasFlag"/>, or use <see cref="RenderResult.IsComplete"/>, but
/// do not expect that a value is one of these.
/// </remarks>
[Flags]
public enum RenderLimitKinds
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Too many shapes, glyphs, clips, colors of gradients, or edges of paths in a frame. The last ones are omitted.</summary>
    /// <remarks>On the GPU, only new grids for path clips count toward the limit of 4,194,304 cells of 16 by 16 pixels per frame (see <see cref="CacheBudgets.Shapes"/>).</remarks>
    Shapes = 1,

    /// <summary>
    /// Clips, layers or pictures that are too deep in each other. What is in the innermost ones is omitted. An <see cref="ImageSlot"/> that contains itself is
    /// omitted too.
    /// </summary>
    /// <remarks>On the GPU, steps of a blur also count toward the limit of 64 nested layers.</remarks>
    Nesting = 2,

    /// <summary>
    /// Layers and filters with too many pixels together. The last ones are omitted. A pixel of a large <see cref="ConvolutionFilter"/> counts more than once.
    /// </summary>
    /// <remarks>On the GPU, layers in one frame share a budget of 64 times the pixel count of the target or 67,108,864 pixels, whichever is larger.</remarks>
    LayerPixels = 4,

    /// <summary>
    /// On the GPU, blend modes and backdrops need more than 4,096 extra passes in a row in one frame. The last ones are omitted.
    /// </summary>
    Blending = 8,

    /// <summary>A path or a stroke that has too many lines alone, and is omitted. Or a stroke with so many dashes that it is drawn as a solid line.</summary>
    Paths = 16,

    /// <summary>With a GPU, too many overlapping shapes or textures in one seamless layer. The layer can have seams.</summary>
    SeamlessLayers = 32,

    /// <summary>
    /// A <see cref="PictureImage"/> drawn with fewer pixels, or a large image drawn from a smaller copy that is less sharp.
    /// This can happen when a part, a pattern or a nine-slice image is larger than a texture, or without a GPU above 65,535 pixels
    /// in one direction. A slot is omitted if no pixel of the required copy is entirely inside its valid area.
    /// </summary>
    ImageSize = 64,

    /// <summary>
    /// With a GPU, no memory for an image or a layer, or too many new glyphs in one frame. They are omitted. If there is only no memory for the smaller copies of
    /// an image, it is drawn without them, and a very large image is less sharp. The next frame that draws them tries again: see
    /// <see cref="RedrawHistory.EndFrame(RenderResult)"/>.
    /// </summary>
    Memory = 128,

    /// <summary>A <see cref="PictureRecorder.Space()"/> had too many visible planes or pieces to split them all, so planes were sorted without splitting.</summary>
    Planes = 256,

    /// <summary>
    /// A picture costs more than the <c>maxWork</c> given to <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>. The first command that does not fit
    /// and all after it in this picture are omitted. What comes after the picture is drawn.
    /// </summary>
    Work = 512,
}
