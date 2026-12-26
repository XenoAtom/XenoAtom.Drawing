// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Collections.Immutable;
using XenoAtom.Drawing.Codecs.Bmp;
using XenoAtom.Drawing.Codecs.Gif;
using XenoAtom.Drawing.Codecs.Ico;
using XenoAtom.Drawing.Codecs.Jpeg;
using XenoAtom.Drawing.Codecs.Png;
using XenoAtom.Drawing.Codecs.WebP;

namespace XenoAtom.Drawing;

/// <summary>The image formats that <see cref="Bitmap"/> can read and write.</summary>
public static class BitmapCodecs
{
    /// <summary>The number of bytes from which a codec has to know its files.</summary>
    internal const int HeaderLength = 64;

    private static ImmutableArray<IBitmapCodec> s_all = [PngCodec.Instance, JpegCodec.Instance, WebPCodec.Instance, GifCodec.Instance, BmpCodec.Instance, IcoCodec.Instance];

    /// <summary>Gets the codec for PNG.</summary>
    public static IBitmapCodec Png => PngCodec.Instance;

    /// <summary>Gets the codec for JPEG.</summary>
    public static IBitmapCodec Jpeg => JpegCodec.Instance;

    /// <summary>Gets the codec for WebP, which only reads.</summary>
    public static IBitmapCodec WebP => WebPCodec.Instance;

    /// <summary>Gets the codec for GIF, which only reads.</summary>
    public static IBitmapCodec Gif => GifCodec.Instance;

    /// <summary>Gets the codec for BMP, which only reads.</summary>
    public static IBitmapCodec Bmp => BmpCodec.Instance;

    /// <summary>
    /// Gets the codec for ICO and CUR, the files of icons and mouse cursors, which only reads. Such a file has the same image in several sizes.
    /// <see cref="BitmapDecodeOptions.MinSize"/> chooses the smallest one that is enough, and without it, the largest one is taken.
    /// </summary>
    public static IBitmapCodec Ico => IcoCodec.Instance;

    /// <summary>Gets all codecs, in the order in which they are asked: the ones registered last come first.</summary>
    public static ImmutableArray<IBitmapCodec> All => s_all;

    /// <summary>Adds a codec for the whole process.</summary>
    /// <param name="codec">
    /// The codec. It is asked before all that are already there, so it can also replace one of them. Nothing happens if it is
    /// already registered.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="codec"/> is null.</exception>
    public static void Register(IBitmapCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        ImmutableInterlocked.Update(ref s_all, static (all, codec) => all.Contains(codec) ? all : all.Insert(0, codec), codec);
    }

    /// <summary>Finds the codec for a file from its first bytes, not from its name.</summary>
    /// <param name="data">The file, or at least its first 64 bytes if it has so many.</param>
    /// <returns>The codec, or <c>null</c> if none knows them.</returns>
    public static IBitmapCodec? Find(ReadOnlySpan<byte> data)
    {
        var header = data[..Math.Min(data.Length, HeaderLength)];
        foreach (var codec in s_all)
        {
            if (codec.CanDecode(header))
            {
                return codec;
            }
        }
        return null;
    }

    /// <summary>Finds the codec that writes files with an extension.</summary>
    /// <param name="path">The path or the name of a file, such as <c>picture.png</c>.</param>
    /// <returns>The codec, or <c>null</c> if none writes such files.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public static IBitmapCodec? FindEncoder(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var extension = Path.GetExtension(path.AsSpan());
        foreach (var codec in s_all)
        {
            if (!codec.CanEncode)
            {
                continue;
            }
            foreach (var other in codec.FileExtensions)
            {
                if (extension.Equals(other, StringComparison.OrdinalIgnoreCase))
                {
                    return codec;
                }
            }
        }
        return null;
    }

    internal static IBitmapCodec FindOrThrow(ReadOnlySpan<byte> data)
        => Find(data) ?? throw new BitmapDecodeException(BitmapDecodeError.UnknownFormat, data.IsEmpty ? "The file is empty." : "The first bytes are not those of an image format that is known.");
}
