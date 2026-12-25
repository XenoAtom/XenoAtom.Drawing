using System.Buffers.Binary;
using System.IO.Compression;

namespace XenoAtom.Drawing.Testing;

/// <summary>Writes a simple PNG, so that a person can look at what a test has seen.</summary>
public static class PngFile
{
    /// <summary>Writes a picture with 8 bits for red, green and blue, row by row from the top.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The width or height is not positive.</exception>
    /// <exception cref="OverflowException">The image does not fit in an array.</exception>
    /// <exception cref="ArgumentException">The number of pixels does not match the size.</exception>
    public static void Write(string path, int width, int height, IEnumerable<(byte Red, byte Green, byte Blue)> pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var rows = new byte[checked(height * (1 + width * 3))];
        var (index, column) = (0, 0);
        foreach (var (red, green, blue) in pixels)
        {
            if (index == rows.Length)
            {
                throw new ArgumentException("There are too many pixels.", nameof(pixels));
            }
            // Each row starts with its filter: none.
            index += column == 0 ? 1 : 0;
            column = (column + 1) % width;
            (rows[index++], rows[index++], rows[index++]) = (red, green, blue);
        }

        if (index != rows.Length)
        {
            throw new ArgumentException("There are too few pixels.", nameof(pixels));
        }

        var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(rows);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 2);

        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(file, "IHDR"u8, header);
        WriteChunk(file, "IDAT"u8, compressed.ToArray());
        WriteChunk(file, "IEND"u8, []);
    }

    private static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(type);
        stream.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~AddToCrc(AddToCrc(uint.MaxValue, type), data));
        stream.Write(number);
    }

    private static uint AddToCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc ^= value;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }
        return crc;
    }
}
