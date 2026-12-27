// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>
/// What a renderer must know about a picture before it draws it. The first ones say what it does with the pixels below it, besides drawing over them:
/// a layer in it that does this for its own content does not count.
/// </summary>
[Flags]
internal enum PictureEffects : ushort
{
    None = 0,

    /// <summary>It has a layer with another mode than <see cref="BlendMode.SourceOver"/>, or a backdrop: a <see cref="Backdrop"/>, or the one of a layer.</summary>
    Blends = 1,

    /// <summary>One of these modes also changes the pixels where the layer is empty, so the bounds do not say what changes.</summary>
    ReachesOut = 2,

    /// <summary>Its layer stays, also if its shapes give the same picture without it: a clip around it has to cut them once, and not each one.</summary>
    IsCutOnce = 4,

    /// <summary>It has a backdrop, which also sees the pixels beside what was drawn.</summary>
    HasBackdrop = 8,

    /// <summary>
    /// It has colors that change slowly, also in its layers: a gradient, a shadow or a blur. A finished layer with them gets a pattern against bands.
    /// The ones of a glyph with colors do not count, because the recorder does not know them.
    /// </summary>
    HasSlowChanges = 16,

    /// <summary>It has a backdrop that reads the pixels beside its own ones, also in its layers. Who draws only a part of it needs more than this part.</summary>
    HasBlurredBackdrop = 32,

    /// <summary>A picture in it, or in one of its layers, was too deep to be recorded. It changes nothing, but a renderer says so.</summary>
    LacksPicture = 64,

    /// <summary>
    /// It has a filter that can show a few pixels more than its bounds, also in its layers. Between two pixels, a picture that moves has a mix of both, and
    /// only a renderer knows where the pixels are.
    /// </summary>
    LeavesBounds = 128,

    /// <summary>
    /// Something in it does not only lie over the pixels below: a layer with another mode than <see cref="BlendMode.SourceOver"/>, or a <c>DrawBackdrop</c>, which
    /// replaces them. Then it also has <see cref="Blends"/>.
    /// </summary>
    HasModes = 256,

    /// <summary>
    /// It is a layer with <see cref="LayerOptions.IsOpenToBackdrops"/>, and has a backdrop that sees what is below the layer. No picture has this.
    /// </summary>
    IsOpen = 512,

    /// <summary>It has a plane with perspective, also in its layers and in the pictures that their filters draw. Pictures without planes skip all plane setup.</summary>
    HasPlanes = 1024,

    /// <summary>
    /// It draws a picture with a limit, also in its layers and in the pictures that their filters draw: see
    /// <see cref="PictureRecorder.Draw(Picture, long, in Matrix3x2F64)"/>. A renderer passes the others on without looking for one.
    /// </summary>
    HasLimits = 2048,

    /// <summary>Something in it was left out because of such a limit. Only the <see cref="WorkLimiter"/> makes such a picture, for one frame.</summary>
    IsCut = 4096,

    /// <summary>A picture with a limit in it <see cref="HasBackdrop"/>. So the <see cref="WorkLimiter"/> has to know what the ones before it paint.</summary>
    HasLimitedBackdrop = 8192,

    /// <summary>What a layer does not keep to itself.</summary>
    AlsoInLayers = HasSlowChanges | HasBlurredBackdrop | LacksPicture | LeavesBounds | HasPlanes | HasLimits | IsCut,
}

/// <summary>What the effects of a picture mean to a renderer and to a comparison of frames.</summary>
internal static class PictureEffectsExtensions
{
    // A step that moves or turns its picture shows at most two more, with a small part of the color. This is enough for the usual filters, and no limit for all of
    // them: a long chain of moves by a part of a pixel spreads farther if the steps between them need a picture. What is farther away is cut here, always at the
    // same pixels, whatever part of a frame is drawn.
    private const int PixelsBesideBounds = 4;

    /// <summary>Gets the pixels that something with these effects can change, unless it <see cref="PictureEffects.ReachesOut"/>.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="bounds">Its bounds, in pixels.</param>
    public static RectF64 GetPixels(this PictureEffects effects, RectF64 bounds)
        => (effects & PictureEffects.LeavesBounds) == 0 || bounds.IsEmpty ? bounds : bounds.Inflate(PixelsBesideBounds);

    /// <summary>
    /// A blend mode or a backdrop interrupts the samples of an entire seamless layer. A shared edge far from the mode can change
    /// when the mode comes into view. Draw the whole layer in a part of a frame, and include it all when its content changes.
    /// </summary>
    public static bool InterruptsSamples(this PictureEffects effects, bool isSeamless) => isSeamless && (effects & (PictureEffects.Blends | PictureEffects.HasPlanes)) != 0;
}

/// <summary>What the modes do.</summary>
internal static class BlendModeExtensions
{
    /// <summary>Gets whether a mode changes the pixels where the source is transparent.</summary>
    public static bool ReachesOut(this BlendMode mode)
        => mode is BlendMode.Clear or BlendMode.Source or BlendMode.SourceIn or BlendMode.SourceOut or BlendMode.DestinationIn or BlendMode.DestinationAtop;

    /// <summary>Gets whether pixels that are opaque stay so, whatever a mode mixes with them.</summary>
    public static bool KeepsOpaque(this BlendMode mode)
        => !mode.ReachesOut() && mode is not (BlendMode.DestinationOut or BlendMode.Xor);

    /// <summary>Gets what a layer with a mode does with the pixels below it.</summary>
    public static PictureEffects GetEffects(this BlendMode mode)
        => mode == BlendMode.SourceOver ? PictureEffects.None : PictureEffects.Blends | PictureEffects.HasModes | (mode.ReachesOut() ? PictureEffects.ReachesOut : PictureEffects.None);
}
