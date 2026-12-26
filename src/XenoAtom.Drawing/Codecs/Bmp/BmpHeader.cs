// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Codecs.Bmp;

/// <summary>Everything in a BMP file that comes before the pixels, checked. An image in an icon file has the same without the first 14 bytes.</summary>
internal sealed class BmpHeader
{
    /// <summary>The number of bytes in front of the header of the image.</summary>
    public const int FileHeaderLength = 14;

    // The lengths of the headers: the first one of all, that of OS/2 with everything, and those of Windows
    private const int CoreLength = 12;
    private const int Os2Length = 64;
    private const int InfoLength = 40;
    private const int ColorMasksLength = 52;
    private const int AlphaMaskLength = 56;
    private const int Version4Length = 108;
    private const int Version5Length = 124;

    // More than any usual ICC profile has, also one with large tables
    private const int MaxProfileLength = 8 << 20;

    public Size32 Size { get; private set; }

    /// <summary>Gets whether the last row of the image is the first one in the file, as usual.</summary>
    public bool IsBottomUp { get; private set; }

    /// <summary>Gets the number of bits of a pixel: 1, 2, 4, 8, 16, 24 or 32.</summary>
    public int BitCount { get; private set; }

    public BmpCompression Compression { get; private set; }

    /// <summary>Gets 256 colors as red, green, blue and alpha, for pixels with 8 bits and less. Those that the file does not have are black.</summary>
    public uint[]? Palette { get; private set; }

    /// <summary>Gets which bits of a pixel are red, green, blue and alpha, for pixels with 16 and 32 bits.</summary>
    public (uint Red, uint Green, uint Blue, uint Alpha) Masks { get; private set; }

    /// <summary>Gets the position of the first row.</summary>
    public int DataStart { get; private set; }

    /// <summary>Gets whether it is an image of an icon, whose alpha comes from a mask after the pixels.</summary>
    public bool IsIcon { get; private set; }

    public ColorProfile Profile { get; private set; } = ColorProfile.Srgb;

    /// <summary>Gets the pixels per inch, if the file has them.</summary>
    public SizeF64? Density { get; private set; }

    /// <summary>Gets whether pixels can be transparent.</summary>
    public bool HasAlpha => IsIcon || Compression == BmpCompression.Runs || Masks.Alpha != 0;

    /// <summary>Gets the number of bytes of a row in the file, which is a multiple of 4.</summary>
    public long Stride => ((long)Size.Width * BitCount + 31) / 32 * 4;

    /// <summary>Gets the number of bits of the color that has the most.</summary>
    public int BitsPerColor => BitCount is 16 or 32 ? Math.Max(BitOperations.PopCount(Masks.Red), Math.Max(BitOperations.PopCount(Masks.Green), BitOperations.PopCount(Masks.Blue))) : 8;

    /// <summary>Gets whether data can be a BMP file.</summary>
    /// <param name="data">The first bytes of a file.</param>
    public static bool HasSignature(ReadOnlySpan<byte> data)
        => data.StartsWith("BM"u8) && (data.Length < FileHeaderLength + 4 || IsLength(BinaryPrimitives.ReadInt32LittleEndian(data[FileHeaderLength..])));

    public static BitmapDecodeException Damaged(string message) => new(BitmapDecodeError.Damaged, $"The BMP image is damaged. {message}");

    /// <summary>Reads the start of a file.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <param name="header">The result.</param>
    /// <returns><c>false</c> if the data ends too early.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged, or has something that is not supported.</exception>
    public static bool TryRead(ReadOnlySpan<byte> data, bool isComplete, [NotNullWhen(true)] out BmpHeader? header)
    {
        header = null;
        if (data.Length < 2)
        {
            return false;
        }
        if (!data.StartsWith("BM"u8))
        {
            throw Damaged("The first bytes are not those of a BMP file.");
        }
        return data.Length >= FileHeaderLength && TryRead(data, FileHeaderLength, BinaryPrimitives.ReadUInt32LittleEndian(data[10..]), isIcon: false, isComplete, out header);
    }

    /// <summary>Reads the header of an image in an icon file, which has the double height: its pixels, and a mask.</summary>
    /// <param name="data">The image, or its start.</param>
    /// <param name="header">The result.</param>
    /// <inheritdoc cref="TryRead(ReadOnlySpan{byte}, bool, out BmpHeader?)" path="/returns|/exception" />
    public static bool TryReadIcon(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BmpHeader? header) => TryRead(data, 0, 0, isIcon: true, isComplete: false, out header);

    private static bool IsLength(int length) => length is CoreLength or >= 16 and <= Os2Length or Version4Length or Version5Length;

