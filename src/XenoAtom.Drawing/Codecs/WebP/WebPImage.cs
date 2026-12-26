// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.WebP;

/// <summary>Where the parts of an image or of a frame are in a WebP file.</summary>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct WebPImage
{
    public Size32 Size { get; private init; }

    /// <summary>Gets whether the image has the lossless format VP8L, and not the lossy one VP8.</summary>
    public bool IsLossless { get; private init; }

    /// <summary>Gets whether a pixel can be transparent.</summary>
    public bool HasAlpha { get; private init; }

    /// <summary>Gets the position of the pixels.</summary>
    public int DataStart { get; private init; }

    /// <summary>Gets the number of bytes that the pixels have. The file can end before them.</summary>
    public int DataLength { get; private init; }

    /// <summary>Gets the position of the alpha of a lossy image, or 0 if it has none.</summary>
    public int AlphaStart { get; private init; }

    /// <summary>Gets the number of bytes that this alpha has. All of them have arrived.</summary>
    public int AlphaLength { get; private init; }

    /// <summary>Finds an image, and reads its size.</summary>
    /// <param name="data">The file, as far as it has arrived.</param>
    /// <param name="position">The position of its first chunk. Others that do not belong to it can come before the pixels.</param>
    /// <param name="end">The position before which it ends.</param>
    /// <param name="image">The result.</param>
    /// <returns><c>false</c> if more of the file is needed.</returns>
    /// <exception cref="BitmapDecodeException">There is no image, or its first bytes are damaged.</exception>
    public static bool TryRead(ReadOnlySpan<byte> data, int position, int end, out WebPImage image)
    {
        image = default;
        var (alphaStart, alphaLength) = (0, 0);
        while (true)
        {
            if (end - position < WebPHeader.ChunkHeaderLength)
            {
                throw WebPHeader.Damaged("A frame has no image.");
            }
            if (!WebPHeader.TryReadChunk(data, position, out var type, out var length))
            {
                return false;
            }

            var start = position + WebPHeader.ChunkHeaderLength;
            length = Math.Min(length, end - start);
            if (type is WebPHeader.VP8 or WebPHeader.VP8L)
            {
                var isLossless = type == WebPHeader.VP8L;
                var content = data.Slice(start, Math.Min(length, data.Length - start));
                var hasAlpha = alphaStart > 0;
                if (!(isLossless ? Vp8LDecoder.TryReadSize(content, out var size, out hasAlpha) : Vp8Header.TryReadSize(content, out size)))
                {
                    return content.Length < length ? false : throw WebPHeader.Damaged("Its image ends before its pixels.");
                }
                image = new()
                {
                    Size = size,
                    IsLossless = isLossless,
                    HasAlpha = hasAlpha,
                    DataStart = start,
                    DataLength = length,
                    AlphaStart = isLossless ? 0 : alphaStart,
                    AlphaLength = isLossless ? 0 : alphaLength,
                };
                return true;
            }

            if (length > data.Length - start)
            {
                return false;
            }
            if (type == WebPHeader.ALPH)
            {
                (alphaStart, alphaLength) = (start, length);
            }
            position = WebPHeader.GetNextPosition(start, length);
        }
    }
}
