// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Collects a file from a stream, and stops when it has more bytes than allowed.</summary>
internal sealed class FileContent
{
    private readonly int _maxLength;
    private byte[] _data;
    private int _length;
    private bool _isEnd;

    public FileContent(Stream stream, BitmapDecodeOptions options)
    {
        _maxLength = (int)Math.Min(options.MaxMemory, Array.MaxLength - 1);

        // The length is only a hint. One byte more finds the end without a larger array.
        var length = stream.CanSeek ? stream.Length - stream.Position : 0;
        if (length > _maxLength)
        {
            throw TooLong();
        }
        _data = GC.AllocateUninitializedArray<byte>((int)Math.Clamp(length, Math.Min(16 * 1024, _maxLength), _maxLength) + 1);
    }

    /// <summary>Gets where to write the next bytes.</summary>
    public Memory<byte> Free => _data.AsMemory(_length);

    /// <summary>Gets the bytes until now.</summary>
    public ReadOnlyMemory<byte> Data => _data.AsMemory(0, _length);

    /// <summary>Makes place for more bytes.</summary>
    /// <returns><c>false</c> at the end of the stream.</returns>
    public bool Prepare()
    {
        if (_length > _maxLength)
        {
            throw TooLong();
        }
        if (!_isEnd && _length == _data.Length)
        {
            Array.Resize(ref _data, (int)Math.Min(_maxLength + 1L, _length * 2L));
        }
        return !_isEnd;
    }

    /// <summary>Adds the bytes that were written into <see cref="Free"/>.</summary>
    /// <param name="count">Their number. 0 is the end of the stream.</param>
    public void Add(int count)
    {
        _length += count;
        _isEnd = count == 0;
    }

    private BitmapDecodeException TooLong()
        => new(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The file has more than {_maxLength:N0} bytes, the most that {nameof(BitmapDecodeOptions)}.{nameof(BitmapDecodeOptions.MaxMemory)} allows."));
}
