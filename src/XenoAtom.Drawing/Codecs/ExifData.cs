// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Codecs;

/// <summary>What EXIF data says about how an image is shown. All of it can be missing.</summary>
/// <param name="Orientation">How to turn the image.</param>
/// <param name="Density">The pixels per inch of the stored image.</param>
/// <param name="PixelSize">The size that the image should have. Web pages show it so if it fits to the density.</param>
internal readonly record struct ExifData(BitmapOrientation Orientation, SizeF64? Density, Size32? PixelSize)
{
    private const ushort OrientationTag = 0x0112;
    private const ushort DensityXTag = 0x011A;
    private const ushort DensityYTag = 0x011B;
    private const ushort DensityUnitTag = 0x0128;
    private const ushort DirectoryTag = 0x8769;
    private const ushort WidthTag = 0xA002;
    private const ushort HeightTag = 0xA003;

    // The density that an image has if nobody says another one
    private const double UsualDensity = 72;

    /// <summary>Gets what a file says that has no EXIF data.</summary>
    public static ExifData None => new(BitmapOrientation.Normal, null, null);

    /// <summary>Gets the density of the upright image.</summary>
    /// <param name="other">What the format of the file says beside the EXIF data, for the stored image.</param>
    public SizeF64? GetDensity(SizeF64? other) => (Density ?? other) is { } density ? Orientation.Turn(density) : null;

    /// <summary>Reads EXIF data.</summary>
    /// <param name="data">The data, which starts with the byte order. What is damaged counts as missing.</param>
    public static ExifData Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8 || !data.StartsWith("II*\0"u8) && !data.StartsWith("MM\0*"u8))
        {
            return None;
        }

        // The first directory describes the image, and one inside of it what the camera did. The others are about its thumbnail.
        var reader = new Reader(data, data[0] == 'I');
        var start = reader.ReadUInt32(4);
        var orientation = reader.Find(start, OrientationTag) is { Type: 3, Value: >= 1 and <= 8 } entry ? (BitmapOrientation)entry.Value : BitmapOrientation.Normal;

        // The unit is an inch or, with 3, a centimeter.
        var unitEntry = reader.Find(start, DensityUnitTag);
        var unit = unitEntry switch { null => 1, { Type: 3, Value: 2 } => 1, { Type: 3, Value: 3 } => 2.54, _ => 0 };
        var (x, y) = (reader.ReadFraction(reader.Find(start, DensityXTag)) * unit, reader.ReadFraction(reader.Find(start, DensityYTag)) * unit);
        SizeF64? density = x > 0 && y > 0 ? new(x, y) : null;

        // HTML ignores the size if the unit is missing, or is not an inch.
        Size32? pixelSize = null;
        if (unitEntry is { Type: 3, Value: 2 } && reader.Find(start, DirectoryTag) is { Type: 4 } directory
            && reader.Find(directory.Value, WidthTag) is { Type: 3 or 4, Value: > 0 and <= int.MaxValue } width
            && reader.Find(directory.Value, HeightTag) is { Type: 3 or 4, Value: > 0 and <= int.MaxValue } height)
        {
            pixelSize = new((int)width.Value, (int)height.Value);
        }
        return new(orientation, density, pixelSize);
    }

    /// <summary>Gets the size in which a web page shows the upright image, as the standard of HTML defines it.</summary>
    /// <param name="storedSize">The number of pixels in the file.</param>
    /// <returns>An empty size if it is the number of pixels.</returns>
    public Size32 GetNaturalSize(Size32 storedSize)
        => PixelSize is { } size && Density is { } density && GetLength(storedSize.Width, density.Width) == size.Width && GetLength(storedSize.Height, density.Height) == size.Height
            ? Orientation.Turn(size) : default;

    private static double GetLength(int pixelCount, double density) => Math.Round(pixelCount * UsualDensity / density, MidpointRounding.AwayFromZero);

    /// <summary>One value of a directory.</summary>
    /// <param name="Type">3 for a number with 16 bits, 4 for one with 32, and 5 for a fraction.</param>
    /// <param name="Value">The number, or the position of the fraction.</param>
    private readonly record struct Entry(ushort Type, uint Value);

    private readonly ref struct Reader(ReadOnlySpan<byte> data, bool isLittleEndian)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        public Entry? Find(uint position, ushort tag)
        {
            if (position > (uint)_data.Length - 2)
            {
                return null;
            }
            var count = ReadUInt16((int)position);
            for (var i = 0; i < count; i++)
            {
                if (position + 14L + i * 12 > _data.Length)
                {
                    break;
                }
                var start = (int)position + 2 + i * 12;
                if (ReadUInt16(start) == tag)
                {
                    var type = ReadUInt16(start + 2);
                    return new(type, type == 3 ? ReadUInt16(start + 8) : ReadUInt32(start + 8));
                }
            }
            return null;
        }

        public double ReadFraction(Entry? entry)
        {
            if (entry is not { Type: 5 } fraction || fraction.Value > (uint)_data.Length - 8)
            {
                return 0;
            }
            var position = (int)fraction.Value;
            return ReadUInt32(position + 4) is > 0 and var below ? ReadUInt32(position) / (double)below : 0;
        }

        public uint ReadUInt32(int position)
            => isLittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(_data[position..]) : BinaryPrimitives.ReadUInt32BigEndian(_data[position..]);

        private ushort ReadUInt16(int position)
            => isLittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(_data[position..]) : BinaryPrimitives.ReadUInt16BigEndian(_data[position..]);
    }
}
