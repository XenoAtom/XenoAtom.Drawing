// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Everything in a PNG file that comes before the pixels, checked.</summary>
internal sealed class PngHeader
{
    public const uint IDAT = 0x49444154;
    public const uint IEND = 0x49454E44;
    public const uint fcTL = 0x6663544C;
    public const uint fdAT = 0x66644154;

    private const uint IHDR = 0x49484452;
    private const uint PLTE = 0x504C5445;
    private const uint acTL = 0x6163544C;
    private const uint tRNS = 0x74524E53;
    private const uint eXIf = 0x65584966;
    private const uint pHYs = 0x70485973;
    private const uint cICP = 0x63494350;
    private const uint cLLI = 0x634C4C49; // PNG Third Edition §11.3.3.7 (Content Light Level Information)
    private const uint cLLi = 0x634C4C69; // Early draft name of cLLI
    private const uint mDCV = 0x6D444356; // PNG Third Edition §11.3.3.6 (Mastering Display Color Volume)
    private const uint mDCv = 0x6D444376; // Early draft name of mDCV
    private const uint iCCP = 0x69434350;
    private const uint sRGB = 0x73524742;
    private const uint gAMA = 0x67414D41;
    private const uint cHRM = 0x6348524D;

    // Where the next chunk starts
    private int _position = Signature.Length;

    // What each chunk about colors says.
    private ColorProfile? _cicpProfile;
    private ColorProfile? _iccProfile;
    private ColorProfile? _srgbProfile;
    private double? _gamma;
    private ColorSpaceMatrix? _primaries;
    private double? _maxContentLightLevel;
    private double? _maxMasteringLuminance;

    public static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public Size32 Size { get; private set; }

    /// <summary>Gets the number of bits of a sample, or of an index into the palette.</summary>
    public int BitDepth { get; private set; }

    public PngColorType ColorType { get; private set; }

    public bool IsInterlaced { get; private set; }

    /// <summary>Gets the 256 colors of the palette as RGBA. Those that the file does not have are opaque black.</summary>
    public byte[]? Palette { get; private set; }

    /// <summary>Gets the one color that is transparent, as gray in the first number or as red, green and blue.</summary>
    public (ushort Red, ushort Green, ushort Blue)? TransparentColor { get; private set; }

    /// <summary>Gets whether a pixel can be transparent.</summary>
    public bool HasAlpha { get; private set; }

    public ExifData Exif { get; private set; } = ExifData.None;

    /// <summary>Gets the pixels per inch, if a chunk of the format has them.</summary>
    public SizeF64? Density { get; private set; }

    /// <summary>
    /// Gets the content peak luminance in candelas per square meter from <c>cLLI</c> if greater than 0, else <c>mDCV</c> if greater than 0.
    /// </summary>
    public double? PeakLuminance => _maxContentLightLevel ?? _maxMasteringLuminance;

    /// <summary>
    /// Gets what the colors mean. Several chunks can tell it. The one that wins is the first one here that can be converted: cICP, iCCP, sRGB,
    /// and then gAMA with cHRM.
    /// </summary>
    public ColorProfile Profile
    {
        get
        {
            ColorProfile?[] profiles = [_cicpProfile, _iccProfile?.ForImage(ColorType is PngColorType.Gray or PngColorType.GrayAlpha ? ColorModel.Gray : ColorModel.Rgb), _srgbProfile, CreateGammaProfile()];
            return Array.Find(profiles, static profile => profile is { IsSupported: true }) ?? Array.Find(profiles, static profile => profile is not null) ?? ColorProfile.Srgb;
        }
    }

    /// <summary>Gets the position of the first chunk with pixels.</summary>
    public int DataStart { get; private set; }

    /// <summary>Gets how often the frames are played, where 0 means for ever. It is <c>null</c> if the file does not promise any.</summary>
    public int? PlayCount { get; private set; }

    /// <summary>
    /// Gets the position of the chunk which says that the image of the file is also the first frame. It is 0 if there is none: programs that know no
    /// animations show this image, and all others the frames after it.
    /// </summary>
    public int FrameStart { get; private set; }

    /// <summary>Gets the number of samples of a pixel in the file.</summary>
    public int Channels => ColorType switch
    {
        PngColorType.Rgb => 3,
        PngColorType.GrayAlpha => 2,
        PngColorType.Rgba => 4,
        _ => 1,
    };

    /// <summary>Gets the number of bytes of a row in the file, without the byte that names its filter.</summary>
    public int GetRowLength(int width) => (int)(((long)width * Channels * BitDepth + 7) / 8);

