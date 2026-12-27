// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Reads the segments of a JPEG file, and keeps what the scans need.</summary>
/// <remarks>The file is a parameter of the methods, because a class cannot keep a span.</remarks>
internal sealed class JpegReader
{
    /// <summary>What <see cref="ReadNext"/> has found.</summary>
    public enum Result
    {
        /// <summary>A scan starts. The properties of the scan are set.</summary>
        Scan,

        /// <summary>The mark of the end.</summary>
        End,

        /// <summary>The data ends without a mark.</summary>
        DataEnds,
    }

    private int _position;
    private bool _isJfif;
    private int _adobeTransform = -1;

    /// <summary>The mark of the end.</summary>
    public const byte EndMark = 0xD9;

    // The number of a part has one byte and starts at 1.
    private const int MaxProfilePartCount = 255;
    private const int MaxXmpSegmentCount = 16;

    // The parts of the ICC profile: their numbers, and where they are in the file.
    private UnsafeList<(byte Index, byte Count, int Start, int Length)> _profileParts = new();
    private UnsafeList<(int Start, int Length)> _xmpSegments = new();
    private (int Start, int Length) _mpfSegment;
    private (int Start, int Length) _isoGainMapSegment;
    private bool _hasGainMap;

    /// <summary>Gets the first bytes of each file: the mark of the start, and the first byte of another mark.</summary>
    public static ReadOnlySpan<byte> Signature => [0xFF, 0xD8, 0xFF];

