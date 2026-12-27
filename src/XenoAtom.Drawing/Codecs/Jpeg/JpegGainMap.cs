// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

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

    private static ReadOnlySpan<byte> HdrgmNamespace => "http://ns.adobe.com/hdr-gain-map/1.0/"u8;
    private static ReadOnlySpan<byte> ContainerNamespace => "http://ns.google.com/photos/1.0/container/"u8;
    private static ReadOnlySpan<byte> ItemNamespace => "http://ns.google.com/photos/1.0/container/item/"u8;
    private static ReadOnlySpan<byte> RdfNamespace => "http://www.w3.org/1999/02/22-rdf-syntax-ns#"u8;

    private const int MinFullIsoMetadataLength = 5;
    private const int MaxIfdEntries = 64;
    private const int MaxMpfImages = 64;
    private const int MaxGContainerItems = 64;

    // Adobe Gain Map Specification v1.0 / Ultra HDR v1.0 §"Gain Map Metadata" default offset (1/64).
    private const double DefaultXmpOffset = 1.0 / 64.0;

    /// <summary>
    /// Checks whether an APP1 XMP packet in the primary JPEG declares a gain map via <c>hdrgm:Version</c> or a GContainer <c>GainMap</c> item.
    /// Allocates nothing and never throws on malformed XMP so <see cref="BitmapInfo.Read(ReadOnlySpan{byte})"/> and <see cref="Bitmap.Decode(ReadOnlySpan{byte})"/> stay unaffected.
    /// </summary>
    public static bool HasXmpGainMapMarker(ReadOnlySpan<byte> xmp)
    {
        if (xmp.IsEmpty || xmp.Length > XmpXmlReader.MaxLength)
        {
            return false;
        }
        if (xmp.IndexOf("hdr-gain-map"u8) < 0 && xmp.IndexOf("GainMap"u8) < 0)
        {
            return false;
        }

        var reader = new XmpXmlReader(xmp);
        while (true)
        {
            var token = reader.Read();
            if (token is XmpXmlReader.Token.End or XmpXmlReader.Token.Error)
            {
                return false;
            }
            if (token != XmpXmlReader.Token.StartElement)
            {
                continue;
            }
            if (reader.IsElement(HdrgmNamespace, "Version"u8))
            {
                return true;
            }
            if (reader.IsElement(ItemNamespace, "Semantic"u8))
            {
                if (TryReadElementTextMatches(ref reader, "GainMap"u8))
                {
                    return true;
                }
                continue;
            }
            if (reader.TryGetAttribute(HdrgmNamespace, "Version"u8, out _))
            {
                return true;
            }
            if (reader.TryGetAttribute(ItemNamespace, "Semantic"u8, out var semantic)
                && XmpXmlReader.ValueEquals(semantic, isCdata: false, "GainMap"u8))
            {
                return true;
            }
        }
    }

    /// <summary>Decodes a JPEG file containing an ISO/IEC 21496-1 or Ultra HDR gain map.</summary>
    public static GainMapImage Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken)
    {
        var baseReader = JpegReader.TryOpen(data) ?? throw JpegReader.Damaged(JpegDecoder.NoPixels);
        if (!baseReader.HasGainMap)
        {
            // If the primary JPEG carries an ISO 21496-1 APP2 segment with a higher minimum_version, report its version.
            if (baseReader.IsoGainMapSegment.Length >= 4)
            {
                var minVersion = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(baseReader.IsoGainMapSegment.Start, 2));
                if (minVersion != 0)
                {
                    throw new BitmapDecodeException(BitmapDecodeError.Unsupported, $"The JPEG gain map requires ISO/IEC 21496-1 version {minVersion}, which is not supported.");
                }
            }
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, "The JPEG file has no gain map.");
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
        if (!options.AllowIncomplete && !JpegDecoder.CanHaveAllPixels(baseReader, primaryData.Length))
        {
            throw JpegReader.Damaged(JpegDecoder.NoPixels);
        }
        if (!JpegDecoder.CanHaveAllPixels(mapReader, mapData.Length))
        {
            throw JpegReader.Damaged("The gain map image is missing pixels.");
        }

        using var baseSource = JpegDecoder.CreateSource(baseReader, baseProfile, baseScale, options.AllowIncomplete);
        var baseBitmap = baseSource.ReadBitmap(primaryData, orientation, options.Format, cancellationToken);

        // Gain map numbers are not colors: pass ColorProfile.Srgb with Gray8Srgb/Rgba8Srgb so RowWriter copies raw 8-bit samples
        // without ICC conversion, sRGB transfer tables, or dithering. Always require the secondary gain map to be complete so
        // partial RGB scans cannot turn into transparent (Straight) bitmaps.
        using var mapSource = JpegDecoder.CreateSource(mapReader, ColorProfile.Srgb, mapScale, allowIncomplete: false);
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
            if (xmp.Length > XmpXmlReader.MaxLength || xmp.IndexOf("GainMap"u8) < 0)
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

    internal static bool TryParseGContainerGainMapRange(ReadOnlySpan<byte> xmp, int primaryEnd, int fileLength, out int mapStart, out int mapLength)
    {
        mapStart = 0;
        mapLength = 0;

        var reader = new XmpXmlReader(xmp);
        var inDirectory = false;
        var itemIndex = 0;
        long offset = primaryEnd;

        while (true)
        {
            var token = reader.Read();
            if (token is XmpXmlReader.Token.End or XmpXmlReader.Token.Error)
            {
                return false;
            }
            if (token == XmpXmlReader.Token.EndElement && reader.IsElement(ContainerNamespace, "Directory"u8))
            {
                return false;
            }
            if (token != XmpXmlReader.Token.StartElement)
            {
                continue;
            }
            if (reader.IsElement(ContainerNamespace, "Directory"u8))
            {
                inDirectory = true;
                continue;
            }
            if (!inDirectory)
            {
                continue;
            }
            if (reader.IsElement(ContainerNamespace, "Item"u8))
            {
                if (++itemIndex > MaxGContainerItems)
                {
                    return false;
                }

                if (!TryReadGContainerItem(ref reader, out var isPrimary, out var isGainMap, out var isJpegMime, out var itemLength, out var padding))
                {
                    return false;
                }

                if (itemIndex == 1)
                {
                    if (!isPrimary || padding > fileLength - offset)
                    {
                        return false;
                    }
                    offset += padding;
                    continue;
                }

                if (itemLength > fileLength - offset)
                {
                    return false;
                }

                if (isGainMap && isJpegMime)
                {
                    if (itemLength < 4 || offset < primaryEnd || itemLength > int.MaxValue)
                    {
                        return false;
                    }
                    mapStart = (int)offset;
                    mapLength = (int)itemLength;
                    return true;
                }

                // Per Android Ultra HDR v1.1 GContainer spec, Item:Length="0" on a non-Primary item shares the preceding resource.
                offset += itemLength;
                if (padding > fileLength - offset)
                {
                    return false;
                }
                offset += padding;
            }
        }
    }

    private static bool TryReadGContainerItem(
        ref XmpXmlReader reader,
        out bool isPrimary,
        out bool isGainMap,
        out bool isJpegMime,
        out long length,
        out long padding)
    {
        isPrimary = false;
        isGainMap = false;
        isJpegMime = true;
        length = 0;
        padding = 0;

        if (!ReadGContainerAttributes(ref reader, ref isPrimary, ref isGainMap, ref isJpegMime, ref length, ref padding))
        {
            return false;
        }
        if (reader.IsEmptyElement)
        {
            return true;
        }

        var itemDepth = reader.Depth;
        Span<byte> buf = stackalloc byte[128];
        while (true)
        {
            var token = reader.Read();
            if (token is XmpXmlReader.Token.End or XmpXmlReader.Token.Error)
            {
                return false;
            }
            if (token == XmpXmlReader.Token.EndElement && reader.Depth < itemDepth)
            {
                return true;
            }
            if (token != XmpXmlReader.Token.StartElement)
            {
                continue;
            }

            // Support expanded RDF/XML: <Container:Item><rdf:Description Item:Semantic="GainMap" .../></Container:Item>
            if (reader.IsElement(RdfNamespace, "Description"u8))
            {
                if (!ReadGContainerAttributes(ref reader, ref isPrimary, ref isGainMap, ref isJpegMime, ref length, ref padding))
                {
                    return false;
                }
                continue;
            }

            if (reader.IsInNamespace(ItemNamespace))
            {
                var local = reader.LocalName;
                if (local.SequenceEqual("Semantic"u8))
                {
                    if (!TryReadElementText(ref reader, buf, out var len)) return false;
                    var text = buf[..len];
                    isPrimary = text.SequenceEqual("Primary"u8);
                    isGainMap = text.SequenceEqual("GainMap"u8);
                }
                else if (local.SequenceEqual("Mime"u8))
                {
                    if (!TryReadElementText(ref reader, buf, out var len)) return false;
                    var text = buf[..len];
                    isJpegMime = text.IsEmpty || XmpXmlReader.ValueEqualsAsciiIgnoreCase(text, isCdata: true, "image/jpeg"u8);
                }
                else if (local.SequenceEqual("Length"u8))
                {
                    if (!TryReadElementText(ref reader, buf, out var len)
                        || !XmpXmlReader.TryParseNonNegativeLong(buf[..len], isCdata: true, out length))
                    {
                        return false;
                    }
                }
                else if (local.SequenceEqual("Padding"u8))
                {
                    if (!TryReadElementText(ref reader, buf, out var len)
                        || !XmpXmlReader.TryParseNonNegativeLong(buf[..len], isCdata: true, out padding))
                    {
                        return false;
                    }
                }
            }
        }
    }

    private static bool ReadGContainerAttributes(
        ref XmpXmlReader reader,
        ref bool isPrimary,
        ref bool isGainMap,
        ref bool isJpegMime,
        ref long length,
        ref long padding)
    {
        if (reader.TryGetAttribute(ItemNamespace, "Semantic"u8, out var sem))
        {
            isPrimary = XmpXmlReader.ValueEquals(sem, isCdata: false, "Primary"u8);
            isGainMap = XmpXmlReader.ValueEquals(sem, isCdata: false, "GainMap"u8);
        }
        if (reader.TryGetAttribute(ItemNamespace, "Mime"u8, out var mime))
        {
            isJpegMime = mime.IsEmpty || XmpXmlReader.ValueEqualsAsciiIgnoreCase(mime, isCdata: false, "image/jpeg"u8);
        }
        if (reader.TryGetAttribute(ItemNamespace, "Length"u8, out var lenRaw))
        {
            if (!XmpXmlReader.TryParseNonNegativeLong(lenRaw, isCdata: false, out length))
            {
                return false;
            }
        }
        if (reader.TryGetAttribute(ItemNamespace, "Padding"u8, out var padRaw))
        {
            if (!XmpXmlReader.TryParseNonNegativeLong(padRaw, isCdata: false, out padding))
            {
                return false;
            }
        }
        return true;
    }

    private static bool HasSecondaryGainMapMetadata(ReadOnlySpan<byte> mapData, JpegReader mapReader)
    {
        if (mapReader.IsoGainMapSegment.Length >= MinFullIsoMetadataLength)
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
        // ISO/IEC 21496-1 wins when a full ISO metadata block (>= 5 bytes) is present (Ultra HDR v1.1).
        // A 4-byte version-only ISO block falls through to XMP if present.
        if (mapReader.IsoGainMapSegment.Length >= MinFullIsoMetadataLength)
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
        if (payload.Length < MinFullIsoMetadataLength)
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
                channels[c] = new GainMapChannel { MinStops = min, MaxStops = max, Gamma = gamma, BaseOffset = baseOffset, AlternateOffset = alternateOffset };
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
                channels[c] = new GainMapChannel { MinStops = min, MaxStops = max, Gamma = gamma, BaseOffset = baseOffset, AlternateOffset = alternateOffset };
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
        var primaries = ResolvePrimariesFromProfile(useBaseColorSpace ? baseRawProfile : (mapRawProfile ?? baseRawProfile));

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
    /// Parses Adobe Gain Map Specification v1.0 / Ultra HDR v1.1 XMP <c>hdrgm:</c> metadata.
    /// Defaults per spec §"Gain Map Metadata": <c>GainMapMin = 0</c>, <c>Gamma = 1</c>,
    /// <c>OffsetSDR = OffsetHDR = 1/64</c>, <c>HDRCapacityMin = 0</c>, <c>BaseRenditionIsHDR = false</c>.
    /// </summary>
    internal static bool TryParseXmpMetadata(ReadOnlySpan<byte> xmp, ColorProfile? baseRawProfile, out GainMapMetadata metadata)
    {
        metadata = default;
        if (xmp.IsEmpty || xmp.Length > XmpXmlReader.MaxLength || xmp.IndexOf("hdr-gain-map"u8) < 0)
        {
            return false;
        }

        var hasVersion = false;
        var versionIs10 = false;
        double[]? gainMapMin = null;
        double[]? gainMapMax = null;
        double[]? gamma = null;
        double[]? offsetSdr = null;
        double[]? offsetHdr = null;
        double? hdrCapacityMin = null;
        double? hdrCapacityMax = null;
        bool? baseRenditionIsHdr = null;

        var reader = new XmpXmlReader(xmp);
        while (true)
        {
            var token = reader.Read();
            if (token == XmpXmlReader.Token.End)
            {
                break;
            }
            if (token == XmpXmlReader.Token.Error)
            {
                throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The XMP gain map metadata is malformed.");
            }
            if (token != XmpXmlReader.Token.StartElement)
            {
                continue;
            }

            var attrCursor = 0;
            while (reader.TryNextAttribute(ref attrCursor, HdrgmNamespace, out var attrName, out var attrValue))
            {
                if (attrName.SequenceEqual("Version"u8))
                {
                    hasVersion = true;
                    versionIs10 = XmpXmlReader.ValueEquals(attrValue, isCdata: false, "1.0"u8);
                }
                else if (attrName.SequenceEqual("GainMapMin"u8))
                {
                    gainMapMin = [ParseDouble(attrValue, isCdata: false, "GainMapMin")];
                }
                else if (attrName.SequenceEqual("GainMapMax"u8))
                {
                    gainMapMax = [ParseDouble(attrValue, isCdata: false, "GainMapMax")];
                }
                else if (attrName.SequenceEqual("Gamma"u8))
                {
                    gamma = [ParseDouble(attrValue, isCdata: false, "Gamma")];
                }
                else if (attrName.SequenceEqual("OffsetSDR"u8))
                {
                    offsetSdr = [ParseDouble(attrValue, isCdata: false, "OffsetSDR")];
                }
                else if (attrName.SequenceEqual("OffsetHDR"u8))
                {
                    offsetHdr = [ParseDouble(attrValue, isCdata: false, "OffsetHDR")];
                }
                else if (attrName.SequenceEqual("HDRCapacityMin"u8))
                {
                    hdrCapacityMin = ParseDouble(attrValue, isCdata: false, "HDRCapacityMin");
                }
                else if (attrName.SequenceEqual("HDRCapacityMax"u8))
                {
                    hdrCapacityMax = ParseDouble(attrValue, isCdata: false, "HDRCapacityMax");
                }
                else if (attrName.SequenceEqual("BaseRenditionIsHDR"u8))
                {
                    baseRenditionIsHdr = ParseBool(attrValue, isCdata: false, "BaseRenditionIsHDR");
                }
            }

            if (!reader.IsInNamespace(HdrgmNamespace))
            {
                continue;
            }

            var localName = reader.LocalName;
            if (localName.SequenceEqual("Version"u8))
            {
                hasVersion = true;
                versionIs10 = TryReadElementTextMatches(ref reader, "1.0"u8);
            }
            else if (localName.SequenceEqual("GainMapMin"u8))
            {
                gainMapMin = ReadXmpChannelList(ref reader, "GainMapMin");
            }
            else if (localName.SequenceEqual("GainMapMax"u8))
            {
                gainMapMax = ReadXmpChannelList(ref reader, "GainMapMax");
            }
            else if (localName.SequenceEqual("Gamma"u8))
            {
                gamma = ReadXmpChannelList(ref reader, "Gamma");
            }
            else if (localName.SequenceEqual("OffsetSDR"u8))
            {
                offsetSdr = ReadXmpChannelList(ref reader, "OffsetSDR");
            }
            else if (localName.SequenceEqual("OffsetHDR"u8))
            {
                offsetHdr = ReadXmpChannelList(ref reader, "OffsetHDR");
            }
            else if (localName.SequenceEqual("HDRCapacityMin"u8))
            {
                hdrCapacityMin = ReadElementDouble(ref reader, "HDRCapacityMin");
            }
            else if (localName.SequenceEqual("HDRCapacityMax"u8))
            {
                hdrCapacityMax = ReadElementDouble(ref reader, "HDRCapacityMax");
            }
            else if (localName.SequenceEqual("BaseRenditionIsHDR"u8))
            {
                baseRenditionIsHdr = ReadElementBool(ref reader, "BaseRenditionIsHDR");
            }
        }

        if (!hasVersion && gainMapMax is null && hdrCapacityMax is null)
        {
            return false;
        }
        if (!hasVersion || !versionIs10)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Unsupported, "The XMP gain map version is not supported.");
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

        // Per Android Ultra HDR v1.1 §"Gain Map Metadata": HDRCapacityMin >= 0, HDRCapacityMax > HDRCapacityMin,
        // and OffsetSDR/OffsetHDR >= 0.
        if (!(capMin >= 0.0 && capMax > capMin && double.IsFinite(capMin) && double.IsFinite(capMax)))
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The XMP HDRCapacityMin and HDRCapacityMax values are invalid.");
        }
        for (var i = 0; i < 3; i++)
        {
            if (sdrOffsetArr[i] < 0.0 || hdrOffsetArr[i] < 0.0)
            {
                throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The XMP OffsetSDR and OffsetHDR values cannot be negative.");
            }
        }

        // Per Adobe Gain Map Spec v1.0 / ISO 21496-1 mapping: when BaseRenditionIsHDR is true,
        // the base headroom is HDRCapacityMax and alternate headroom is HDRCapacityMin, and offsets swap.
        var baseHeadroom = Math.Pow(2.0, isHdrBase ? capMax : capMin);
        var alternateHeadroom = Math.Pow(2.0, isHdrBase ? capMin : capMax);
        var baseOffsets = isHdrBase ? hdrOffsetArr : sdrOffsetArr;
        var alternateOffsets = isHdrBase ? sdrOffsetArr : hdrOffsetArr;

        metadata = new GainMapMetadata
        {
            Red = new GainMapChannel { MinStops = minArr[0], MaxStops = maxArr[0], Gamma = gammaArr[0], BaseOffset = baseOffsets[0], AlternateOffset = alternateOffsets[0] },
            Green = new GainMapChannel { MinStops = minArr[1], MaxStops = maxArr[1], Gamma = gammaArr[1], BaseOffset = baseOffsets[1], AlternateOffset = alternateOffsets[1] },
            Blue = new GainMapChannel { MinStops = minArr[2], MaxStops = maxArr[2], Gamma = gammaArr[2], BaseOffset = baseOffsets[2], AlternateOffset = alternateOffsets[2] },
            BaseHeadroom = baseHeadroom,
            AlternateHeadroom = alternateHeadroom,
            Primaries = ResolvePrimariesFromProfile(baseRawProfile),
        };
        ValidateDecodedMetadata(metadata);
        return true;
    }

    private static double[] ReadXmpChannelList(ref XmpXmlReader reader, string name)
    {
        if (reader.IsEmptyElement)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} is empty.");
        }

        var values = new double[3];
        var count = 0;
        var sawList = false;
        var hasDirectValue = false;
        var directValue = 0.0;
        var elemDepth = reader.Depth;

        while (true)
        {
            var token = reader.Read();
            if (token is XmpXmlReader.Token.End or XmpXmlReader.Token.Error)
            {
                throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} is malformed.");
            }
            if (token == XmpXmlReader.Token.EndElement && reader.Depth < elemDepth)
            {
                break;
            }
            if (token == XmpXmlReader.Token.StartElement && reader.IsElement(RdfNamespace, "li"u8))
            {
                sawList = true;
                if (count >= 3)
                {
                    throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map list {name} has more than 3 channels.");
                }
                values[count++] = ReadElementDouble(ref reader, name);
            }
            else if (!sawList && token == XmpXmlReader.Token.Text)
            {
                directValue = ParseDouble(reader.RawText, reader.IsCdata, name);
                hasDirectValue = true;
            }
        }

        if (sawList)
        {
            return values[..count];
        }
        if (hasDirectValue)
        {
            return [directValue];
        }
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} has no value.");
    }

    private static double ReadElementDouble(ref XmpXmlReader reader, string name)
    {
        Span<byte> buf = stackalloc byte[128];
        if (!TryReadElementText(ref reader, buf, out var len) || len == 0)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} has no value.");
        }
        return ParseDouble(buf[..len], isCdata: true, name);
    }

    private static bool ReadElementBool(ref XmpXmlReader reader, string name)
    {
        Span<byte> buf = stackalloc byte[128];
        if (!TryReadElementText(ref reader, buf, out var len) || len == 0)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map element {name} has no value.");
        }
        return ParseBool(buf[..len], isCdata: true, name);
    }

    private static bool TryReadElementTextMatches(ref XmpXmlReader reader, ReadOnlySpan<byte> expected)
    {
        Span<byte> buf = stackalloc byte[128];
        return TryReadElementText(ref reader, buf, out var len) && buf[..len].SequenceEqual(expected);
    }

    private static bool TryReadElementText(ref XmpXmlReader reader, scoped Span<byte> destination, out int written)
    {
        written = 0;
        if (reader.IsEmptyElement)
        {
            return true;
        }

        Span<byte> chunk = stackalloc byte[128];
        var depth = reader.Depth;

        while (true)
        {
            var token = reader.Read();
            if (token is XmpXmlReader.Token.End or XmpXmlReader.Token.Error)
            {
                return false;
            }
            if (token == XmpXmlReader.Token.EndElement && reader.Depth < depth)
            {
                break;
            }
            if (token == XmpXmlReader.Token.Text)
            {
                if (!XmpXmlReader.TryDecodeValue(reader.RawText, reader.IsCdata, chunk, out var part))
                {
                    return false;
                }
                if (written + part.Length > destination.Length)
                {
                    return false;
                }
                part.CopyTo(destination[written..]);
                written += part.Length;
            }
        }
        return true;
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

    private static double ParseDouble(ReadOnlySpan<byte> raw, bool isCdata, string name)
        => XmpXmlReader.TryParseDouble(raw, isCdata, out var value)
            ? value
            : throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map property {name} has an invalid number.");

    private static bool ParseBool(ReadOnlySpan<byte> raw, bool isCdata, string name)
    {
        if (XmpXmlReader.ValueEqualsAsciiIgnoreCase(raw, isCdata, "true"u8))
        {
            return true;
        }
        if (XmpXmlReader.ValueEqualsAsciiIgnoreCase(raw, isCdata, "false"u8))
        {
            return false;
        }
        throw new BitmapDecodeException(BitmapDecodeError.Damaged, $"The XMP gain map property {name} has an invalid boolean.");
    }

    private static ColorPrimaries ResolvePrimariesFromProfile(ColorProfile? profile)
    {
        // An untagged JPEG is sRGB (never Automatic, so decoding to Rgba8DisplayP3 still applies gains in sRGB).
        if (profile is null)
        {
            return ColorPrimaries.Srgb;
        }
        // LUT-based (A2B0/A2B1) RGB profiles have Tables != null and ToSrgb == null; do not misclassify them as sRGB.
        if (!profile.IsSupported || profile.Model != ColorModel.Rgb || profile.Tables is not null)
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
}