    /// <summary>Reads all chunks before the pixels.</summary>
    /// <param name="data">The whole file.</param>
    /// <exception cref="BitmapDecodeException">The file is damaged, or needs something that does not exist.</exception>
    public static PngHeader Read(ReadOnlySpan<byte> data) => TryRead(data, out var header) ? header : throw Damaged("It ends before its pixels.");

    /// <summary>Reads all chunks before the pixels.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <param name="header">The result.</param>
    /// <returns><c>false</c> if the data ends before the pixels start.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged, or needs something that does not exist.</exception>
    public static bool TryRead(ReadOnlySpan<byte> data, [NotNullWhen(true)] out PngHeader? header)
    {
        var result = new PngHeader();
        header = result.TryReadMore(data) ? result : null;
        return header is not null;
    }

    /// <summary>Reads the chunks before the pixels that have arrived since the last call.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <returns><c>false</c> if the data ends before the pixels start. Call it again with more.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged, or needs something that does not exist.</exception>
    public bool TryReadMore(ReadOnlySpan<byte> data)
    {
        if (data.Length < Signature.Length)
        {
            return false;
        }
        if (!data.StartsWith(Signature))
        {
            throw Damaged("The first bytes are not those of a PNG file.");
        }

        while (true)
        {
            var isFirst = _position == Signature.Length;
            var isComplete = TryReadChunk(data, _position, out var type, out var content);
            if (type == IDAT && !isFirst)
            {
                // Its content is not needed here. It can be the whole rest of the file.
                if (ColorType == PngColorType.Palette && Palette is null)
                {
                    throw Damaged("The palette is missing.");
                }
                DataStart = _position;
                return true;
            }
            if (!isComplete)
            {
                return false;
            }
            if (isFirst && type != IHDR)
            {
                throw Damaged("The file does not start with its header, the chunk IHDR.");
            }
            if (type == IEND)
            {
                throw Damaged("The file has no pixels: the chunk IDAT is missing.");
            }

            // An uppercase first letter marks a chunk without which the image cannot be shown.
            var isValid = IsChecksumRight(data, _position, content.Length);
            var isCritical = (type & 0x20000000) == 0;
            if (isValid)
            {
                ReadChunk(type, content, isCritical, isFirst);
            }
            else if (isCritical)
            {
                throw Damaged($"The checksum of the chunk {GetName(type)} is wrong.");
            }
            _position += content.Length + 12;
        }
    }

