// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>How <see cref="PictureRecorder"/> draws an image. The default value draws all of it, without a change.</summary>
/// <remarks>If a rectangle is empty, or if a number is infinite or <c>NaN</c>, nothing is drawn.</remarks>
/// <example>
/// <code>
/// // One picture of a sheet
/// recorder.DrawImage(sheet, new RectF64(10, 10, 42, 42), new ImageOptions { Source = new RectF64(64, 0, 96, 32) });
///
/// // An icon in the color of the text
/// recorder.DrawImage(icon, new RectF64(50, 10, 82, 42), new ImageOptions { TintColor = Colors.Teal });
///
/// // A button of any size, whose corners keep theirs. The image was made for a display with a scale of 2.
/// recorder.DrawImage(button, new RectF64(20, 60, 180, 100), new ImageOptions { NineSliceCenter = new RectF64(16, 16, 48, 48), NineSlicePixelsPerUnit = 2 });
/// </code>
/// </example>
public readonly struct ImageOptions : IEquatable<ImageOptions>
{
    private readonly double? _opacity;
    private readonly double? _nineSlicePixelsPerUnit;

    /// <summary>
    /// Gets the part of the image to draw, in its pixels. By default, this is the whole image. The filter reads only pixels that touch the part,
    /// in the copy that the renderer draws, unless <see cref="ReadsBesideSource"/> is set. Outside of the image, its border goes on.
    /// An empty part or one with an infinite number or a <c>NaN</c> draws nothing.
    /// </summary>
    public RectF64? Source { get; init; }

    /// <summary>
    /// Gets whether the filter may also read the pixels around <see cref="Source"/>, as <c>drawImage</c> of a canvas does. The default is <c>false</c>, so that a
    /// picture of a sheet never shows its neighbors. Several parts that together show one image need <c>true</c>, or there can be lines between them.
    /// </summary>
    public bool ReadsBesideSource { get; init; }

    /// <summary>
    /// Gets the middle of an image that is split in nine parts, in its pixels. By default, it is not split.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The four corners keep their size: a pixel is one unit of the destination, or less with <see cref="NineSlicePixelsPerUnit"/>. The parts between them are
    /// stretched along their side, and the middle in both directions. What is outside of <see cref="Source"/> does not count.
    /// </para>
    /// <para>If the destination is too small for the corners, all of them shrink by the same factor until they fit.</para>
    /// </remarks>
    public RectF64? NineSliceCenter { get; init; }

    /// <summary>
    /// Gets how many pixels of the image are in one unit of the destination, in the corners that <see cref="NineSliceCenter"/> leaves. The default
    /// is 1. An image that was made for a display with a scale of 2 has twice the pixels, and needs 2. If it is not finite or not above 0, nothing
    /// is drawn. Without <see cref="NineSliceCenter"/>, it does not count.
    /// </summary>
    public double NineSlicePixelsPerUnit
    {
        get => _nineSlicePixelsPerUnit ?? 1;
        init => _nineSlicePixelsPerUnit = value;
    }

    /// <summary>Gets how the pixels are mixed. The default is <see cref="ImageFilter.LinearMipmap"/>.</summary>
    public ImageFilter Filter { get; init; }

    /// <summary>Gets what the alpha of the image is multiplied with, from 0 to 1. The default is 1, and more counts as 1.</summary>
    public double Opacity
    {
        get => _opacity ?? 1;
        init => _opacity = value;
    }

    /// <summary>
    /// Gets the one color that all pixels of the image get, for an icon in the color of the text beside it. Only their alpha stays, and multiplies the one of the
    /// color. An alpha above 1 counts as 1. If a number is infinite or <c>NaN</c>, nothing is drawn. The default is <c>null</c>: they keep their colors.
    /// </summary>
    /// <remarks><see cref="LayerOptions.TintColor"/> does the same for a layer, which takes more time.</remarks>
    public Color? TintColor { get; init; }

    /// <summary>
    /// Gets the largest headroom allowed for this draw (as CSS <c>dynamic-range-limit</c>), or <c>null</c> to apply no per-draw cap.
    /// Starts from what is shown without it and only lowers: for a <see cref="GainMapImage"/> it uses
    /// <c>min(Headroom ?? BaseHeadroom, MaxHeadroom ?? ∞)</c>, and for PQ/HLG roll-off it uses <c>min(Headroom ?? ∞, MaxHeadroom ?? ∞)</c>.
    /// It changes nothing for an image without a gain map or a known peak luminance, and nothing inside a <see cref="PictureImage"/>, whose draws have their own.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or less than 1.</exception>
    public double? MaxHeadroom
    {
        get;
        init
        {
            if (value is { } headroom && !(headroom >= 1 && double.IsFinite(headroom)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The maximum headroom must be a finite number of at least 1.");
            }
            field = value;
        }
    }

    /// <summary>Gets whether a part of an image has pixels, and numbers to compute with.</summary>
    internal static bool IsUsable(RectF64 rect) => !rect.IsEmpty && rect.IsFinite && rect.Size.IsFinite; // The size of finite edges can be infinite

    /// <inheritdoc />
    public bool Equals(ImageOptions other)
        => Nullable.Equals(Source, other.Source) && Nullable.Equals(NineSliceCenter, other.NineSliceCenter)
           && NineSlicePixelsPerUnit.Equals(other.NineSlicePixelsPerUnit) && Filter == other.Filter && Opacity.Equals(other.Opacity)
           && ReadsBesideSource == other.ReadsBesideSource && Nullable.Equals(TintColor, other.TintColor)
           && Nullable.Equals(MaxHeadroom, other.MaxHeadroom);

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is ImageOptions other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Source, NineSliceCenter, NineSlicePixelsPerUnit, (int)Filter, Opacity, ReadsBesideSource, TintColor, MaxHeadroom);

    /// <summary>Compares two options.</summary>
    /// <param name="left">The first options.</param>
    /// <param name="right">The second options.</param>
    /// <returns><c>true</c> if all their values are equal.</returns>
    public static bool operator ==(in ImageOptions left, in ImageOptions right) => left.Equals(right);

    /// <summary>Compares two options.</summary>
    /// <param name="left">The first options.</param>
    /// <param name="right">The second options.</param>
    /// <returns><c>true</c> if a value differs.</returns>
    public static bool operator !=(in ImageOptions left, in ImageOptions right) => !left.Equals(right);
}
