// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Globalization;

namespace XenoAtom.Drawing.Codecs;

/// <summary>What all decoders of this library share: the file, and the checks of what a caller gives.</summary>
internal abstract class FileDecoder(BitmapDecodeOptions options) : BitmapDecoder(options)
{
    private byte[] _file = [];
    private int _length;
    private BitmapInfo? _info;
    private BitmapDecodeException? _failure;
    private bool _isDisposed;

    /// <inheritdoc />
    public sealed override BitmapInfo? Info => _info;

    /// <summary>Gets the file, as far as it has arrived.</summary>
    protected ReadOnlySpan<byte> File => _file.AsSpan(0, _length);

    /// <summary>Gets whether nothing follows after <see cref="File"/>.</summary>
    protected bool IsFileComplete { get; private set; }

    /// <summary>Gets how the rows of the file are turned.</summary>
    protected virtual BitmapOrientation Orientation => Options.IgnoreOrientation || _info is null ? BitmapOrientation.Normal : _info.Orientation;

    /// <inheritdoc />
    public sealed override BitmapDecodeStatus Update(ReadOnlySpan<byte> data, bool isFinalBlock)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ThrowIfFailed();
        if (IsFileComplete)
        {
            throw new InvalidOperationException("The file is already complete.");
        }

        try
        {
            Append(data);
            IsFileComplete = isFinalBlock;
            _info ??= ReadInfo();
            if (_info is not null)
            {
                return ReadFrames() ? BitmapDecodeStatus.Complete : BitmapDecodeStatus.NeedsData;
            }
            return isFinalBlock ? throw BitmapInfo.Incomplete() : BitmapDecodeStatus.NeedsHeader;
        }
        catch (BitmapDecodeException e)
        {
            _failure = e;
            throw;
        }
    }

    /// <inheritdoc />
    public sealed override BitmapFrameInfo GetFrame(int frameIndex)
    {
        CheckFrame(frameIndex, nameof(frameIndex));
        return GetFrameInfo(frameIndex);
    }

    /// <inheritdoc />
    public sealed override BitmapDecodeResult Decode(int frameIndex, WritableBitmap target, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        CheckFrame(frameIndex, nameof(frameIndex));
        ArgumentNullException.ThrowIfNull(target);
        if (target.Size != DecodedSize)
        {
            throw new ArgumentException($"The target has {target.Width} × {target.Height} pixels, but the image needs {DecodedSize.Width} × {DecodedSize.Height}.", nameof(target));
        }
        if (target.Alpha == BitmapAlpha.Opaque && target.Format.HasAlpha && _info!.HasAlpha)
        {
            throw new ArgumentException($"The image can have transparent pixels, so its target must not be {nameof(BitmapAlpha.Opaque)}. {nameof(CreateTarget)} makes one that fits.", nameof(target));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return DecodeFrame(frameIndex, target, cancellationToken);
    }

    /// <inheritdoc />
    public sealed override void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            Free();
            SetFile([]);
        }
    }

    /// <summary>Reads the header, and checks the limits. It is called again with more of the file as long as it returns <c>null</c>.</summary>
    protected abstract BitmapInfo? ReadInfo();

    /// <summary>Finds what is new after the header, without decoding pixels.</summary>
    /// <returns>Whether all frames have arrived.</returns>
    protected abstract bool ReadFrames();

    /// <summary>Gets what is known about a frame that exists.</summary>
    protected abstract BitmapFrameInfo GetFrameInfo(int index);

    /// <summary>Writes a frame that exists into a target that fits.</summary>
    protected abstract BitmapDecodeResult DecodeFrame(int frame, WritableBitmap target, CancellationToken cancellationToken);

    /// <summary>Gives all memory back. It is called once.</summary>
    protected abstract void Free();

    // The memory grows with what has arrived, not with what a header promises
    private void Append(ReadOnlySpan<byte> data)
    {
        var length = _length + (long)data.Length;
        if (length > Math.Min(Options.MaxBytes, Array.MaxLength))
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The file has more than {_length:N0} bytes. {nameof(BitmapDecodeOptions)}.{nameof(BitmapDecodeOptions.MaxBytes)} allows {Options.MaxBytes:N0}."));
        }
        if (length > _file.Length)
        {
            var file = ArrayPool<byte>.Shared.Rent((int)Math.Min(Math.Max(length, 2L * _length), Array.MaxLength));
            File.CopyTo(file);
            SetFile(file);
        }
        data.CopyTo(_file.AsSpan(_length));
        _length = (int)length;
    }

    private void SetFile(byte[] file)
    {
        if (_file.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_file);
        }
        _file = file;
    }

    /// <summary>Throws again what an earlier call has thrown, because the state after it means nothing.</summary>
    private void ThrowIfFailed()
    {
        if (_failure is not null)
        {
            throw new BitmapDecodeException(_failure.Error, _failure.Message, _failure);
        }
    }

    private void CheckFrame(int index, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, FrameCount, name);
    }
}
