// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Xml;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>
/// Detects and decodes ISO/IEC 21496-1 and Ultra HDR (XMP <c>hdrgm:</c>) gain maps embedded in JPEG files.
/// </summary>
internal static class JpegGainMap
{
    // ISO/IEC 21496-1 Clause C.2.1: APP2 segment identifier for gain map metadata.
    public static ReadOnlySpan<byte> IsoPrefix => "urn:iso:std:iso:ts:21496:-1\0"u8;

    // CIPA DC-007-2009 §5.2: APP2 segment identifier for Multi-Picture Format (MPF).
    public static ReadOnlySpan<byte> MpfPrefix => "MPF\0"u8;

    // XMP Specification Part 3 §1.1.3: APP1 segment identifier for standard XMP packets.
    public static ReadOnlySpan<byte> XmpPrefix => "http://ns.adobe.com/xap/1.0/\0"u8;

    private const string HdrgmNamespace = "http://ns.adobe.com/hdr-gain-map/1.0/";
    private const string ContainerNamespace = "http://ns.google.com/photos/1.0/container/";
    private const string ItemNamespace = "http://ns.google.com/photos/1.0/container/item/";
    private const string RdfNamespace = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    private const int MaxXmpLength = 1 << 20;
    private const int MaxIfdEntries = 64;
    private const int MaxMpfImages = 64;
    private const int MaxGContainerItems = 64;

    // Adobe Gain Map Specification v1.0 / Ultra HDR v1.0 §"Gain Map Metadata" default offset (1/64).
    private const double DefaultXmpOffset = 1.0 / 64.0;