    private static bool TryRead(ReadOnlySpan<byte> data, int start, uint dataStart, bool isIcon, bool isComplete, [NotNullWhen(true)] out BmpHeader? header)
    {
        header = null;
        if (data.Length < start + 4)
        {
            return false;
        }
        var length = BinaryPrimitives.ReadInt32LittleEndian(data[start..]);
        if (!IsLength(length))
        {
            throw Damaged($"Its header has {length} bytes, which none has.");
        }
        if (data.Length < start + length)
        {
            return false;
        }

        // Fields that a short header leaves out are 0.
        Span<byte> fields = stackalloc byte[Version5Length];
        fields.Clear();
        data.Slice(start, length).CopyTo(fields);
        var result = new BmpHeader { IsIcon = isIcon };
        var isCore = length == CoreLength;
        var (width, height) = isCore
            ? (BinaryPrimitives.ReadUInt16LittleEndian(fields[4..]), BinaryPrimitives.ReadUInt16LittleEndian(fields[6..]))
            : (BinaryPrimitives.ReadInt32LittleEndian(fields[4..]), BinaryPrimitives.ReadInt32LittleEndian(fields[8..]));
        result.IsBottomUp = height > 0;
        height = height == int.MinValue ? 0 : Math.Abs(height) / (isIcon ? 2 : 1);
        if (width <= 0 || height == 0)
        {
            throw Damaged("Its width or its height is not valid.");
        }
        result.Size = new(width, height);
        result.BitCount = BinaryPrimitives.ReadUInt16LittleEndian(fields[(isCore ? 10 : 14)..]);

        // The masks follow after a header that has no place for them.
        var position = start + length;
        var compression = isCore ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(fields[16..]);
        var isOs2 = length is >= 16 and <= Os2Length and not (InfoLength or ColorMasksLength or AlphaMaskLength);
        var masks = fields[InfoLength..];
        if (compression is 3 or 6 && !isOs2 && length == InfoLength)
        {
            var masksLength = compression == 3 ? 12 : 16;
            if (data.Length < position + masksLength)
            {
                return false;
            }
            data.Slice(position, masksLength).CopyTo(masks);
            position += masksLength;
        }
        result.ReadCompression(compression, isOs2, masks, hasAlphaMask: length >= AlphaMaskLength && !isOs2 || compression == 6);

        if (result.BitCount <= 8)
        {
            var isRead = result.TryReadPalette(data, position, dataStart, entryLength: isCore ? 3 : 4, BinaryPrimitives.ReadUInt32LittleEndian(fields[32..]), out position);
            if (!isRead)
            {
                return false;
            }
        }

        // Some files say 0, or something else that cannot be true.
        if (dataStart > int.MaxValue)
        {
            throw Damaged("Its pixels are outside of the file.");
        }
        result.DataStart = Math.Max(position, (int)dataStart);
        if (length >= InfoLength && !isIcon)
        {
            var (x, y) = (BinaryPrimitives.ReadInt32LittleEndian(fields[24..]), BinaryPrimitives.ReadInt32LittleEndian(fields[28..]));
            result.Density = x > 0 && y > 0 ? new SizeF64(x * 0.0254, y * 0.0254) : null;
        }
        if (length >= Version4Length && !result.TryReadProfile(data, start, fields[..length], isComplete))
        {
            return false;
        }
        header = result;
        return true;
    }

    private void ReadCompression(uint compression, bool isOs2, ReadOnlySpan<byte> masks, bool hasAlphaMask)
    {
        var isValid = (compression, BitCount) switch
        {
            (0, 1 or 2 or 4 or 8 or 16 or 24 or 32) => true,
            (1, 8) or (2, 4) => true,
            (3 or 6, 16 or 32) => !isOs2,
            (4, 24) => isOs2,
            _ => false,
        };
        if (!isValid || IsIcon && compression is 1 or 2 or 4)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The BMP image has {BitCount} bits for a pixel and the compression {compression}, which is not supported.");
        }