    /// <summary>Goes over the chunks with pixels, which follow each other.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <param name="position">The position of the first of them. It gets the one of the first chunk that has not arrived completely, or is another one.</param>
    /// <param name="length">The number of their bytes that have arrived is added to it.</param>
    /// <returns>Whether another chunk follows, so that all pixels are there.</returns>
    public static bool SkipPixels(ReadOnlySpan<byte> data, ref int position, ref long length)
    {
        while (data.Length - position >= 8)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(data[(position + 4)..]) != IDAT)
            {
                return true;
            }
            var chunkLength = BinaryPrimitives.ReadUInt32BigEndian(data[position..]);
            var end = position + 12L + chunkLength;
            if (end > data.Length)
            {
                length += Math.Min(chunkLength, data.Length - position - 8);
                return false;
            }
            length += chunkLength;
            position = (int)end;
        }
        return false;
    }

    /// <summary>Gets the type of a chunk whose first 8 bytes have arrived.</summary>
    public static uint GetType(ReadOnlySpan<byte> data, int position) => BinaryPrimitives.ReadUInt32BigEndian(data[(position + 4)..]);

    /// <summary>Gets the length of the content of a chunk whose first 8 bytes have arrived.</summary>
    /// <exception cref="BitmapDecodeException">No chunk can have its length.</exception>
    public static int GetLength(ReadOnlySpan<byte> data, int position)
    {
        var length = BinaryPrimitives.ReadInt32BigEndian(data[position..]);
        return length >= 0 ? length : throw TooLong(GetType(data, position));
    }

    /// <summary>Compares the checksum of a chunk that has arrived completely.</summary>
    public static bool IsChecksumRight(ReadOnlySpan<byte> data, int position, int length)
        => Crc32.Compute(data.Slice(position + 4, length + 4)) == BinaryPrimitives.ReadUInt32BigEndian(data[(position + 8 + length)..]);

    public static BitmapDecodeException Damaged(string message, Exception? innerException = null) => new(BitmapDecodeError.Damaged, $"The PNG file is damaged. {message}", innerException);

    private static BitmapDecodeException TooLong(uint type) => Damaged($"The chunk {GetName(type)} has a length that no chunk can have.");

    // Returns false if the chunk is not complete. Its type is 0 if not even that is there.
    private static bool TryReadChunk(ReadOnlySpan<byte> data, int position, out uint type, out ReadOnlySpan<byte> content)
    {
        type = 0;
        content = default;
        var rest = data[Math.Min(position, data.Length)..];
        if (rest.Length < 8)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(rest);
        type = BinaryPrimitives.ReadUInt32BigEndian(rest[4..]);
        if (length > int.MaxValue)
        {
            throw TooLong(type);
        }
        if (length + 12L > rest.Length)
        {
            return false;
        }
        content = rest.Slice(8, (int)length);
        return true;
    }

    private void ReadChunk(uint type, ReadOnlySpan<byte> content, bool isCritical, bool isFirst)
    {
        switch (type)
        {
            case IHDR:
                if (!isFirst)
                {
                    throw Damaged("It has two headers.");
                }
                ReadImageHeader(content);
                break;
            case PLTE:
                ReadPalette(content);
                break;
            case tRNS:
                ReadTransparency(content);
                break;
            case acTL when content.Length == 8 && BinaryPrimitives.ReadUInt32BigEndian(content) > 0:
                PlayCount = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(content[4..]), int.MaxValue);
                break;
            case fcTL:
                FrameStart = _position;
                break;
            case eXIf:
                Exif = ExifData.Read(content);
                break;
            case pHYs when content.Length == 9 && content[8] == 1:
                // Pixels per meter
                var (x, y) = (BinaryPrimitives.ReadUInt32BigEndian(content), BinaryPrimitives.ReadUInt32BigEndian(content[4..]));
                Density = x > 0 && y > 0 ? new SizeF64(x * 0.0254, y * 0.0254) : null;
                break;
            case cICP when content.Length == 4:
                // The colors are always red, green and blue, and use all values. Anything else is for video.
                _cicpProfile = content[2] == 0 && content[3] == 1 ? ColorProfile.FromCicp(content[0], content[1])
                    : ColorProfile.CreateUnsupported($"H.273 matrix {content[2]}, range {content[3]}");
                break;
            case cLLI or cLLi when content.Length == 8:
                // PNG Third Edition §11.3.3.7: MaxCLL in units of 0.0001 cd/m²; 0 means unspecified.
                if (BinaryPrimitives.ReadUInt32BigEndian(content) is > 0 and var maxCll && (type == cLLI || _maxContentLightLevel is null))
                {
                    _maxContentLightLevel = maxCll / 10_000.0;
                }
                break;
            case mDCV or mDCv when content.Length == 24:
                // PNG Third Edition §11.3.3.6: 16 bytes primaries + white point, then max mastering luminance in 0.0001 cd/m².
                if (BinaryPrimitives.ReadUInt32BigEndian(content[16..]) is > 0 and var maxMastering && (type == mDCV || _maxMasteringLuminance is null))
                {
                    _maxMasteringLuminance = maxMastering / 10_000.0;
                }
                break;
            case iCCP when _iccProfile is null:
                // The format allows only one. A small file with many large ones would take long.
                _iccProfile = ReadIccProfile(content);
                break;
            case sRGB:
                _srgbProfile = ColorProfile.Srgb;
                break;
            case gAMA when content.Length == 4 && BinaryPrimitives.ReadUInt32BigEndian(content) is > 0 and var gamma:
                _gamma = 100_000.0 / gamma;
                break;
            case cHRM when content.Length == 32:
                _primaries = ReadPrimaries(content);
                break;
            default:
                if (isCritical)
                {
                    throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The PNG file needs the chunk {GetName(type)}, which is not known.");
                }
                break;
        }
    }

    private void ReadImageHeader(ReadOnlySpan<byte> content)
    {
        if (content.Length != 13)
        {
            throw Damaged("Its header has a wrong length.");
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(content);
        var height = BinaryPrimitives.ReadInt32BigEndian(content[4..]);
        if (width <= 0 || height <= 0)
        {
            throw Damaged("Its width or its height is not positive.");
        }

        Size = new(width, height);
        BitDepth = content[8];
        ColorType = (PngColorType)content[9];
        var isValid = ColorType switch
        {
            PngColorType.Gray => BitDepth is 1 or 2 or 4 or 8 or 16,
            PngColorType.Palette => BitDepth is 1 or 2 or 4 or 8,
            PngColorType.Rgb or PngColorType.GrayAlpha or PngColorType.Rgba => BitDepth is 8 or 16,
            _ => false,
        };
        if (!isValid)
        {
            throw Damaged($"Samples with {BitDepth} bits do not exist for the color type {(int)ColorType}.");
        }
        if (content[10] != 0 || content[11] != 0 || content[12] > 1)
        {
            throw Damaged("Its header names a compression, a filter or an interlacing that does not exist.");
        }
        IsInterlaced = content[12] == 1;
        HasAlpha = ColorType is PngColorType.GrayAlpha or PngColorType.Rgba;
    }

    private void ReadPalette(ReadOnlySpan<byte> content)
    {
        // For colors, it is only a suggestion for screens with few colors. Gray must not have one, but some files do.
        if (ColorType != PngColorType.Palette)
        {
            return;
        }
        if (Palette is not null || content.Length == 0 || content.Length % 3 != 0 || content.Length > 3 << BitDepth)
        {
            throw Damaged("Its palette is not valid.");
        }

        // An index can be larger than the palette in a file that is wrong, but never larger than this array.
        Palette = new byte[256 * 4];
        PixelKernels.FillAlpha(Palette, BitmapFormat.Rgba8Srgb);
        PixelKernels.Rgb8ToRgba8(content, Palette);
    }

    private void ReadTransparency(ReadOnlySpan<byte> content)
    {
        switch (ColorType)
        {
            case PngColorType.Gray when content.Length == 2:
                TransparentColor = (BinaryPrimitives.ReadUInt16BigEndian(content), 0, 0);
                HasAlpha = true;
                break;
            case PngColorType.Rgb when content.Length == 6:
                TransparentColor = (BinaryPrimitives.ReadUInt16BigEndian(content), BinaryPrimitives.ReadUInt16BigEndian(content[2..]), BinaryPrimitives.ReadUInt16BigEndian(content[4..]));
                HasAlpha = true;
                break;
            case PngColorType.Palette when Palette is not null && content.Length is > 0 and <= 256:
                for (var i = 0; i < content.Length; i++)
                {
                    Palette[i * 4 + 3] = content[i];
                }
                HasAlpha = true;
                break;
        }

        // Anything else is wrong, but the image can be shown without it.
    }

    private ColorProfile? CreateGammaProfile()
    {
        if (_gamma is null && _primaries is null)
        {
            return null;
        }
        var curve = _gamma is { } gamma ? ToneCurve.CreateGamma(gamma) : ToneCurve.Srgb;
        var name = (_gamma is null ? "sRGB" : string.Create(CultureInfo.InvariantCulture, $"Gamma {_gamma:0.###}")) + (_primaries is { IsCloseToIdentity: false } ? " with other primaries" : "");
        return ColorProfile.Create(name, [curve, curve, curve], _primaries);
    }

    // The chromaticities of white, red, green and blue. Without sense, they count as if they were not there.
    private static ColorSpaceMatrix? ReadPrimaries(ReadOnlySpan<byte> content)
    {
        var matrix = ColorSpaceMatrix.ToSrgb(Read(content), Read(content[8..]), Read(content[16..]), Read(content[24..]));
        return matrix.IsUsable ? matrix : null;

        static (double X, double Y) Read(ReadOnlySpan<byte> content)
            => (BinaryPrimitives.ReadInt32BigEndian(content) / 100_000.0, BinaryPrimitives.ReadInt32BigEndian(content[4..]) / 100_000.0);
    }

    // A name that ends with a 0, the method of the compression, which is always 0, and the compressed profile.
    private static ColorProfile ReadIccProfile(ReadOnlySpan<byte> content)
    {
        var end = content.IndexOf((byte)0);
        if (end >= 0 && end + 2 < content.Length && content[end + 1] == 0)
        {
            try
            {
                using var stream = new ZLibStream(new MemoryStream(content[(end + 2)..].ToArray()), CompressionMode.Decompress);
                var profile = new MemoryStream();
                Span<byte> buffer = stackalloc byte[4096];
                while (stream.Read(buffer) is > 0 and var count)
                {
                    if (profile.Length + count > IccReader.MaxLength)
                    {
                        return IccReader.CreateTooLong();
                    }
                    profile.Write(buffer[..count]);
                }
                return ColorProfile.FromIcc(profile.GetBuffer().AsSpan(0, (int)profile.Length));
            }
            catch (Exception e) when (e is InvalidDataException or IOException)
            {
                // It counts as a damaged profile.
            }
        }
        return ColorProfile.FromIcc(default);
    }

    /// <summary>Gets the four letters of a type for a message.</summary>
    public static string GetName(uint type)
    {
        Span<byte> name = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(name, type);
        foreach (var letter in name)
        {
            if (!char.IsAsciiLetter((char)letter))
            {
                return $"0x{type:X8}";
            }
        }
        return Encoding.ASCII.GetString(name);
    }
}
