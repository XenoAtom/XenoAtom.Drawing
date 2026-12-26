// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers.Binary;

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>Reads the bytes of a font from the start to the end. Nothing is read behind the end: each method throws there.</summary>
internal ref struct FontDataReader(ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> _rest = data;

    /// <summary>Gets how many bytes are left.</summary>
    public readonly int Length => _rest.Length;

    /// <summary>Reads some bytes.</summary>
    /// <param name="length">How many. Any number is allowed, because it can come from the file.</param>
    /// <exception cref="InvalidDataException">There are not so many.</exception>
    public ReadOnlySpan<byte> Read(uint length)
    {
        if (length > (uint)_rest.Length)
        {
            throw new InvalidDataException("The font ends too early.");
        }
        var data = _rest[..(int)length];
        _rest = _rest[(int)length..];
        return data;
    }

    /// <inheritdoc cref="Read"/>
    public byte ReadByte() => Read(1)[0];

    /// <inheritdoc cref="Read"/>
    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(Read(2));

    /// <inheritdoc cref="Read"/>
    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(Read(4));

    /// <summary>Reads a number that WOFF2 stores in 1 to 5 bytes, a <c>UIntBase128</c>.</summary>
    /// <exception cref="InvalidDataException">The bytes are not such a number.</exception>
    public uint ReadBase128()
    {
        ulong value = 0;
        for (var i = 0; i < 5; i++)
        {
            var next = ReadByte();
            if (i == 0 && next == 0x80)
            {
                break; // A zero in front
            }

            value = value << 7 | (uint)(next & 0x7F);
            if (next < 0x80)
            {
                return value <= uint.MaxValue ? (uint)value : throw CreateNumberException();
            }
        }
        throw CreateNumberException();
    }

    /// <summary>Reads a number up to 65,535 that WOFF2 stores in 1 to 3 bytes, a <c>255UInt16</c>.</summary>
    /// <exception cref="InvalidDataException">The font ends too early.</exception>
    public int ReadPacked16() => ReadByte() switch
    {
        253 => ReadUInt16(),
        254 => 506 + ReadByte(),
        255 => 253 + ReadByte(),
        var value => value,
    };

    private static InvalidDataException CreateNumberException() => new("The font has a length that is not a valid number.");
}