        Compression = compression is 1 or 2 or 4 ? BmpCompression.Runs : BmpCompression.None;
        if (BitCount is 16 or 32)
        {
            Masks = compression == 0 ? BitCount == 16 ? (0x7C00u, 0x3E0u, 0x1Fu, 0u) : (0xFF0000u, 0xFF00u, 0xFFu, 0u)
                : (ReadMask(masks), ReadMask(masks[4..]), ReadMask(masks[8..]), hasAlphaMask ? ReadMask(masks[12..]) : 0);
            if ((Masks.Red & Masks.Green | (Masks.Red | Masks.Green) & Masks.Blue | (Masks.Red | Masks.Green | Masks.Blue) & Masks.Alpha) != 0)
            {
                throw Damaged("Its colors share some of their bits.");
            }
        }
    }

    // The bits of a color are side by side.
    private uint ReadMask(ReadOnlySpan<byte> data)
    {
        var mask = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (BitCount == 16)
        {
            mask &= 0xFFFF;
        }
        var bits = mask >> BitOperations.TrailingZeroCount(mask);
        return mask == 0 || (bits & bits + 1) == 0 ? mask : throw Damaged("The bits of a color are not side by side.");
    }

    // The number of colors can be wrong. The pixels begin after the last one.
    private bool TryReadPalette(ReadOnlySpan<byte> data, int start, uint dataStart, int entryLength, uint count, out int end)
    {
        count = count == 0 ? 1u << BitCount : Math.Min(count, 256);
        if (dataStart > start)
        {
            count = Math.Min(count, (dataStart - (uint)start) / (uint)entryLength);
        }
        end = start + (int)count * entryLength;
        if (data.Length < end)
        {
            return false;
        }

        Palette = new uint[256];
        Palette.AsSpan().Fill(0xFF000000);
        var colors = MemoryMarshal.AsBytes(Palette.AsSpan());
        for (var i = 0; i < (int)count; i++)
        {
            var color = data.Slice(start + i * entryLength, 3);
            (colors[i * 4], colors[i * 4 + 1], colors[i * 4 + 2]) = (color[2], color[1], color[0]);
        }
        return true;
    }

    // The profile usually comes after the pixels. Returns false if it has not arrived.
    private bool TryReadProfile(ReadOnlySpan<byte> data, int start, ReadOnlySpan<byte> fields, bool isComplete)
    {
        switch (BinaryPrimitives.ReadUInt32LittleEndian(fields[56..]))
        {
            case 0:
                Profile = ReadCalibratedProfile(fields[60..]) ?? ColorProfile.Srgb;
                break;
            case 0x4D424544 when fields.Length >= Version5Length:
                var position = start + (long)BinaryPrimitives.ReadUInt32LittleEndian(fields[112..]);
                var length = BinaryPrimitives.ReadUInt32LittleEndian(fields[116..]);
                if (length > MaxProfileLength)
                {
                    Profile = ColorProfile.CreateUnsupported($"ICC profile with more than {MaxProfileLength >> 20} MiB");
                }
                else if (position + length <= data.Length)
                {
                    Profile = ColorProfile.FromIcc(data.Slice((int)position, (int)length)).ForImage(isGrayImage: false);
                }
                else if (!isComplete)
                {
                    return false;
                }
                else
                {
                    Profile = ColorProfile.FromIcc(default);
                }
                break;
        }
        return true;
    }

    // The places of red, green and blue as XYZ with 2 bits before the point, and a gamma for each with 16. Without sense, they count as if they were not there.
    // The format has no white. It is the one of sRGB, because many files have places without a brightness, whose sum is no white.
    private static ColorProfile? ReadCalibratedProfile(ReadOnlySpan<byte> fields)
    {
        var (red, green, blue) = (ReadColor(fields), ReadColor(fields[12..]), ReadColor(fields[24..]));
        Span<double> gammas = stackalloc double[3];
        for (var i = 0; i < gammas.Length; i++)
        {
            gammas[i] = BinaryPrimitives.ReadUInt32LittleEndian(fields[(36 + i * 4)..]) / 65536.0;
            if (gammas[i] is not (> 0.1 and < 10))
            {
                return null;
            }
        }
        if (GetPlace(red) is not { } redPlace || GetPlace(green) is not { } greenPlace || GetPlace(blue) is not { } bluePlace)
        {
            return null;
        }
        var matrix = ColorSpaceMatrix.ToSrgb((0.3127, 0.3290), redPlace, greenPlace, bluePlace);
        return matrix.IsUsable ? ColorProfile.Create(string.Create(CultureInfo.InvariantCulture, $"Gamma {gammas[0]:0.###} with other primaries"),
            [ToneCurve.CreateGamma(gammas[0]), ToneCurve.CreateGamma(gammas[1]), ToneCurve.CreateGamma(gammas[2])], matrix) : null;

        static ColorVector ReadColor(ReadOnlySpan<byte> data) => new(ReadNumber(data), ReadNumber(data[4..]), ReadNumber(data[8..]));
        static double ReadNumber(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt32LittleEndian(data) / (double)(1 << 30);
        static (double X, double Y)? GetPlace(ColorVector color) => color.X + color.Y + color.Z is > 0 and var sum && color.Y > 0 ? (color.X / sum, color.Y / sum) : null;
    }
}
