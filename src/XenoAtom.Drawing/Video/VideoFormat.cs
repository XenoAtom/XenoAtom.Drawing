// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What the numbers in the planes of a video frame mean. The default is the usual video with 8 bits: BT.709 in 4:2:0 with the limited range.</summary>
public readonly record struct VideoFormat
{
    private readonly byte _extraBits;
    private readonly ColorProfile? _profile;

    /// <summary>Gets how the brightness and the color differences were made.</summary>
    public VideoMatrix Matrix { get; init; }

    /// <summary>Gets how many samples the color differences have.</summary>
    public ChromaSubsampling Subsampling { get; init; }

    /// <summary>Gets where these samples are. It has no effect on <see cref="ChromaSubsampling.Chroma444"/>.</summary>
    public ChromaPosition ChromaPosition { get; init; }

    /// <summary>
    /// Gets whether the samples use all numbers, such as 0 to 255. Without it, black is 16 and white is 235, and the color differences go from 16 to 240.
    /// With more bits, these numbers are multiplied by 4 or 16.
    /// </summary>
    public bool IsFullRange { get; init; }

    /// <summary>Gets how many bits a sample has: 8, 10 or 12. With more than 8, each one takes two bytes in the order of the machine.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is another one.</exception>
    public int BitDepth
    {
        get => 8 + _extraBits;
        init
        {
            if (value is not (8 or 10 or 12))
            {
                throw new ArgumentOutOfRangeException(nameof(BitDepth), value, "A sample has 8, 10 or 12 bits.");
            }
            _extraBits = (byte)(value - 8);
        }
    }

    /// <summary>
    /// Gets whether samples with 10 or 12 bits are in the upper bits of their two bytes, as in P010 and P012. Without it, they are in the lower ones, as in I010.
    /// The other bits have no effect.
    /// </summary>
    public bool UsesUpperBits { get; init; }

    /// <summary>
    /// Gets whether the encoded colors were multiplied by the alpha before they became brightness and color differences, as macOS does for HEVC with an alpha. It has
    /// no effect on a frame without an alpha. Without it, the colors are not multiplied, as in the videos of the web.
    /// </summary>
    public bool IsAlphaPremultiplied { get; init; }

    /// <summary>
    /// Gets the primaries and the curve of the colors. The default is sRGB, because players show usual video so. Take <see cref="ColorProfile.FromCicp"/> for
    /// others, such as 9 and 16 for HDR.
    /// </summary>
    public ColorProfile Profile
    {
        get => _profile ?? ColorProfile.Srgb;
        init => _profile = value is null || value == ColorProfile.Srgb ? null : value;
    }

    /// <summary>
    /// Gets the content peak luminance in candelas per square meter (such as HDR10 MaxCLL or mastering peak), or <c>null</c> to use the peak of the
    /// transfer curve (10,000 cd/m² for PQ, 3.7743 times normal white for HLG).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or not greater than 0.</exception>
    public double? PeakLuminance
    {
        get;
        init
        {
            if (value is { } peak && !(peak > 0 && double.IsFinite(peak)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The peak luminance must be a finite number greater than 0.");
            }
            field = value;
        }
    }

    /// <summary>
    /// Gets the smallest format of a bitmap that keeps the colors: <see cref="BitmapFormat.Rgba8Srgb"/> for 8 bits with the primaries of BT.709 or BT.601,
    /// <see cref="BitmapFormat.Rgba8DisplayP3"/> for 8 bits with those of Display P3, and <see cref="BitmapFormat.RgbaF16Linear"/> for more bits, more colors
    /// and HDR.
    /// </summary>
    public BitmapFormat BitmapFormat => _extraBits == 0 ? Profile.GetFormatFor8Bits(isGray: false) : BitmapFormat.RgbaF16Linear;

    /// <summary>Gets the size of the planes with the color differences for a frame. An odd size is rounded up.</summary>
    /// <param name="size">The size of the frame.</param>
    public Size32 GetChromaSize(Size32 size)
        => new(Subsampling == ChromaSubsampling.Chroma444 ? size.Width : (int)(((long)size.Width + 1) / 2), Subsampling == ChromaSubsampling.Chroma420 ? (int)(((long)size.Height + 1) / 2) : size.Height);

    /// <summary>Gets the number of bytes of a sample.</summary>
    internal int BytesPerSample => _extraBits == 0 ? 1 : 2;

    /// <summary>
    /// Gets the content peak luminance in cd/m² for HDR highlight roll-off: <see cref="PeakLuminance"/> when set,
    /// otherwise 10,000 cd/m² for PQ or 766.18 cd/m² (3.7743 × 203 cd/m²) for HLG, or <c>null</c> for SDR video.
    /// </summary>
    public double? EffectivePeakLuminance
        => PeakLuminance ?? (Profile.IsPq ? ToneCurve.PqPeakNits : Profile.IsHlg ? ToneCurve.HlgPeak * ToneCurve.DefaultWhiteLevel : null);

    /// <summary>Throws if a number of an enumeration does not exist, or if the colors cannot be converted.</summary>
    internal void Validate(string name)
    {
        if (Matrix > VideoMatrix.Identity || Subsampling > ChromaSubsampling.Chroma444 || ChromaPosition > ChromaPosition.TopLeft)
        {
            throw new ArgumentOutOfRangeException(name, $"The matrix {Matrix}, the samples {Subsampling} or their position {ChromaPosition} does not exist.");
        }
        if (!Profile.IsSupported || Profile.Model != ColorModel.Rgb)
        {
            throw new ArgumentException($"The profile {Profile.Name} cannot be converted.", name);
        }
    }
}