    /// <summary>Gets the position of zigzag order in the order of rows. A wrong file can go up to 15 too far, and stays in the block.</summary>
    public static ReadOnlySpan<byte> NaturalOrder =>
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5,
        12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51,
        58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
        63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63, 63,
    ];

    /// <summary>Gets the size of the image. It is empty until the frame was read.</summary>
    public Size32 Size { get; private set; }

    public bool IsProgressive { get; private set; }

    public JpegComponent[] Components { get; private set; } = [];

    public int MaxHorizontal { get; private set; }

    public int MaxVertical { get; private set; }

    public ExifData Exif { get; private set; } = ExifData.None;

    /// <summary>Gets the pixels per inch, if the first segment of the file has them.</summary>
    public SizeF64? Density { get; private set; }

    /// <summary>Gets whether the primary image header declares an ISO/IEC 21496-1 or Ultra HDR gain map.</summary>
    public bool HasGainMap => _hasGainMap;

    /// <summary>Gets the APP2 MPF segment content slice (starting at <c>MPF\0</c>), or empty if none.</summary>
    public (int Start, int Length) MpfSegment => _mpfSegment;

    /// <summary>Gets the APP2 ISO/IEC 21496-1 payload slice (after the URN and NUL byte), or empty if none.</summary>
    public (int Start, int Length) IsoGainMapSegment => _isoGainMapSegment;

    /// <summary>Gets the APP1 XMP payload slices (after the Adobe XMP header and NUL byte).</summary>
    public ReadOnlySpan<(int Start, int Length)> XmpSegments => _xmpSegments.AsSpan();

    /// <summary>Gets the number of units between two marks where decoding can start again, or 0 if there are none.</summary>
    public int RestartInterval { get; private set; }

    public short[]?[] Quantizations { get; } = new short[4][];

    public JpegHuffmanTable?[] DcTables { get; } = new JpegHuffmanTable[4];

    public JpegHuffmanTable?[] AcTables { get; } = new JpegHuffmanTable[4];

    /// <summary>Gets the components of the current scan.</summary>
    public (JpegComponent Component, int DcTable, int AcTable)[] Scan { get; private set; } = [];

    /// <summary>Gets the first and the last coefficient of the current scan, in zigzag order.</summary>
    public (int First, int Last) Band { get; private set; }

    /// <summary>Gets the lowest bit that the scans before had, or 0 if this is the first one, and the lowest bit of this one.</summary>
    public (int Previous, int Low) Bits { get; private set; }

    /// <summary>Gets whether the first scan has the pixels of all components completely. This is known when its header was read.</summary>
    public bool HasSingleScan => !IsProgressive && Scan.Length == Components.Length;

    /// <summary>
    /// Gets the position after the last segment, where the bits of a scan start. If the data has ended, it is the one from which to go on with more.
    /// </summary>
    public int Position => _position;

    public JpegColors Colors
    {
        get
        {
            switch (Components.Length)
            {
                case 1:
                    return JpegColors.Gray;
                case 4:
                    return _adobeTransform > 0 ? JpegColors.Ycck : JpegColors.Cmyk;
            }

            // The mark of JFIF wins, then the one of Adobe. Without both, some programs name the components by letters.
            if (_isJfif)
            {
                return JpegColors.YCbCr;
            }
            if (_adobeTransform >= 0)
            {
                return _adobeTransform == 0 ? JpegColors.Rgb : JpegColors.YCbCr;
            }
            return (Components[0].Id, Components[1].Id, Components[2].Id) == ('R', 'G', 'B') ? JpegColors.Rgb : JpegColors.YCbCr;
        }
    }

    /// <summary>Gets what the colors mean.</summary>
    /// <param name="data">The file that was read.</param>
    public ColorProfile GetProfile(ReadOnlySpan<byte> data)
        => TryGetRawProfile(data) is { } profile ? profile.ForImage(Colors.Model) : ColorProfile.Srgb;

    /// <summary>Gets the raw ICC profile without restricting it to <see cref="Colors"/>, or <c>null</c> if the image has no ICC profile.</summary>
    /// <param name="data">The file that was read.</param>
    public ColorProfile? TryGetRawProfile(ReadOnlySpan<byte> data)
    {
        if (_profileParts.Count == 0)
        {
            return null;
        }

        // Each part tells how many there are. If one is missing, the rest is of no use.
        var parts = _profileParts.AsSpan();
        parts.Sort(static (a, b) => a.Index - b.Index);
        var profileLength = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Index != i + 1 || parts[i].Count != parts.Length)
            {
                return ColorProfile.FromIcc(default);
            }
            profileLength += parts[i].Length;
        }
        if (profileLength > IccReader.MaxLength)
        {
            return IccReader.CreateTooLong();
        }

        var profile = new byte[profileLength];
        var end = 0;
        foreach (var part in parts)
        {
            data.Slice(part.Start, part.Length).CopyTo(profile.AsSpan(end));
            end += part.Length;
        }
        return ColorProfile.FromIcc(profile);
    }

    public static BitmapDecodeException Damaged(string message) => new(BitmapDecodeError.Damaged, $"The JPEG file is damaged. {message}");

    /// <summary>Reads a file until its first scan. Then everything is known about the image, except for its pixels.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <returns><c>null</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged, or of a kind that is not supported.</exception>
    public static JpegReader? TryOpen(ReadOnlySpan<byte> data)
    {
        var reader = new JpegReader();
        return reader.TryReadHeader(data) ? reader : null;
    }

    /// <summary>Reads a file until its first scan. If the data ends before, call it again with more: it goes on where it was.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <returns><c>false</c> if the data ends before.</returns>
    /// <exception cref="BitmapDecodeException">The file is damaged, or of a kind that is not supported.</exception>
    public bool TryReadHeader(ReadOnlySpan<byte> data)
    {
        if (_position == 0)
        {
            if (!data.StartsWith(Signature))
            {
                return Signature.StartsWith(data) ? false : throw Damaged("It does not start like one.");
            }
            _position = 2;
        }
        return ReadNext(data, _position) switch
        {
            Result.Scan => true,
            Result.End => throw Damaged("It has no pixels."),
            _ => false,
        };
    }

    /// <summary>Finds the next mark that starts a segment, or the one of the end.</summary>
    /// <param name="data">The file.</param>
    /// <param name="position">Where to look. It becomes the position after the mark, or the one from which to go on with more data.</param>
    /// <returns>The second byte of the mark, or -1 if the data ends before.</returns>
    public static int FindMark(ReadOnlySpan<byte> data, ref int position)
    {
        while (true)
        {
            var start = data[position..].IndexOf((byte)0xFF);
            position = start < 0 ? data.Length : position + start;
            if (position + 1 >= data.Length)
            {
                return -1;
            }

            // Any number of bytes FF can come before the mark. After a scan, its last bits and marks of a new start can be left. A pair FF 00 belongs
            // to the bits.
            var mark = data[position + 1];
            position += mark == 0xFF ? 1 : 2;
            if (mark is not (0x00 or 0x01 or >= 0xD0 and <= 0xD8 or 0xFF))
            {
                return mark;
            }
        }
    }

    /// <summary>Reads segments until the next scan or the end.</summary>
    /// <param name="data">The file. It starts with the mark of a JPEG file.</param>
    /// <param name="position">Where to go on.</param>
    /// <exception cref="BitmapDecodeException">The file is damaged, or of a kind that is not supported.</exception>
    public Result ReadNext(ReadOnlySpan<byte> data, int position)
    {
        _position = position;
        while (true)
        {
            var mark = FindMark(data, ref _position);
            if (mark is < 0 or EndMark)
            {
                return mark < 0 ? Result.DataEnds : Result.End;
            }

            var length = data.Length - _position >= 2 ? BinaryPrimitives.ReadUInt16BigEndian(data[_position..]) : int.MaxValue;
            if (length < 2)
            {
                throw Damaged($"The segment {mark:X2} has no length.");
            }
            if (data.Length - _position < length)
            {
                // With more data, the segment is read from its mark on.
                _position -= 2;
                return Result.DataEnds;
            }

            var content = data.Slice(_position + 2, length - 2);
            _position += length;
            switch (mark)
            {
                case 0xC0 or 0xC1 or 0xC2:
                    IsProgressive = mark == 0xC2;
                    ReadFrame(content);
                    break;
                case 0xC4:
                    ReadHuffmanTables(content);
                    break;
                case > 0xC2 and <= 0xCF and not 0xC8 and not 0xCC:
                    throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG file uses a method that is not supported: {GetMethod(mark)}.");
                case 0xDA:
                    ReadScan(content);
                    return Result.Scan;
                case 0xDB:
                    ReadQuantizations(content);
                    break;
                case 0xDD:
                    if (content.Length != 2)
                    {
                        throw Damaged("The interval between two starts has a wrong length.");
                    }
                    RestartInterval = BinaryPrimitives.ReadUInt16BigEndian(content);
                    break;
                case 0xE0:
                    if (content.StartsWith("JFIF\0"u8))
                    {
                        _isJfif = true;
                        Density = ReadDensity(content);
                    }
                    break;
                case 0xE1:
                    if (content.StartsWith("Exif\0"u8) && content.Length > 6)
                    {
                        Exif = ExifData.Read(content[6..]);
                    }
                    else if (content.StartsWith(JpegGainMap.XmpPrefix) && content.Length > JpegGainMap.XmpPrefix.Length)
                    {
                        var payload = content[JpegGainMap.XmpPrefix.Length..];
                        if (_xmpSegments.Count < MaxXmpSegmentCount)
                        {
                            _xmpSegments.Add((_position - content.Length + JpegGainMap.XmpPrefix.Length, payload.Length));
                            if (!_hasGainMap && JpegGainMap.HasXmpGainMapMarker(payload))
                            {
                                _hasGainMap = true;
                            }
                        }
                    }
                    break;
                case 0xE2:
                    // One part too many is enough to know that they do not fit together.
                    if (content.StartsWith("ICC_PROFILE\0"u8) && content.Length > 14 && _profileParts.Count <= MaxProfilePartCount)
                    {
                        _profileParts.Add((content[12], content[13], _position - content.Length + 14, content.Length - 14));
                    }
                    else if (content.StartsWith(JpegGainMap.IsoPrefix) && _isoGainMapSegment.Length == 0)
                    {
                        var payload = content[JpegGainMap.IsoPrefix.Length..];
                        if (payload.Length >= 4)
                        {
                            _isoGainMapSegment = (_position - content.Length + JpegGainMap.IsoPrefix.Length, payload.Length);
                            if (BinaryPrimitives.ReadUInt16BigEndian(payload) == 0)
                            {
                                _hasGainMap = true;
                            }
                        }
                    }
                    else if (content.StartsWith(JpegGainMap.MpfPrefix) && _mpfSegment.Length == 0 && content.Length > JpegGainMap.MpfPrefix.Length)
                    {
                        _mpfSegment = (_position - content.Length, content.Length);
                    }
                    break;
                case 0xEE:
                    if (content.StartsWith("Adobe"u8) && content.Length >= 12)
                    {
                        _adobeTransform = content[11];
                    }
                    break;
            }
        }
    }

    // A version with two bytes follows the name, then the unit. With 1 it is an inch, with 2 a centimeter, and 0 only tells the shape of a pixel.
    private static SizeF64? ReadDensity(ReadOnlySpan<byte> content)
    {
        if (content.Length < 12 || content[7] is not (1 or 2))
        {
            return null;
        }
        var unit = content[7] == 1 ? 1 : 2.54;
        var (x, y) = (BinaryPrimitives.ReadUInt16BigEndian(content[8..]), BinaryPrimitives.ReadUInt16BigEndian(content[10..]));
        return x > 0 && y > 0 ? new SizeF64(x * unit, y * unit) : null;
    }

    private static string GetMethod(int mark) => mark switch
    {
        0xC3 or 0xC7 or 0xCB or 0xCF => "compression without a loss",
        0xC5 or 0xC6 or 0xCD or 0xCE => "several sizes in one file",
        _ => "arithmetic coding",
    };

    private void ReadFrame(ReadOnlySpan<byte> content)
    {
        if (Components.Length > 0)
        {
            throw Damaged("It has two frames.");
        }
        if (content.Length < 6 || content.Length != 6 + content[5] * 3)
        {
            throw Damaged("The frame has a wrong length.");
        }
        if (content[0] != 8)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG file has samples with {content[0]} bits. Only 8 are supported.");
        }

        var height = BinaryPrimitives.ReadUInt16BigEndian(content[1..]);
        var width = BinaryPrimitives.ReadUInt16BigEndian(content[3..]);
        var count = content[5];
        if (width == 0 || count == 0)
        {
            throw Damaged("The frame is empty.");
        }
        if (height == 0)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, "The JPEG file tells its height only after its pixels, which is not supported.");
        }
        if (count is not (1 or 3 or 4))
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG file has {count} components. Only 1, 3 and 4 are supported.");
        }

        var components = new JpegComponent[count];
        for (var i = 0; i < count; i++)
        {
            var fields = content.Slice(6 + i * 3, 3);
            var (horizontal, vertical) = (fields[1] >> 4, fields[1] & 15);
            if (horizontal is < 1 or > 4 || vertical is < 1 or > 4 || fields[2] > 3)
            {
                throw Damaged("A component has factors that do not exist.");
            }

            // With a single component, there is nothing to which the factors could relate.
            components[i] = new() { Id = fields[0], Horizontal = count == 1 ? 1 : horizontal, Vertical = count == 1 ? 1 : vertical, QuantizationIndex = fields[2] };
            MaxHorizontal = Math.Max(MaxHorizontal, components[i].Horizontal);
            MaxVertical = Math.Max(MaxVertical, components[i].Vertical);
        }

        // Other factors would need samples between the samples. Nobody writes such files, and libjpeg does not read them.
        if (Array.Exists(components, component => MaxHorizontal % component.Horizontal != 0 || MaxVertical % component.Vertical != 0))
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, "The JPEG file has components with sizes that are no multiples of each other.");
        }

        Size = new(width, height);
        Components = components;
        foreach (var component in components)
        {
            component.SetSize(Size, MaxHorizontal, MaxVertical);
        }
    }

    private void ReadQuantizations(ReadOnlySpan<byte> content)
    {
        while (!content.IsEmpty)
        {
            var (precision, index) = (content[0] >> 4, content[0] & 15);
            var length = precision == 0 ? 64 : 128;
            if (precision > 1 || index > 3 || content.Length < 1 + length)
            {
                throw Damaged("A table of factors is not valid.");
            }

            // A new array: components of an earlier scan may keep the old one.
            var table = new short[64];
            for (var i = 0; i < 64; i++)
            {
                table[NaturalOrder[i]] = precision == 0 ? content[1 + i] : BinaryPrimitives.ReadInt16BigEndian(content[(1 + i * 2)..]);
            }
            Quantizations[index] = table;
            content = content[(1 + length)..];
        }
    }

    private void ReadHuffmanTables(ReadOnlySpan<byte> content)
    {
        while (!content.IsEmpty)
        {
            var (kind, index) = (content[0] >> 4, content[0] & 15);
            if (kind > 1 || index > 3 || content.Length < 17)
            {
                throw Damaged("A Huffman table is not valid.");
            }

            var counts = content.Slice(1, 16);
            var count = 0;
            foreach (var value in counts)
            {
                count += value;
            }
            if (count > 256 || content.Length < 17 + count)
            {
                throw Damaged("A Huffman table is not valid.");
            }

            var symbols = content.Slice(17, count);

            // The symbol of the first coefficient is only the size of its number.
            if (kind == 0 && symbols.ContainsAnyExceptInRange((byte)0, (byte)15))
            {
                throw Damaged("A Huffman table is not valid.");
            }
            (kind == 0 ? DcTables : AcTables)[index] = JpegHuffmanTable.TryCreate(counts, symbols) ?? throw Damaged("A Huffman table is not valid.");
            content = content[(17 + count)..];
        }
    }

    private void ReadScan(ReadOnlySpan<byte> content)
    {
        if (Components.Length == 0)
        {
            throw Damaged("A scan comes before the frame.");
        }
        if (content.Length < 1 || content[0] is < 1 or > 4 || content.Length != 4 + content[0] * 2)
        {
            throw Damaged("A scan has a wrong length.");
        }

        var count = content[0];
        var scan = new (JpegComponent Component, int DcTable, int AcTable)[count];
        var blockCount = 0;
        for (var i = 0; i < count; i++)
        {
            var id = content[1 + i * 2];
            var tables = content[2 + i * 2];
            var component = Array.Find(Components, component => component.Id == id);
            if (component is null || Array.Exists(scan, other => other.Component == component) || tables >> 4 > 3 || (tables & 15) > 3)
            {
                throw Damaged("A scan names a component or a table that does not exist.");
            }
            scan[i] = (component, tables >> 4, tables & 15);
            blockCount += component.Horizontal * component.Vertical;
        }
        if (count > 1 && blockCount > 10)
        {
            throw Damaged("A scan has too many blocks in a unit.");
        }

        Scan = scan;
        Band = (content[^3], content[^2]);
        Bits = (content[^1] >> 4, content[^1] & 15);
        CheckScan();
        foreach (var (component, dcTable, acTable) in scan)
        {
            // The rest of the file can define the table again for other components.
            component.Quantization ??= Quantizations[component.QuantizationIndex] ?? throw Damaged("A table of factors is missing.");

            var needsDc = Band.First == 0 && Bits.Previous == 0;
            var needsAc = Band.Last > 0;
            if ((needsDc && DcTables[dcTable] is null) || (needsAc && AcTables[acTable] is null))
            {
                throw Damaged("A Huffman table is missing.");
            }
        }
    }

    // Each coefficient gets its bits from the highest to the lowest one, once. This also bounds the number of scans.
    private void CheckScan()
    {
        if (!IsProgressive)
        {
            // Some programs write other numbers here, which mean nothing.
            Band = (0, 63);
            Bits = (0, 0);
        }
        else if (Band.First > Band.Last || Band.Last > 63 || (Band.First == 0 && Band.Last > 0) || (Band.First > 0 && Scan.Length > 1)
            || Bits.Low > 13 || (Bits.Previous != 0 && Bits.Previous != Bits.Low + 1))
        {
            throw Damaged("A scan has coefficients or bits that do not fit together.");
        }

        foreach (var (component, _, _) in Scan)
        {
            for (var i = Band.First; i <= Band.Last; i++)
            {
                ref var known = ref component.KnownBits[i];
                if (known != (Bits.Previous == 0 ? -1 : Bits.Previous))
                {
                    throw Damaged("The scans do not follow each other.");
                }
                known = (sbyte)Bits.Low;
            }
        }
    }
}