    /// <summary>
    /// Checks whether an APP1 XMP packet in the primary JPEG declares a gain map via <c>hdrgm:Version</c> or a GContainer <c>GainMap</c> item.
    /// Never throws on malformed XMP so <see cref="BitmapInfo.Read(ReadOnlySpan{byte})"/> and <see cref="Bitmap.Decode(ReadOnlySpan{byte})"/> stay unaffected.
    /// </summary>
    public static bool HasXmpGainMapMarker(ReadOnlySpan<byte> xmp)
    {
        if (xmp.IsEmpty || xmp.Length > MaxXmpLength)
        {
            return false;
        }
        if (xmp.IndexOf("hdr-gain-map"u8) < 0 && xmp.IndexOf("GainMap"u8) < 0)
        {
            return false;
        }

        try
        {
            using var reader = CreateXmlReader(xmp);
            var hasNode = reader.Read();
            while (hasNode)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    hasNode = reader.Read();
                    continue;
                }
                if (reader.NamespaceURI == HdrgmNamespace && reader.LocalName == "Version")
                {
                    return true;
                }
                if (reader.NamespaceURI == ItemNamespace && reader.LocalName == "Semantic")
                {
                    if (reader.ReadElementContentAsString().Trim() == "GainMap")
                    {
                        return true;
                    }
                    hasNode = !reader.EOF;
                    continue;
                }
                if (reader.HasAttributes)
                {
                    if (reader.GetAttribute("Version", HdrgmNamespace) is not null)
                    {
                        return true;
                    }
                    if (reader.GetAttribute("Semantic", ItemNamespace) == "GainMap")
                    {
                        return true;
                    }
                }
                hasNode = reader.Read();
            }
        }
        catch (XmlException)
        {
            // Ignore malformed XMP when probing primary headers.
        }
        return false;
    }

    /// <summary>Decodes a JPEG file containing an ISO/IEC 21496-1 or Ultra HDR gain map.</summary>
    public static GainMapImage Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        var baseReader = JpegReader.TryOpen(data) ?? throw JpegReader.Damaged(JpegDecoder.NoPixels);
        if (!baseReader.HasGainMap)
        {
            // If the primary JPEG carries an ISO 21496-1 APP2 segment with a higher minimum_version, report Unsupported.
            if (baseReader.IsoGainMapSegment.Length >= 4)
            {
                var minVersion = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(baseReader.IsoGainMapSegment.Start, 2));
                if (minVersion != 0)
                {
                    throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG gain map requires ISO/IEC 21496-1 version {minVersion}, which is not supported.");
                }
            }
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The JPEG file has no gain map.");
        }

        var primaryEnd = FindJpegEnd(data, baseReader.Position);
        if (primaryEnd < 0)
        {
            throw JpegReader.Damaged("The primary JPEG image ends before its end marker.");
        }

        var (mapStart, mapLength, mapReader) = FindSecondaryJpeg(data, baseReader, primaryEnd);
        var mapData = data.Slice(mapStart, mapLength);

        var baseRawProfile = baseReader.TryGetRawProfile(data);
        var baseProfile = options.GetProfile(baseRawProfile is not null ? baseRawProfile.ForImage(baseReader.Colors.Model) : ColorProfile.Srgb, baseReader.Colors.Model);
        var metadata = ReadMetadata(mapData, mapReader, baseRawProfile);

        // Gain map pixels must be 1-channel (gray) or 3-channel (RGB); 4-channel CMYK is not a valid gain map.
        var mapFormat = mapReader.Colors switch
        {
            JpegColors.Gray => BitmapFormat.Gray8Srgb,
            JpegColors.YCbCr or JpegColors.Rgb => BitmapFormat.Rgba8Srgb,
            _ => throw new BitmapDecodeException(BitmapDecodeError.Unsupported, "The gain map image cannot use CMYK."),
        };

        // The gain map inherits the base image's EXIF orientation and has no orientation of its own.
        var orientation = options.IgnoreOrientation ? BitmapOrientation.Normal : baseReader.Exif.Orientation;
        var baseScale = JpegDecoder.GetScale(baseReader, options, orientation);
        var mapScale = JpegDecoder.GetScale(mapReader, options, orientation);
        var baseDecodedSize = JpegDecoder.GetSize(baseReader, baseScale);
        var mapDecodedSize = JpegDecoder.GetSize(mapReader, mapScale);

        var baseMemory = RowWriter.GetMemory(baseDecodedSize, options.Format) + (baseReader.HasSingleScan ? 0 : JpegCoefficients.GetMemory(baseReader));
        var mapMemory = RowWriter.GetMemory(mapDecodedSize, mapFormat) + (mapReader.HasSingleScan ? 0 : JpegCoefficients.GetMemory(mapReader));
        var totalMemory = baseMemory + mapMemory;
        options.ThrowIfTooLarge(baseReader.Size, totalMemory);
        options.ThrowIfTooLarge(mapReader.Size, totalMemory);
        UprightBitmapBuilder.CheckSize(baseDecodedSize, options.Format);
        UprightBitmapBuilder.CheckSize(mapDecodedSize, mapFormat);

        var primaryData = data[..primaryEnd];
        if (!options.AllowIncomplete && (!JpegDecoder.CanHaveAllPixels(baseReader, primaryData.Length) || !JpegDecoder.CanHaveAllPixels(mapReader, mapData.Length)))
        {
            throw JpegReader.Damaged(JpegDecoder.NoPixels);
        }

        using var baseSource = JpegDecoder.CreateSource(baseReader, baseProfile, baseScale, options.AllowIncomplete);
        var baseBitmap = baseSource.ReadBitmap(primaryData, orientation, options.Format, cancellationToken);

        // Gain map numbers are not colors: pass ColorProfile.Srgb with Gray8Srgb/Rgba8Srgb so RowWriter copies raw 8-bit samples
        // without ICC conversion, sRGB transfer tables, or dithering.
        using var mapSource = JpegDecoder.CreateSource(mapReader, ColorProfile.Srgb, mapScale, options.AllowIncomplete);
        var mapBitmap = mapSource.ReadBitmap(mapData, orientation, mapFormat, cancellationToken);

        return new GainMapImage(baseBitmap, mapBitmap, metadata);
    }

    /// <summary>
    /// Scans from the start of the first entropy-coded scan to the byte immediately after the JPEG EOI marker (<c>FF D9</c>),
    /// skipping segment bodies by their declared length so embedded thumbnails do not trigger a false end.
    /// </summary>
    internal static int FindJpegEnd(ReadOnlySpan<byte> data, int scanStart)
    {
        var position = scanStart;
        while (position < data.Length)
        {
            var next = data[position..].IndexOf((byte)0xFF);
            if (next < 0)
            {
                return -1;
            }
            position += next;
            while (position < data.Length && data[position] == 0xFF)
            {
                position++;
            }
            if (position >= data.Length)
            {
                return -1;
            }

            var mark = data[position++];
            if (mark is 0x00 or 0x01 or >= 0xD0 and <= 0xD7)
            {
                continue;
            }
            if (mark == JpegReader.EndMark)
            {
                return position;
            }
            if (mark == 0xD8)
            {
                // Unexpected SOI before the primary JPEG ended.
                return -1;
            }

            if (data.Length - position < 2)
            {
                return -1;
            }
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            if (length < 2 || data.Length - position < length)
            {
                return -1;
            }
            position += length;
        }
        return -1;
    }

    private static (int Start, int Length, JpegReader Reader) FindSecondaryJpeg(ReadOnlySpan<byte> data, JpegReader baseReader, int primaryEnd)
    {
        BitmapDecodeException? candidateError = null;

        // 1. Try MPF (CIPA DC-007-2009) secondary entries first.
        if (baseReader.MpfSegment.Length > 0 && TryFindFromMpf(data, baseReader.MpfSegment, primaryEnd, out var mpfResult, out candidateError))
        {
            return mpfResult;
        }

        // 2. Fall back to Ultra HDR GContainer XMP Directory (used when MPF is absent).
        if (TryFindFromGContainer(data, baseReader, primaryEnd, out var gcontainerResult, out var gcError))
        {
            return gcontainerResult;
        }

        throw candidateError ?? gcError ?? new BitmapDecodeException(BitmapDecodeError.Damaged, "The gain map image is missing or damaged.");
    }

    // CIPA DC-007-2009 §5.2: MPF APP2 structure (4-byte "MPF\0" followed by TIFF header + MP Index IFD).
    private static bool TryFindFromMpf(
        ReadOnlySpan<byte> data,
        (int Start, int Length) mpfSegment,
        int primaryEnd,
        out (int Start, int Length, JpegReader Reader) result,
        out BitmapDecodeException? lastError)
    {
        result = default;
        lastError = null;

        var origin = mpfSegment.Start + MpfPrefix.Length;
        var length = mpfSegment.Length - MpfPrefix.Length;
        if (length < 8)
        {
            return false;
        }

        var tiff = data.Slice(origin, length);
        bool isBigEndian;
        if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M')
        {
            isBigEndian = true;
        }
        else if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I')
        {
            isBigEndian = false;
        }
        else
        {
            return false;
        }

        if (ReadUInt16(tiff[2..], isBigEndian) != 42)
        {
            return false;
        }

        var ifdOffset = ReadUInt32(tiff[4..], isBigEndian);
        if (ifdOffset < 8 || ifdOffset > (uint)(tiff.Length - 2))
        {
            return false;
        }

        var ifdPos = (int)ifdOffset;
        var entryCount = Math.Min((int)ReadUInt16(tiff[ifdPos..], isBigEndian), MaxIfdEntries);
        if (ifdPos + 2 + entryCount * 12 > tiff.Length)
        {
            return false;
        }

        uint imageCount = 0;
        uint mpEntryCountBytes = 0;
        uint mpEntryOffset = 0;
        for (var i = 0; i < entryCount; i++)
        {
            var entry = tiff.Slice(ifdPos + 2 + i * 12, 12);
            var tag = ReadUInt16(entry, isBigEndian);
            var count = ReadUInt32(entry[4..], isBigEndian);
            var value = ReadUInt32(entry[8..], isBigEndian);
            if (tag == 0xB001) // NumberOfImages
            {
                imageCount = value;
            }
            else if (tag == 0xB002) // MPEntry
            {
                mpEntryCountBytes = count;
                mpEntryOffset = value;
            }
        }

        if (imageCount < 2)
        {
            return false;
        }
        var countToCheck = (int)Math.Min(imageCount, (uint)MaxMpfImages);
        var neededBytes = (long)countToCheck * 16;
        if (mpEntryCountBytes < neededBytes || mpEntryOffset > (uint)tiff.Length || neededBytes > tiff.Length - mpEntryOffset)
        {
            return false;
        }

        for (var i = 1; i < countToCheck; i++)
        {
            var mpEntry = tiff.Slice((int)mpEntryOffset + i * 16, 16);
            var imageSize = ReadUInt32(mpEntry[4..], isBigEndian);
            var relOffset = ReadUInt32(mpEntry[8..], isBigEndian);
            var absStart = (long)origin + relOffset;
            var absEnd = absStart + imageSize;

            // Reject offsets inside or overlapping the primary JPEG (prevents self-nesting and EXIF thumbnail aliasing).
            if (imageSize < 4 || absStart < primaryEnd || absEnd > data.Length)
            {
                continue;
            }

            var candidate = data.Slice((int)absStart, (int)imageSize);
            try
            {
                var reader = JpegReader.TryOpen(candidate);
                if (reader is null)
                {
                    lastError = JpegReader.Damaged("The gain map JPEG is incomplete.");
                    continue;
                }
                if (HasSecondaryGainMapMetadata(candidate, reader))
                {
                    result = ((int)absStart, (int)imageSize, reader);
                    return true;
                }
            }
            catch (BitmapDecodeException e)
            {
                lastError = e;
            }
        }

        return false;
    }

    // Ultra HDR Image Format v1.1 §"GContainer XMP": sequential items appended after primary JPEG EOI.
    private static bool TryFindFromGContainer(
        ReadOnlySpan<byte> data,
        JpegReader baseReader,
        int primaryEnd,
        out (int Start, int Length, JpegReader Reader) result,
        out BitmapDecodeException? lastError)
    {
        result = default;
        lastError = null;

        foreach (var (start, length) in baseReader.XmpSegments)
        {
            var xmp = data.Slice(start, length);
            if (xmp.Length > MaxXmpLength || xmp.IndexOf("GainMap"u8) < 0)
            {
                continue;
            }

            if (!TryParseGContainerGainMapRange(xmp, primaryEnd, data.Length, out var mapStart, out var mapLength))
            {
                continue;
            }

            var candidate = data.Slice(mapStart, mapLength);
            try
            {
                var reader = JpegReader.TryOpen(candidate);
                if (reader is null)
                {
                    lastError = JpegReader.Damaged("The gain map JPEG is incomplete.");
                    return false;
                }
                if (HasSecondaryGainMapMetadata(candidate, reader))
                {
                    result = (mapStart, mapLength, reader);
                    return true;
                }
                lastError = new BitmapDecodeException(BitmapDecodeError.Damaged, "The GContainer GainMap item has no gain map metadata.");
                return false;
            }
            catch (BitmapDecodeException e)
            {
                lastError = e;
                return false;
            }
        }

        return false;
    }

    private static bool TryParseGContainerGainMapRange(ReadOnlySpan<byte> xmp, int primaryEnd, int fileLength, out int mapStart, out int mapLength)
    {
        mapStart = 0;
        mapLength = 0;

        try
        {
            using var reader = CreateXmlReader(xmp);
            var inDirectory = false;
            var itemIndex = 0;
            long offset = primaryEnd;

            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.NamespaceURI == ContainerNamespace && reader.LocalName == "Directory")
                {
                    break;
                }
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }
                if (reader.NamespaceURI == ContainerNamespace && reader.LocalName == "Directory")
                {
                    inDirectory = true;
                    continue;
                }
                if (!inDirectory)
                {
                    continue;
                }
                if (reader.NamespaceURI == ContainerNamespace && reader.LocalName == "Item")
                {
                    if (++itemIndex > MaxGContainerItems)
                    {
                        return false;
                    }

                    ReadGContainerItem(reader, out var semantic, out var mime, out var itemLength, out var padding);
                    if (padding < 0 || itemLength < 0)
                    {
                        return false;
                    }

                    if (itemIndex == 1)
                    {
                        if (semantic != "Primary")
                        {
                            return false;
                        }
                        offset += padding;
                        if (offset > fileLength)
                        {
                            return false;
                        }
                        continue;
                    }

                    if (itemLength == 0 || offset > fileLength - itemLength)
                    {
                        return false;
                    }

                    if (semantic == "GainMap" && (string.IsNullOrEmpty(mime) || mime.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (offset < primaryEnd || itemLength < 4 || itemLength > int.MaxValue)
                        {
                            return false;
                        }
                        mapStart = (int)offset;
                        mapLength = (int)itemLength;
                        return true;
                    }

                    offset += itemLength + padding;
                    if (offset > fileLength)
                    {
                        return false;
                    }
                }
            }
        }
        catch (XmlException)
        {
            return false;
        }
        return false;
    }

    private static void ReadGContainerItem(XmlReader reader, out string? semantic, out string? mime, out long length, out long padding)
    {
        semantic = reader.GetAttribute("Semantic", ItemNamespace);
        mime = reader.GetAttribute("Mime", ItemNamespace);
        length = ParseOptionalNonNegativeLong(reader.GetAttribute("Length", ItemNamespace));
        padding = ParseOptionalNonNegativeLong(reader.GetAttribute("Padding", ItemNamespace));

        if (reader.IsEmptyElement)
        {
            return;
        }

        var depth = reader.Depth;
        var hasNode = reader.Read();
        while (hasNode && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == ItemNamespace)
            {
                var name = reader.LocalName;
                var text = reader.ReadElementContentAsString().Trim();
                switch (name)
                {
                    case "Semantic":
                        semantic = text;
                        break;
                    case "Mime":
                        mime = text;
                        break;
                    case "Length":
                        length = ParseOptionalNonNegativeLong(text);
                        break;
                    case "Padding":
                        padding = ParseOptionalNonNegativeLong(text);
                        break;
                }
                hasNode = !reader.EOF;
                continue;
            }
            hasNode = reader.Read();
        }
    }

    private static long ParseOptionalNonNegativeLong(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }
        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= 0 ? value : -1;
    }

    private static bool HasSecondaryGainMapMetadata(ReadOnlySpan<byte> mapData, JpegReader mapReader)
    {
        if (mapReader.IsoGainMapSegment.Length >= 5)
        {
            return true;
        }
        foreach (var (start, length) in mapReader.XmpSegments)
        {
            if (HasXmpGainMapMarker(mapData.Slice(start, length)))
            {
                return true;
            }
        }
        return false;
    }

    private static GainMapMetadata ReadMetadata(ReadOnlySpan<byte> mapData, JpegReader mapReader, ColorProfile? baseRawProfile)
    {
        // ISO/IEC 21496-1 wins when both ISO and XMP metadata are present (Ultra HDR v1.1).
        if (mapReader.IsoGainMapSegment.Length > 0)
        {
            return ParseIsoMetadata(
                mapData.Slice(mapReader.IsoGainMapSegment.Start, mapReader.IsoGainMapSegment.Length),
                baseRawProfile,
                mapReader.TryGetRawProfile(mapData));
        }

        foreach (var (start, length) in mapReader.XmpSegments)
        {
            if (TryParseXmpMetadata(mapData.Slice(start, length), baseRawProfile, out var metadata))
            {
                return metadata;
            }
        }

        throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The gain map image has no valid ISO/IEC 21496-1 or XMP gain map metadata.");
    }

    /// <summary>
    /// Parses the binary gain map metadata payload of ISO/IEC 21496-1 Clause C.2.2 (Table C.1).
    /// </summary>
    internal static GainMapMetadata ParseIsoMetadata(ReadOnlySpan<byte> payload, ColorProfile? baseRawProfile, ColorProfile? mapRawProfile)
    {
        if (payload.Length < 5)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The ISO/IEC 21496-1 gain map metadata is too short.");
        }

        var minimumVersion = BinaryPrimitives.ReadUInt16BigEndian(payload);
        if (minimumVersion != 0)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The ISO/IEC 21496-1 gain map requires version {minimumVersion}, which is not supported.");
        }

        // writer_version (bytes 2..4) is informational when minimum_version == 0.
        var flags = payload[4];
        var isMultiChannel = (flags & 0x80) != 0; // bit 7: is_multichannel
        var useBaseColorSpace = (flags & 0x40) != 0; // bit 6: use_base_colour_space
        var useCommonDenominator = (flags & 0x08) != 0; // bit 3: pre-final draft common denominator flag
        if ((flags & 0x04) != 0)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, "The ISO/IEC 21496-1 draft backward-direction flag is not supported.");
        }

        var channelCount = isMultiChannel ? 3 : 1;
        var pos = 5;
        double baseLogHeadroom;
        double alternateLogHeadroom;
        var channels = new GainMapChannel[3];

        if (useCommonDenominator)
        {
            var required = 4 + 8 + channelCount * 20;
            if (payload.Length - pos < required)
            {
                throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The ISO/IEC 21496-1 gain map metadata is truncated.");
            }
            var commonDen = ReadUInt32Be(payload, ref pos);
            if (commonDen == 0)
            {
                throw ZeroDenominator();
            }

            baseLogHeadroom = ReadUInt32Be(payload, ref pos) / (double)commonDen;
            alternateLogHeadroom = ReadUInt32Be(payload, ref pos) / (double)commonDen;
            for (var c = 0; c < channelCount; c++)
            {
                var min = ReadInt32Be(payload, ref pos) / (double)commonDen;
                var max = ReadInt32Be(payload, ref pos) / (double)commonDen;
                var gamma = ReadUInt32Be(payload, ref pos) / (double)commonDen;
                var baseOffset = ReadInt32Be(payload, ref pos) / (double)commonDen;
                var alternateOffset = ReadInt32Be(payload, ref pos) / (double)commonDen;
                channels[c] = new GainMapChannel(min, max, gamma, baseOffset, alternateOffset);
            }
        }
        else
        {
            var required = 16 + channelCount * 40;
            if (payload.Length - pos < required)
            {
                throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The ISO/IEC 21496-1 gain map metadata is truncated.");
            }

            baseLogHeadroom = ReadUnsignedRational(payload, ref pos);
            alternateLogHeadroom = ReadUnsignedRational(payload, ref pos);
            for (var c = 0; c < channelCount; c++)
            {
                var min = ReadSignedRational(payload, ref pos);
                var max = ReadSignedRational(payload, ref pos);
                var gamma = ReadUnsignedRational(payload, ref pos);
                var baseOffset = ReadSignedRational(payload, ref pos);
                var alternateOffset = ReadSignedRational(payload, ref pos);
                channels[c] = new GainMapChannel(min, max, gamma, baseOffset, alternateOffset);
            }
        }

        if (channelCount == 1)
        {
            channels[1] = channels[0];
            channels[2] = channels[0];
        }

        // ISO/IEC 21496-1 stores headrooms in log2 stops; GainMapMetadata exposes linear peak-to-white ratios.
        var baseHeadroom = Math.Pow(2.0, baseLogHeadroom);
        var alternateHeadroom = Math.Pow(2.0, alternateLogHeadroom);
        var primaries = ResolvePrimariesFromProfile(useBaseColorSpace ? baseRawProfile : mapRawProfile);

        var metadata = new GainMapMetadata
        {
            Red = channels[0],
            Green = channels[1],
            Blue = channels[2],
            BaseHeadroom = baseHeadroom,
            AlternateHeadroom = alternateHeadroom,
            Primaries = primaries,
        };
        ValidateDecodedMetadata(metadata);
        return metadata;
    }

    /// <summary>
    /// Parses Adobe Gain Map Specification v1.0 / Ultra HDR v1.0 XMP <c>hdrgm:</c> metadata.
    /// Defaults per spec §"Gain Map Metadata": <c>GainMapMin = 0</c>, <c>Gamma = 1</c>,
    /// <c>OffsetSDR = OffsetHDR = 1/64</c>, <c>HDRCapacityMin = 0</c>, <c>BaseRenditionIsHDR = false</c>.
    /// </summary>
    internal static bool TryParseXmpMetadata(ReadOnlySpan<byte> xmp, ColorProfile? baseRawProfile, out GainMapMetadata metadata)
    {
        metadata = default;
        if (xmp.IsEmpty || xmp.Length > MaxXmpLength || xmp.IndexOf("hdr-gain-map"u8) < 0)
        {
            return false;
        }

        string? version = null;
        double[]? gainMapMin = null;
        double[]? gainMapMax = null;
        double[]? gamma = null;
        double[]? offsetSdr = null;
        double[]? offsetHdr = null;
        double? hdrCapacityMin = null;
        double? hdrCapacityMax = null;
        bool? baseRenditionIsHdr = null;

        try
        {
            using var reader = CreateXmlReader(xmp);
            var hasNode = reader.Read();
            while (hasNode)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    hasNode = reader.Read();
                    continue;
                }

                if (reader.HasAttributes)
                {
                    while (reader.MoveToNextAttribute())
                    {
                        if (reader.NamespaceURI != HdrgmNamespace)
                        {
                            continue;
                        }
                        var value = reader.Value.Trim();
                        switch (reader.LocalName)
                        {
                            case "Version":
                                version = value;
                                break;
                            case "GainMapMin":
                                gainMapMin = [ParseDouble(value, "GainMapMin")];
                                break;
                            case "GainMapMax":
                                gainMapMax = [ParseDouble(value, "GainMapMax")];
                                break;
                            case "Gamma":
                                gamma = [ParseDouble(value, "Gamma")];
                                break;
                            case "OffsetSDR":
                                offsetSdr = [ParseDouble(value, "OffsetSDR")];
                                break;
                            case "OffsetHDR":
                                offsetHdr = [ParseDouble(value, "OffsetHDR")];
                                break;
                            case "HDRCapacityMin":
                                hdrCapacityMin = ParseDouble(value, "HDRCapacityMin");
                                break;
                            case "HDRCapacityMax":
                                hdrCapacityMax = ParseDouble(value, "HDRCapacityMax");
                                break;
                            case "BaseRenditionIsHDR":
                                baseRenditionIsHdr = ParseBool(value, "BaseRenditionIsHDR");
                                break;
                        }
                    }
                    reader.MoveToElement();
                }

                if (reader.NamespaceURI != HdrgmNamespace)
                {
                    hasNode = reader.Read();
                    continue;
                }

                var localName = reader.LocalName;
                switch (localName)
                {
                    case "Version":
                        version = reader.ReadElementContentAsString().Trim();
                        hasNode = !reader.EOF;
                        continue;
                    case "GainMapMin":
                        gainMapMin = ReadXmpChannelList(reader, "GainMapMin");
                        break;
                    case "GainMapMax":
                        gainMapMax = ReadXmpChannelList(reader, "GainMapMax");
                        break;
                    case "Gamma":
                        gamma = ReadXmpChannelList(reader, "Gamma");
                        break;
                    case "OffsetSDR":
                        offsetSdr = ReadXmpChannelList(reader, "OffsetSDR");
                        break;
                    case "OffsetHDR":
                        offsetHdr = ReadXmpChannelList(reader, "OffsetHDR");
                        break;
                    case "HDRCapacityMin":
                        hdrCapacityMin = ParseDouble(reader.ReadElementContentAsString().Trim(), "HDRCapacityMin");
                        hasNode = !reader.EOF;
                        continue;
                    case "HDRCapacityMax":
                        hdrCapacityMax = ParseDouble(reader.ReadElementContentAsString().Trim(), "HDRCapacityMax");
                        hasNode = !reader.EOF;
                        continue;
                    case "BaseRenditionIsHDR":
                        baseRenditionIsHdr = ParseBool(reader.ReadElementContentAsString().Trim(), "BaseRenditionIsHDR");
                        hasNode = !reader.EOF;
                        continue;
                }
                hasNode = reader.Read();
            }
        }
        catch (XmlException e)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The XMP gain map metadata is malformed.", e);
        }

        if (version is null && gainMapMax is null && hdrCapacityMax is null)
        {
            return false;
        }
        if (version != "1.0")
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The XMP gain map version \"{version}\" is not supported.");
        }
        if (gainMapMax is null || hdrCapacityMax is null)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The XMP gain map metadata is missing GainMapMax or HDRCapacityMax.");
        }

        var minArr = ExpandChannels(gainMapMin, 0.0, "GainMapMin");
        var maxArr = ExpandChannels(gainMapMax, 0.0, "GainMapMax");
        var gammaArr = ExpandChannels(gamma, 1.0, "Gamma");
        var sdrOffsetArr = ExpandChannels(offsetSdr, DefaultXmpOffset, "OffsetSDR");
        var hdrOffsetArr = ExpandChannels(offsetHdr, DefaultXmpOffset, "OffsetHDR");
        var capMin = hdrCapacityMin ?? 0.0;
        var capMax = hdrCapacityMax.Value;
        var isHdrBase = baseRenditionIsHdr ?? false;

        if (!(capMin >= 0.0 && capMax >= capMin && double.IsFinite(capMin) && double.IsFinite(capMax)))
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The XMP HDRCapacityMin and HDRCapacityMax values are invalid.");
        }

        // Per Adobe Gain Map Spec v1.0 / ISO 21496-1 mapping: when BaseRenditionIsHDR is true,
        // the base headroom is HDRCapacityMax and alternate headroom is HDRCapacityMin, and offsets swap.
        var baseHeadroom = Math.Pow(2.0, isHdrBase ? capMax : capMin);
        var alternateHeadroom = Math.Pow(2.0, isHdrBase ? capMin : capMax);
        var baseOffsets = isHdrBase ? hdrOffsetArr : sdrOffsetArr;
        var alternateOffsets = isHdrBase ? sdrOffsetArr : hdrOffsetArr;

        metadata = new GainMapMetadata
        {
            Red = new GainMapChannel(minArr[0], maxArr[0], gammaArr[0], baseOffsets[0], alternateOffsets[0]),
            Green = new GainMapChannel(minArr[1], maxArr[1], gammaArr[1], baseOffsets[1], alternateOffsets[1]),
            Blue = new GainMapChannel(minArr[2], maxArr[2], gammaArr[2], baseOffsets[2], alternateOffsets[2]),
            BaseHeadroom = baseHeadroom,
            AlternateHeadroom = alternateHeadroom,
            Primaries = ResolvePrimariesFromProfile(baseRawProfile),
        };
        ValidateDecodedMetadata(metadata);
        return true;
    }

    private static double[] ReadXmpChannelList(XmlReader reader, string name)
    {
        if (reader.IsEmptyElement)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} is empty.");
        }

        var values = new List<double>(3);
        var depth = reader.Depth;
        string? directText = null;
        var sawList = false;

        var hasNode = reader.Read();
        while (hasNode && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == RdfNamespace && reader.LocalName == "li")
            {
                sawList = true;
                if (values.Count >= 3)
                {
                    throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map list {name} has more than 3 channels.");
                }
                values.Add(ParseDouble(reader.ReadElementContentAsString().Trim(), name));
                hasNode = !reader.EOF;
                continue;
            }
            else if (!sawList && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
            {
                var trimmed = reader.Value.Trim();
                if (trimmed.Length > 0)
                {
                    directText = directText is null ? trimmed : directText + trimmed;
                }
            }
            hasNode = reader.Read();
        }

        if (sawList)
        {
            return values.ToArray();
        }
        if (directText is not null)
        {
            return [ParseDouble(directText, name)];
        }
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} has no value.");
    }

    private static double[] ExpandChannels(double[]? values, double defaultValue, string name)
    {
        if (values is null)
        {
            return [defaultValue, defaultValue, defaultValue];
        }
        return values.Length switch
        {
            1 => [values[0], values[0], values[0]],
            3 => values,
            _ => throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map property {name} must have 1 or 3 values, not {values.Length}."),
        };
    }

    private static double ParseDouble(string text, string name)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value
            : throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map property {name} has an invalid number \"{text}\".");

    private static bool ParseBool(string text, string name)
    {
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (text.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map property {name} has an invalid boolean \"{text}\".");
    }

    private static ColorPrimaries ResolvePrimariesFromProfile(ColorProfile? profile)
    {
        if (profile is null || !profile.IsSupported || profile.Model != ColorModel.Rgb)
        {
            return ColorPrimaries.Automatic;
        }
        if (profile.ToSrgb is not { } matrix)
        {
            return ColorPrimaries.Srgb;
        }
        if (matrix.IsCloseTo(ColorSpaceMatrix.DisplayP3ToSrgb))
        {
            return ColorPrimaries.DisplayP3;
        }
        if (matrix.IsCloseTo(ColorSpaceMatrix.Rec2020ToSrgb))
        {
            return ColorPrimaries.Rec2020;
        }
        return ColorPrimaries.Automatic;
    }

    private static void ValidateDecodedMetadata(in GainMapMetadata metadata)
    {
        try
        {
            GainMapImage.ValidateMetadata(metadata, nameof(metadata));
        }
        catch (ArgumentException e)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The gain map metadata is not valid. {e.Message}", e);
        }
    }

    private static double ReadUnsignedRational(ReadOnlySpan<byte> data, ref int pos)
    {
        var num = ReadUInt32Be(data, ref pos);
        var den = ReadUInt32Be(data, ref pos);
        if (den == 0)
        {
            throw ZeroDenominator();
        }
        return num / (double)den;
    }

    private static double ReadSignedRational(ReadOnlySpan<byte> data, ref int pos)
    {
        var num = ReadInt32Be(data, ref pos);
        var den = ReadUInt32Be(data, ref pos);
        if (den == 0)
        {
            throw ZeroDenominator();
        }
        return num / (double)den;
    }

    private static uint ReadUInt32Be(ReadOnlySpan<byte> data, ref int pos)
    {
        var value = BinaryPrimitives.ReadUInt32BigEndian(data[pos..]);
        pos += 4;
        return value;
    }

    private static int ReadInt32Be(ReadOnlySpan<byte> data, ref int pos)
    {
        var value = BinaryPrimitives.ReadInt32BigEndian(data[pos..]);
        pos += 4;
        return value;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, bool isBigEndian)
        => isBigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data) : BinaryPrimitives.ReadUInt16LittleEndian(data);

    private static uint ReadUInt32(ReadOnlySpan<byte> data, bool isBigEndian)
        => isBigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static BitmapDecodeException ZeroDenominator()
        => new(BitmapDecodeError.Damaged, "The ISO/IEC 21496-1 gain map metadata contains a fraction with a denominator of 0.");

    private static XmlReader CreateXmlReader(ReadOnlySpan<byte> xmp)
    {
        xmp = xmp.TrimEnd((byte)0);
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            MaxCharactersInDocument = MaxXmpLength,
            MaxCharactersFromEntities = 1024,
            ConformanceLevel = ConformanceLevel.Fragment,
        };
        return XmlReader.Create(new MemoryStream(xmp.ToArray(), writable: false), settings);
    }
}
