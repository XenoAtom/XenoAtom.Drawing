// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing;

/// <summary>What a file says about its image. The pixels are not decoded for it.</summary>
[DebuggerDisplay("{Codec.Name}, {Size.Width} × {Size.Height}")]
public sealed class BitmapInfo
{
    /// <summary>Gets the codec that reads the file.</summary>
    public required IBitmapCodec Codec { get; init; }

    /// <summary>Gets the width and the height of the pixels in the file. A camera can store an upright photo lying on its side.</summary>
    public required Size32 StoredSize { get; init; }

    /// <summary>Gets how the stored pixels have to be turned. Decoding does so, unless the options say otherwise.</summary>
    /// <value>The default is <see cref="BitmapOrientation.Normal"/>.</value>
    public BitmapOrientation Orientation { get; init; } = BitmapOrientation.Normal;

    /// <summary>Gets the width and the height of the upright image, which is what decoding gives by default.</summary>
    public Size32 Size => Orientation.Turn(StoredSize);

    /// <summary>Gets the number of bits of each color of a pixel in the file.</summary>
    /// <value>The default is 8.</value>
    public int BitsPerColor { get; init; } = 8;

    /// <summary>Gets whether pixels can be transparent.</summary>
    public bool HasAlpha { get; init; }

    /// <summary>Gets whether the file has gray only, no colors.</summary>
    public bool IsGray { get; init; }

    /// <summary>Gets what the numbers of the file mean as colors. Decoding converts them to those of the format of the bitmap.</summary>
    /// <value>The default is <see cref="ColorProfile.Srgb"/>, also for a file that says nothing.</value>
    public ColorProfile Profile { get; init; } = ColorProfile.Srgb;

    /// <summary>Gets the smallest format of a bitmap that keeps the colors, for <see cref="BitmapDecodeOptions.Format"/>.</summary>
    /// <value>
    /// It is <see cref="BitmapFormat.Gray8Srgb"/>, <see cref="BitmapFormat.Rgba8Srgb"/> or <see cref="BitmapFormat.Rgba8DisplayP3"/> for a file with up to 8 bits
    /// for each color, if this format has all of its colors. Otherwise, it is <see cref="BitmapFormat.RgbaF16Linear"/>. A profile that cannot be converted
    /// counts as sRGB.
    /// </value>
    public BitmapFormat BitmapFormat
    {
        get
        {
            var format = BitsPerColor > 8 ? BitmapFormat.RgbaF16Linear : Profile.IsSupported ? Profile.GetFormatFor8Bits(IsGray) : BitmapFormat.Rgba8Srgb;
            return format == BitmapFormat.Rgba8Srgb && IsGray && !HasAlpha ? BitmapFormat.Gray8Srgb : format;
        }
    }

    /// <summary>Gets the number of pixels per inch of the upright image, from left to right and from top to bottom.</summary>
    /// <value>
    /// It is <c>null</c> if the file does not say it. It comes from a camera, a scanner or a program, for printing. No size here depends on it, except
    /// <see cref="NaturalSize"/>.
    /// </value>
    public SizeF64? Density { get; init; }

    /// <summary>Gets the size in which a web page shows the image if it says nothing else, in its own units.</summary>
    /// <value>
    /// It is <see cref="Size"/>, except for a photo with more pixels than that: its EXIF data has a size and a density that fit together, as the
    /// standard of HTML asks for.
    /// </value>
    public Size32 NaturalSize
    {
        get => field == default ? Size : field;
        init;
    }

    /// <summary>Gets whether the file declares an embedded ISO/IEC 21496-1 or Ultra HDR gain map.</summary>
    /// <value>Detected from the primary image header without decoding pixels. Load with <see cref="GainMapImage"/> to decode the gain map.</value>
    public bool HasGainMap { get; init; }

    /// <summary>
    /// Gets the peak luminance of the content in candelas per square meter (such as PNG <c>cLLI</c> or <c>mDCV</c>), or <c>null</c> if the file does
    /// not declare one.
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

    /// <summary>Gets the pixel of a mouse cursor that points at something.</summary>
    /// <value>It is <c>null</c> if the file has no cursor. It can be outside of the image.</value>
    public Point32? HotSpot { get; init; }

    /// <summary>Reads the information of a file. Usually only its first bytes are read.</summary>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not read the file.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, or has something that is not supported.</exception>
    public static BitmapInfo Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        return Read(stream);
    }

    /// <summary>Reads the information of an image from a stream.</summary>
    /// <param name="stream">The stream, from its current position on. It stays open. Reading ahead can move its position past the image.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="IOException">The stream cannot be read.</exception>
    /// <exception cref="BitmapDecodeException">The file is no image, is damaged, or has something that is not supported.</exception>
    public static BitmapInfo Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        // The size comes early, but the profile and the thumbnail of a photo can come before it.
        var data = new byte[4096];
        var length = 0;
        while (true)
        {
            var count = stream.ReadAtLeast(data.AsSpan(length), data.Length - length, throwOnEndOfStream: false);
            length += count;
            var isEnd = length < data.Length;
            if (TryReadPrefix(data.AsSpan(0, length), out var info))
            {
                return info;
            }
            if (isEnd || length >= MaxLength)
            {
                throw Incomplete();
            }
            Array.Resize(ref data, (int)Math.Min(MaxLength, length * 4L));
        }
    }

    /// <summary>Reads the information of a file in memory.</summary>
    /// <param name="data">The file, or enough of its start.</param>
    /// <exception cref="BitmapDecodeException">
    /// The file is no image, is damaged, has something that is not supported, or the data ends too early.
    /// </exception>
    public static BitmapInfo Read(ReadOnlySpan<byte> data) => TryReadPrefix(data, out var info) ? info : throw Incomplete();

    /// <summary>Reads the information of a file in memory without throwing on unknown, damaged, unsupported, or incomplete data.</summary>
    /// <param name="data">The file, or enough of its start.</param>
    /// <param name="info">The information when the method returns <see langword="true"/>, or <see langword="null"/> on failure.</param>
    /// <returns><see langword="true"/> if the header was read; <see langword="false"/> if the data is not a supported image, is damaged, or ends too early.</returns>
    /// <remarks>A file that cannot be read still costs an exception internally.</remarks>
    public static bool TryRead(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info)
    {
        try
        {
            if (TryReadPrefix(data, out info))
            {
                return true;
            }
            info = null;
            return false;
        }
        catch (BitmapDecodeException)
        {
            info = null;
            return false;
        }
    }

    /// <summary>Gets the same for an image that is in an icon file.</summary>
    internal BitmapInfo ForIcon(IBitmapCodec codec, Point32? hotSpot) => new()
    {
        Codec = codec,
        StoredSize = StoredSize,
        Orientation = Orientation,
        BitsPerColor = BitsPerColor,
        HasAlpha = HasAlpha,
        IsGray = IsGray,
        Profile = Profile,
        Density = Density,
        NaturalSize = NaturalSize,
        HasGainMap = HasGainMap,
        PeakLuminance = PeakLuminance,
        HotSpot = hotSpot,
    };

    // Nothing that comes before the size is so large in a sound file.
    private const int MaxLength = 64 << 20;

    private static bool TryReadPrefix(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info) => BitmapCodecs.FindOrThrow(data).TryReadInfo(data, out info);

    internal static BitmapDecodeException Incomplete() => new(BitmapDecodeError.Damaged, "The file ends before the size of its image is known.");
}
