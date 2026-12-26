// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;

namespace XenoAtom.Drawing.Text.WebFonts;

/// <summary>Bytes that become more while a font is unpacked. They come from the shared pool.</summary>
/// <param name="limit">The largest number of bytes, at most <see cref="Array.MaxLength"/>.</param>
internal sealed class GrowingBytes(int limit) : IDisposable
{
    private byte[] _bytes = [];

    /// <summary>Gets the number of bytes.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the bytes. They can move when there are more.</summary>
    public Span<byte> AsSpan() => _bytes.AsSpan(0, Length);

    /// <summary>Gets a place behind the bytes. Its content does not count before <see cref="Advance"/>, and can be anything.</summary>
    /// <param name="length">How long it is at least. It can be more than what is allowed, because not all of it has to be used.</param>
    public Span<byte> GetFree(int length)
    {
        if (length > _bytes.Length - Length)
        {
            var size = Math.Max((long)Length + length, Math.Min(Array.MaxLength, 2L * _bytes.Length));
            var larger = size <= Array.MaxLength ? ArrayPool<byte>.Shared.Rent((int)size) : throw CreateLimitException(limit);
            AsSpan().CopyTo(larger);
            Dispose();
            _bytes = larger;
        }
        return _bytes.AsSpan(Length);
    }

    /// <summary>Adds the first bytes of the free place.</summary>
    /// <exception cref="InvalidDataException">There are more bytes than allowed.</exception>
    public void Advance(int length)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)length, (uint)(_bytes.Length - Length));
        Length = length <= limit - Length ? Length + length : throw CreateLimitException(limit);
    }

    /// <summary>Creates the exception for a font that is too large.</summary>
    public static InvalidDataException CreateLimitException(int limit)
        => new($"The font has more than the {limit} bytes that are allowed when it is unpacked.");

    /// <summary>Gives the memory back. The length stays.</summary>
    public void Dispose()
    {
        if (_bytes.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_bytes);
            _bytes = [];
        }
    }
}
