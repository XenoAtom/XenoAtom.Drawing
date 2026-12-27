// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>A copy of a rectangle of a <see cref="DrawingSurface"/> at the moment of <see cref="DrawingSurface.BeginRead"/>.</summary>
/// <remarks>
/// On a GPU the copy can be in progress. You can use and dispose the read on another thread while drawing on the surface.
/// The read stays valid after the surface is disposed. Dispose the read before the renderer.
/// Disposing any copy of this value ends the read for all of them.
/// </remarks>
public readonly struct SurfaceRead : IDisposable
{
    private readonly SurfaceReadBuffer? _buffer;
    private readonly long _id;

    internal SurfaceRead(SurfaceReadBuffer buffer, long id) => (_buffer, _id) = (buffer, id);

    private SurfaceReadBuffer Buffer => _buffer ?? throw new ObjectDisposedException(nameof(SurfaceRead));

    /// <summary>Gets the width and height in pixels of the read area.</summary>
    /// <exception cref="ObjectDisposedException">The read is empty or disposed.</exception>
    public Size32 Size => Buffer.GetTransfer(_id).Size;

    /// <summary>Gets the pixel format requested for the read.</summary>
    /// <exception cref="ObjectDisposedException">The read is empty or disposed.</exception>
    public BitmapFormat Format => Buffer.GetTransfer(_id).Format;

    /// <summary>Gets the alpha interpretation requested for the read.</summary>
    /// <exception cref="ObjectDisposedException">The read is empty or disposed.</exception>
    public BitmapAlpha Alpha => Buffer.GetTransfer(_id).Alpha;

    /// <summary>Gets whether <see cref="CopyTo(Span{byte})"/> can copy the pixels without waiting for the GPU.</summary>
    /// <exception cref="ObjectDisposedException">The read is empty or disposed, or its renderer is disposed.</exception>
    public bool IsCompleted => Buffer.IsCompleted(_id);

    /// <summary>Waits if needed and copies the rows one after the other, the top row first.</summary>
    /// <param name="pixels">Where to write the bytes in the requested format.</param>
    /// <exception cref="ArgumentException">There is not enough room for the rows.</exception>
    /// <exception cref="ObjectDisposedException">The read is empty or disposed, or its renderer is disposed.</exception>
    public void CopyTo(Span<byte> pixels) => Buffer.CopyTo(_id, pixels, null);

    /// <summary>Waits if needed and copies the rows with a given distance between them.</summary>
    /// <param name="pixels">Where to write the bytes in the requested format. Bytes between the rows stay as they were.</param>
    /// <param name="stride">The distance in bytes from the start of one row to the start of the next.</param>
    /// <exception cref="ArgumentOutOfRangeException">The stride is shorter than one row.</exception>
    /// <inheritdoc cref="CopyTo(Span{byte})" path="/exception"/>
    public void CopyTo(Span<byte> pixels, int stride) => Buffer.CopyTo(_id, pixels, stride);

    /// <summary>Releases the read without waiting for the GPU.</summary>
    public void Dispose() => _buffer?.End(_id);
}

/// <summary>Memory for one read at a time. An old ticket cannot release the next use of the same memory.</summary>
internal abstract class SurfaceReadBuffer
{
    private readonly Lock _lock = new();
    // One reference for the surface and one for the current read. The surface can let go without waiting for CopyTo.
    private int _references = 1;
    private long _id;
    private SurfaceTransfer _transfer;

    protected abstract bool Completed { get; }
    protected virtual bool Fits(Rect32 area) => true;
    protected abstract void Begin(SurfacePixels source, Rect32 area);
    protected abstract void Copy(in SurfaceTransfer transfer, Span<byte> pixels, int stride);
    protected abstract void Release();

    public bool TryBegin(SurfacePixels source, Rect32 area, in SurfaceTransfer transfer, out SurfaceRead read)
    {
        read = default;
        if (!_lock.TryEnter())
        {
            return false;
        }
        try
        {
            if (_references != 1 || !Fits(area) || !Completed)
            {
                return false;
            }
            Begin(source, area);
            _transfer = transfer;
            _references++;
            read = new(this, _id);
            return true;
        }
        finally
        {
            _lock.Exit();
        }
    }

    public SurfaceTransfer GetTransfer(long id)
    {
        lock (_lock)
        {
            Check(id);
            return _transfer;
        }
    }

    public bool IsCompleted(long id)
    {
        lock (_lock)
        {
            Check(id);
            return Completed;
        }
    }

    public void CopyTo(long id, Span<byte> pixels, int? stride)
    {
        lock (_lock)
        {
            Check(id);
            var step = stride ?? _transfer.RowLength;
            BitmapMemory.CheckSource<byte>(pixels, step, _transfer.Size, _transfer.RowLength, nameof(pixels));
            Copy(_transfer, pixels, step);
        }
    }

    private void Check(long id) => ObjectDisposedException.ThrowIf(id != _id, typeof(SurfaceRead));

    public void End(long id)
    {
        lock (_lock)
        {
            if (id == _id)
            {
                _id++;
                ReleaseReference();
            }
        }
    }

    public void Close() => ReleaseReference();

    private void ReleaseReference()
    {
        if (Interlocked.Decrement(ref _references) == 0)
        {
            Release();
        }
    }
}
