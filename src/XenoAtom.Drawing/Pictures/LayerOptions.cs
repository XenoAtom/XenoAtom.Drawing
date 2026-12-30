// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>How <see cref="PictureRecorder"/> draws a layer when it ends. The default value changes nothing.</summary>
public readonly struct LayerOptions : IEquatable<LayerOptions>
{
    private readonly double? _opacity;

    /// <summary>
    /// Gets what the alpha of the finished layer is multiplied with, from 0 to 1. The default is 1, and more counts as 1. With 0 or <c>NaN</c>,
    /// the layer is empty. Modes that change pixels where the layer is empty still apply.
    /// </summary>
    public double Opacity
    {
        get => _opacity ?? 1;
        init => _opacity = value;
    }

    /// <summary>
    /// Gets how the finished layer is mixed with what the picture has drawn below it. The default is <see cref="BlendMode.SourceOver"/>, and a value
    /// that does not exist counts as this one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It mixes the numbers that are mixed around the layer: linear light, unless the renderer or a <see cref="BlendSpace"/> around it says something else. What was in the target
    /// before the picture is below it only with <see cref="RenderOptions.ContinuesTarget"/> and no layer around it.
    /// </para>
    /// <para>
    /// <see cref="BlendMode.Clear"/>, <see cref="BlendMode.Source"/>, <see cref="BlendMode.SourceIn"/>, <see cref="BlendMode.SourceOut"/>,
    /// <see cref="BlendMode.DestinationIn"/> and <see cref="BlendMode.DestinationAtop"/> also change the pixels where the layer is empty: all that the
    /// clip around it shows.
    /// </para>
    /// </remarks>
    public BlendMode BlendMode { get; init; }

    /// <summary>
    /// Gets how transparent colors are mixed in the layer, or <c>null</c> for the way of what is around it, which is the default. A value that does not exist
    /// counts as <see cref="Drawing.BlendSpace.Linear"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// With <see cref="Drawing.BlendSpace.EncodedSrgb"/>, the content looks as in a browser or in most drawing programs, also if the frame mixes linear light. It
    /// counts for all that is drawn in the layer, for its <see cref="Filter"/> and for the short forms of one. A <see cref="PictureImage"/> without a space of its
    /// own keeps the one of the frame.
    /// </para>
    /// <para>
    /// The finished layer is mixed with what is below it as everything around it, also with a <see cref="BlendMode"/>. So only its transparent parts look
    /// different from a frame that mixes this way: soft edges and shadows over what is below the layer. A <see cref="BackdropFilter"/> also mixes as what it reads.
    /// </para>
    /// <para>
    /// This costs the pixels of a layer, and its text has no colors for LCDs. If what is around the layer is mixed in the same way, the option changes nothing.
    /// Otherwise, a backdrop in the layer only sees what is in it, whatever <see cref="IsOpenToBackdrops"/> says. A single shape or image is the same without the
    /// layer, so it gets none, except for a gradient that repeats: where it does so within a pixel, its colors are mixed.
    /// </para>
    /// <para>
    /// The <c>maxWork</c> of <see cref="PictureRecorder.Draw(Picture, long)"/> always counts such a layer, so that a picture is cut at the same place in each frame.
    /// </para>
    /// </remarks>
    public BlendSpace? BlendSpace { get; init; }

    /// <summary>Gets whether shapes that share an edge leave no seam between them, as the areas of a map or the parts of a chart.</summary>
    /// <remarks>
    /// Without it, each shape is blended with the share of a pixel that it covers. Where two of them cover one half each, a quarter of the
    /// background is left, and this is the seam. In a seamless layer, a pixel has 16 samples, and each one gets the color of the last shape that
    /// covers it. So an edge has 17 steps and not 256. Small text keeps its smooth edges.
    /// <para>
    /// Each pixel looks at all shapes that are near it, so the layer takes more time than another one. Put only the shapes into it that share edges.
    /// If there are too many for the lists of a renderer, its docs say when, they are drawn as in any other layer.
    /// </para>
    /// <para>
    /// A layer with a <see cref="LayerOptions.BlendMode"/> or a <see cref="Backdrop"/> in it can leave a seam between a shape before it and one after it.
    /// So draw it after the seamless layer.
    /// </para>
    /// </remarks>
    public bool IsSeamless { get; init; }

    /// <summary>
    /// Gets whether a clip around the layer cuts the finished picture once, also if nothing else needs the layer. The default is <c>false</c>: then a layer
    /// that changes nothing is none, and the clip cuts each of its shapes.
    /// </summary>
    /// <remarks>
    /// Where a clip covers a half of a pixel, one shape leaves a half of the ground below it. Two shapes on top of each other, each cut for itself, leave a
    /// quarter, so the edge of the clip becomes harder and has the color of both. Cut once, they leave a half, as the group of an element with round
    /// corners and <c>overflow: hidden</c> in a browser. This costs the pixels of a layer, and its text has no colors for LCDs. A single shape or image
    /// is no group, so it gives the same without it.
    /// </remarks>
    public bool IsCutOnce { get; init; }

    /// <summary>
    /// Gets whether a backdrop in the layer also sees what is below the layer, and not only what is in it. The default is <c>false</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In CSS, <c>isolation: isolate</c> or round corners with <c>overflow: hidden</c> need a layer, but a <c>backdrop-filter</c> in it still sees the page. An
    /// opacity, a filter or a blend mode ends what it sees. So this has no effect in a layer with an <see cref="Opacity"/> below 1, another
    /// <see cref="BlendMode"/> than <see cref="BlendMode.SourceOver"/>, another <see cref="BlendSpace"/> than around it, a filter of any kind, or a <see cref="BackdropFilter"/> of
    /// its own.
    /// </para>
    /// <para>
    /// It counts for a <see cref="BackdropFilter"/> and for <c>DrawBackdrop</c>. If several layers around a backdrop are open, it sees what is below all of them.
    /// The blend modes in the layer only see the layer. A backdrop is a part of the layer, which is drawn over what is below it. So where that is not opaque,
    /// it can also be seen through the backdrop.
    /// </para>
    /// </remarks>
    public bool IsOpenToBackdrops { get; init; }

    /// <summary>
    /// Gets how soft the finished layer becomes: a sharp edge fades from about this length inside of it to this length outside. This is twice the
    /// standard deviation, as in <see cref="Shadow.Blur"/>, so <c>blur(8px)</c> of CSS is 16. With 0 or less, nothing changes. If it is infinite,
    /// <c>NaN</c> or so large that the layer has no finite bounds, nothing of it is drawn.
    /// </summary>
    /// <remarks>
    /// The length is in the space of the picture, so a matrix that draws the picture twice as large also gives it twice the blur. The layer reaches
    /// 1.75 times this length beyond its content. A clip around the layer cuts what is blurred, and a clip in it is blurred with the content.
    /// </remarks>
    public double Blur { get; init; }

    /// <summary>
    /// Gets how <see cref="Blur"/> balances speed against exactness, or <c>null</c> to use <see cref="RenderOptions.BlurQuality"/>, which is the default.
    /// A value that does not exist counts as <see cref="Drawing.BlurQuality.Exact"/>.
    /// </summary>
    public BlurQuality? BlurQuality
    {
        get;
        init => field = value?.Normalize();
    }

    /// <summary>
    /// Gets how the colors of the finished layer change, after its blur. The default is <c>null</c>, which changes nothing. If a number of it is
    /// infinite or <c>NaN</c>, nothing of the layer is drawn.
    /// </summary>
    public ColorMatrix? ColorMatrix { get; init; }

    /// <summary>
    /// Gets whether the alpha of each pixel is multiplied by the brightness of its color, after <see cref="ColorMatrix"/> or the <see cref="Filter"/>. The
    /// default is <c>false</c>.
    /// </summary>
    /// <remarks>
    /// With <see cref="BlendMode.DestinationIn"/>, the layer is then a mask that shows what is below its bright parts, as <c>mask-type: luminance</c> of
    /// CSS and as a mask of SVG. White shows it, black hides it, and what is empty hides it too. The brightness is a sum of the numbers that the layer
    /// mixes, with 0.2126 for red, 0.7152 for green and 0.0722 for blue.
    /// </remarks>
    public bool IsLuminanceMask { get; init; }

    /// <summary>
    /// Gets the one color that all pixels of the finished layer get, after <see cref="ColorMatrix"/>. Only their alpha stays, and multiplies the one of
    /// the color. An alpha above 1 counts as 1. The default is <c>null</c>: they keep their colors.
    /// </summary>
    /// <remarks>With <see cref="Blur"/>, this gives the shadow of any shape. A rectangle has a faster one, with <see cref="Shadow"/>.</remarks>
    public Color? TintColor { get; init; }

    /// <summary>
    /// Gets the last step of a graph that changes the finished layer, as <c>filter</c> of CSS and the filters of SVG do. The default is <c>null</c>: there is
    /// none. If a number of a step is infinite or <c>NaN</c>, nothing of the layer is drawn.
    /// </summary>
    /// <remarks>
    /// <see cref="Blur"/>, <see cref="ColorMatrix"/> and <see cref="TintColor"/> are the short form of the most common graph, and faster for it. A layer cannot
    /// have both. With <see cref="LayerFilter.Source"/>, the layer is a group that changes nothing, as with <see cref="IsCutOnce"/>.
    /// </remarks>
    public LayerFilter? Filter { get; init; }

    /// <summary>
    /// Gets the last step of a graph that changes what lies below the layer, as <c>backdrop-filter</c> of CSS does. The default is <c>null</c>: there is none. It
    /// needs a <see cref="BackdropArea"/>. If a number of a step is infinite or <c>NaN</c>, nothing of the layer is drawn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="LayerFilter.Source"/> is what the picture has drawn below the layer, or the layer around it. With <see cref="RenderOptions.ContinuesTarget"/> and
    /// no layer around it, it also has the old target pixels. The result is the first thing in the layer, below all that is drawn in it. So the
    /// <see cref="Filter"/>, the <see cref="Opacity"/>, the <see cref="BlendMode"/>, a mask in the layer and the clip around it change both together, once.
    /// </para>
    /// <para>
    /// With <see cref="LayerFilter.Source"/> itself, the layer is a group that changes nothing, as with <see cref="IsCutOnce"/>. <c>DrawBackdrop</c> is for glass
    /// that is no group with what is drawn on it.
    /// </para>
    /// </remarks>
    public LayerFilter? BackdropFilter { get; init; }

    /// <summary>
    /// Gets the rectangle with round corners in which <see cref="BackdropFilter"/> changes something, in the space of the layer. The default is <c>null</c>.
    /// Without a <see cref="BackdropFilter"/>, it has no effect.
    /// </summary>
    /// <remarks>
    /// The steps only see what is below the rectangle, and not what is beside it. Its edges are the ones that <see cref="BlurFilter.Edges"/> names, and its round
    /// corners cut the result. If a matrix turns the layer, the steps see all pixels of a straight rectangle around it. Where the target ends in the rectangle, or
    /// a clip cuts the layer around it, the last pixels are repeated, because nothing is behind them.
    /// </remarks>
    public RoundedRectF64? BackdropArea { get; init; }

    /// <inheritdoc />
    public bool Equals(LayerOptions other)
        => Opacity.Equals(other.Opacity) && BlendMode == other.BlendMode && BlendSpace == other.BlendSpace && IsSeamless == other.IsSeamless && IsCutOnce == other.IsCutOnce
           && IsOpenToBackdrops == other.IsOpenToBackdrops && Blur.Equals(other.Blur) && BlurQuality == other.BlurQuality && Nullable.Equals(ColorMatrix, other.ColorMatrix)
           && IsLuminanceMask == other.IsLuminanceMask && Nullable.Equals(TintColor, other.TintColor)
           && ReferenceEquals(Filter, other.Filter) && ReferenceEquals(BackdropFilter, other.BackdropFilter) && Nullable.Equals(BackdropArea, other.BackdropArea);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is LayerOptions other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
        => HashCode.Combine(HashCode.Combine(Opacity, (int)BlendMode, BlendSpace, IsSeamless, IsCutOnce, IsOpenToBackdrops), HashCode.Combine(Blur, BlurQuality), ColorMatrix, IsLuminanceMask, TintColor, Filter, HashCode.Combine(BackdropFilter, BackdropArea));

    /// <summary>Compares two options.</summary>
    /// <param name="left">The first options.</param>
    /// <param name="right">The second options.</param>
    /// <returns><c>true</c> if all their values are equal.</returns>
    public static bool operator ==(in LayerOptions left, in LayerOptions right) => left.Equals(right);

    /// <summary>Compares two options.</summary>
    /// <param name="left">The first options.</param>
    /// <param name="right">The second options.</param>
    /// <returns><c>true</c> if a value differs.</returns>
    public static bool operator !=(in LayerOptions left, in LayerOptions right) => !left.Equals(right);
}
