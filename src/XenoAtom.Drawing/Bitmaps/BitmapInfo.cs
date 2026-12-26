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

    /// <summary>Gets what the numbers of the file mean as colors. Decoding converts them to sRGB, or to linear light with its primaries.</summary>
    /// <value>The default is <see cref="ColorProfile.Srgb"/>, also for a file that says nothing.</value>
    public ColorProfile Profile { get; init; } = ColorProfile.Srgb;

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
            if (TryRead(data.AsSpan(0, length), out var info))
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
    public static BitmapInfo Read(ReadOnlySpan<byte> data) => TryRead(data, out var info) ? info : throw Incomplete();

    // Nothing that comes before the size is so large in a sound file.
    private const int MaxLength = 64 << 20;

    private static bool TryRead(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info) => BitmapCodecs.FindOrThrow(data).TryReadInfo(data, out info);

    internal static BitmapDecodeException Incomplete() => new(BitmapDecodeError.Damaged, "The file ends before the size of its image is known.");
}
