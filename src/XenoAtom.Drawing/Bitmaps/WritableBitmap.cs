// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>An image in memory with pixels that change: a video, a plot, or what a program paints itself.</summary>
/// <remarks>
/// <para>
/// A <see cref="Bitmap"/> never changes. Use this type only when pixels do, and give the area that you change: a renderer then copies only this
/// area to the GPU, and draws only this part of the window again.
/// </para>
/// <para>
/// Many threads can use the same bitmap, for example one that decodes a video and one that draws. Only one of them has the pixels at a time:
/// <see cref="LockWrite(Rect32)"/> and <see cref="LockRead"/> wait until the other one is done. So nobody sees a half of a change.
/// </para>
/// </remarks>
[DebuggerDisplay("{Width} × {Height}, {Format}, {Alpha}")]
public sealed class WritableBitmap : ImageSource
{
    // How many changes are remembered apart from each other. One of an older revision gets the whole bitmap.
    internal const int HistoryLength = 16;

    private byte[] _pixels;
    private bool _isShared;
    private readonly Size32 _size;
    private readonly Lock _lock = new();

    // A reader or writer is a struct. Disposing any copy ends the access for all copies, even if the same thread enters again.
    private long _accessId;

    // The area of a change is at the index of its revision, modulo the length.
    private readonly Rect32[] _history = new Rect32[HistoryLength];

    // The revision in the upper 63 bits. The lowest bit says that somebody has seen it. Until then, the next change can join it: nobody can ask
    // for the difference between the two.
    private long _state = (1 << 1) | 1;

    /// <summary>Creates a bitmap whose pixels are all black, and transparent if it has an alpha.</summary>
    /// <param name="size">The width and the height, at least one pixel. They never change.</param>
    /// <param name="format">How the pixels are stored.</param>
    /// <param name="alpha">What their alpha means. A format without an alpha is <see cref="BitmapAlpha.Opaque"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive, or the format or the kind of alpha does not exist.</exception>
    /// <exception cref="ArgumentException">
    /// The format has no alpha, but <paramref name="alpha"/> says it has, or one bitmap cannot have so many pixels.
    /// </exception>
    public WritableBitmap(Size32 size, BitmapFormat format, BitmapAlpha alpha)
        : this(size, format, alpha, new byte[BitmapMemory.GetLength(size, format, alpha)])
    {
        if (alpha == BitmapAlpha.Opaque)
        {
            PixelKernels.FillAlpha(_pixels, format);
        }
    }

    /// <summary>Creates a bitmap that starts with the pixels of another one.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="bitmap"/> is null.</exception>
    public WritableBitmap(Bitmap bitmap)
        : this(Check(bitmap).Size, bitmap.Format, bitmap.Alpha, bitmap.Pixels.ToArray())
    {
        PeakLuminance = bitmap.PeakLuminance;
    }

    private WritableBitmap(Size32 size, BitmapFormat format, BitmapAlpha alpha, byte[] pixels)
    {
        _pixels = pixels;
        _size = size;
        Format = format;
        Alpha = alpha;
        Stride = size.Width * format.BytesPerPixel;
    }

    /// <inheritdoc />
    public override Size32 Size => _size;

    /// <summary>Gets the number of pixels in a row.</summary>
    public int Width => _size.Width;

    /// <summary>Gets the number of rows.</summary>
    public int Height => _size.Height;

    /// <summary>Gets how the pixels are stored.</summary>
    public BitmapFormat Format { get; }

    /// <summary>Gets what the alpha of the pixels means.</summary>
    public BitmapAlpha Alpha { get; }

    /// <summary>
    /// Gets the content peak luminance in candelas per square meter (such as PNG <c>cLLI</c> or <c>mDCV</c>), or <c>null</c> if unknown.
    /// Only kept for <see cref="BitmapFormat.RgbaF16Linear"/>, because the other formats end at normal white.
    /// </summary>
    /// <remarks>
    /// <see cref="Snapshot"/>, <see cref="ToBitmap"/> and sending across processes keep this value. Drawn directly, a <see cref="WritableBitmap"/> is not
    /// rolled off: light brighter than the headroom of the target is cut. To roll off highlights, draw the <see cref="Bitmap"/> from <see cref="ToBitmap"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The peak is not finite or is not greater than zero.</exception>
    /// <exception cref="ArgumentException">A peak is given for a format other than <see cref="BitmapFormat.RgbaF16Linear"/>.</exception>
    public double? PeakLuminance
    {
        get;
        init
        {
            if (value is { } peak)
            {
                if (!(peak > 0 && double.IsFinite(peak)))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The peak luminance must be a finite number greater than 0.");
                }
                if (Format != BitmapFormat.RgbaF16Linear)
                {
                    throw new ArgumentException("Only a bitmap in RgbaF16Linear can have a peak luminance.", nameof(value));
                }
            }
            field = value;
        }
    }

    /// <summary>Gets the bytes of all pixels, for a decoder that keeps them between two changes. Use them only while the bitmap is locked.</summary>
    internal byte[] LockedPixels => _pixels;

    /// <summary>Locks the bitmap for direct reading without returning a ref struct, for a renderer that keeps the lock until the frame ends.</summary>
    internal long EnterDirectRead()
    {
        Enter();
        return Revision;
    }

    /// <summary>Ends a direct read begun by <see cref="EnterDirectRead"/>.</summary>
    internal void ExitDirectRead() => Exit();

    /// <summary>Locks the bitmap for direct writing without returning a ref struct, for ordered locking with source bitmaps.</summary>
    internal void EnterDirectWrite()
    {
        Enter();
        if (_isShared)
        {
            try
            {
                _pixels = _pixels.AsSpan().ToArray();
                _isShared = false;
            }
            catch
            {
                Exit();
                throw;
            }
        }
    }

    /// <summary>Ends a direct write begun by <see cref="EnterDirectWrite"/> and records the changed area, if non-empty.</summary>
    internal void ExitDirectWrite(Rect32 changes)
    {
        if (!changes.IsEmpty)
        {
            EndWrite(changes);
        }
        Exit();
    }

    internal override bool IsOpaque => Alpha == BitmapAlpha.Opaque;

    /// <summary>Gets whether an internal <see cref="DrawingSurface"/> stores encoded half floats in this bitmap.</summary>
    internal bool IsEncodedFloat { get; init; }

    /// <summary>Gets the colors of an internal <see cref="DrawingSurface"/>, or null for ordinary bitmaps.</summary>
    internal ImageColors? SurfaceColors { get; init; }

    /// <inheritdoc />
    internal override ImageColors Colors => SurfaceColors ?? Format.Colors;

    /// <summary>Gets the number of bytes of a row, which is also the distance to the next one.</summary>
    public int Stride { get; }

    /// <summary>
    /// Gets a number that is larger after each change. It never waits, also while somebody writes. Two changes can have the same number when
    /// nobody has asked for it in between.
    /// </summary>
    /// <value>It starts at 1.</value>
    public long Revision => Interlocked.Or(ref _state, 1) >> 1;

    /// <summary>Locks the bitmap to change all pixels. End the change with <see cref="Writer.Dispose"/>, best with <c>using</c>.</summary>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public Writer LockWrite() => LockWrite(new Rect32(Point32.Zero, _size));

    /// <summary>Locks the bitmap to change an area. End the change with <see cref="Writer.Dispose"/>, best with <c>using</c>.</summary>
    /// <param name="area">The pixels that change. The right and the bottom edge are not part of it.</param>
    /// <remarks>
    /// It waits until no other thread reads or writes the bitmap. Other threads wait until the change has ended, also one that draws the bitmap, so
    /// keep it short. If it never ends, they wait forever.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The area is not completely in the bitmap, or it is empty.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public Writer LockWrite(Rect32 area)
    {
        if (!new Rect32(Point32.Zero, _size).Contains(area))
        {
            ThrowOutside(area);
        }
        return BeginWrite(area, replacesAll: false);
    }

    // A caller of LockWrite can read the old rows. Only Write promises to replace every byte of its area.
    private Writer BeginWrite(Rect32 area, bool replacesAll)
    {
        Enter();
        if (_isShared)
        {
            try
            {
                _pixels = replacesAll ? GC.AllocateUninitializedArray<byte>(_pixels.Length) : _pixels.AsSpan().ToArray();
                _isShared = false;
            }
            catch
            {
                Exit();
                throw;
            }
        }
        return new(this, area);
    }

    /// <summary>Copies pixels into an area. There is nothing to dispose.</summary>
    /// <param name="area">The pixels that change. The right and the bottom edge are not part of it.</param>
    /// <param name="pixels">The new pixels, the top row first, in the format of this bitmap. With <see cref="BitmapAlpha.Opaque"/>, their alpha is ignored.</param>
    /// <param name="stride">The number of bytes from the start of a row of <paramref name="pixels"/> to the start of the next one.</param>
    /// <exception cref="ArgumentOutOfRangeException">The area is not completely in the bitmap, it is empty, or the stride is shorter than a row.</exception>
    /// <exception cref="ArgumentException">There are too few pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public void Write(Rect32 area, ReadOnlySpan<byte> pixels, int stride)
    {
        if (!new Rect32(Point32.Zero, _size).Contains(area))
        {
            ThrowOutside(area);
        }
        var rowLength = area.Width * Format.BytesPerPixel;
        BitmapMemory.CheckSource(pixels, stride, area.Size, rowLength, nameof(pixels));

        using var writer = BeginWrite(area, replacesAll: area.Size == _size);
        for (var y = 0; y < area.Height; y++)
        {
            var row = writer.GetRow(y);
            pixels.Slice(checked((int)((long)y * stride)), rowLength).CopyTo(row);
            if (Alpha == BitmapAlpha.Opaque)
            {
                PixelKernels.FillAlpha(row, Format);
            }
        }
    }

    /// <summary>Locks the bitmap to read its pixels. End it with <see cref="Reader.Dispose"/>, best with <c>using</c>.</summary>
    /// <remarks>
    /// It waits until no other thread reads or writes the bitmap. Other threads wait until this one is done, so copy what you need and end. If it
    /// never ends, they wait forever.
    /// </remarks>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public Reader LockRead()
    {
        Enter();
        return new(this);
    }

    /// <summary>Shares the current pixels as a bitmap that never changes. The next writer takes a copy unless a call to <see cref="Write"/> replaces all pixels.</summary>
    /// <remarks>As with any write, a row of a writer must not be used after the writer is disposed.</remarks>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public Bitmap Snapshot()
    {
        using var reader = LockRead();
        var result = Bitmap.FromArray(_pixels, _size, Format, Alpha, PeakLuminance);
        _isShared = true;
        return result;
    }

    /// <summary>Copies the pixels as they are now into a bitmap that never changes, for example to save them.</summary>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    public Bitmap ToBitmap()
    {
        using var reader = LockRead();
        return Bitmap.FromArray(reader.Pixels.ToArray(), _size, Format, Alpha, PeakLuminance);
    }

    /// <summary>Saves the pixels as they are now as a file, with the default options of its format.</summary>
    /// <remarks>It takes a <see cref="Snapshot"/>, so other threads can change the bitmap while this one writes the file.</remarks>
    /// <param name="path">The path of the file. An existing one is replaced. The extension says which format it gets, such as <c>.png</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="NotSupportedException">No codec writes files with this extension, or the format cannot store such a bitmap.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not write the file.</exception>
    public void Save(string path) => Snapshot().Save(path);

    /// <summary>Saves the pixels as they are now as a file.</summary>
    /// <remarks>It takes a <see cref="Snapshot"/>, so other threads can change the bitmap while this one writes the file.</remarks>
    /// <param name="path">The path of the file. An existing one is replaced. Its extension does not matter.</param>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The program must not write the file.</exception>
    public void Save(string path, BitmapEncodeOptions options) => Snapshot().Save(path, options);

    /// <summary>Writes the pixels as they are now into a stream, as a file.</summary>
    /// <remarks>It takes a <see cref="Snapshot"/>, so other threads can change the bitmap while this one writes the file.</remarks>
    /// <param name="stream">The stream. It stays open.</param>
    /// <param name="options">The options of a format, such as <see cref="PngEncodeOptions"/>. Their type chooses it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are not valid for their codec.</exception>
    /// <exception cref="NotSupportedException">The format cannot store such a bitmap.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the bitmap.</exception>
    /// <exception cref="IOException">The stream cannot be written.</exception>
    public void Save(Stream stream, BitmapEncodeOptions options) => Snapshot().Save(stream, options);

    /// <inheritdoc />
    public override string ToString() => $"{nameof(WritableBitmap)} {Width} × {Height}, {Format}, {Alpha}";

    internal override Rect32 GetChangesSince(ref long revision)
    {
        if (Revision == revision)
        {
            return Rect32.Empty;
        }
        using var reader = LockRead();
        var changes = reader.GetChangesSince(revision);
        revision = reader.Revision;
        return changes;
    }

    private static Bitmap Check(Bitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        return bitmap;
    }

    [DoesNotReturn]
    private void ThrowOutside(Rect32 area) => throw new ArgumentOutOfRangeException(nameof(area), area, $"The area has to be in the bitmap of {Width} × {Height} pixels, and must not be empty.");

    private void Enter()
    {
        // The lock would let the same thread in once more, and it would then write what it reads.
        if (_lock.IsHeldByCurrentThread)
        {
            throw new InvalidOperationException("This thread already reads or writes this bitmap. Dispose the reader or the writer first.");
        }
        _lock.Enter();
    }

    // The writer still has the lock, and all pixels are written. It exits afterwards.
    private void EndWrite(Rect32 area)
    {
        var state = Interlocked.Read(ref _state);
        var revision = state >> 1;
        if ((state & 1) != 0)
        {
            revision++;
            _history[revision % HistoryLength] = area;
            Interlocked.Exchange(ref _state, revision << 1);
        }
        else
        {
            // Nobody has seen this revision until now. Whoever sees it from here on sees these pixels too.
            ref var last = ref _history[revision % HistoryLength];
            last = Rect32.Union(last, area);
        }
    }

    private void Exit()
    {
        _accessId++;
        _lock.Exit();
    }

    // The reader has the lock.
    private Rect32 GetChanges(long since, long revision)
    {
        if (since == revision)
        {
            return Rect32.Empty;
        }

        // The first revision is the whole bitmap. One from the future belongs to another bitmap.
        if (since < 1 || since > revision || revision - since > HistoryLength)
        {
            return new(Point32.Zero, _size);
        }

        var changes = Rect32.Empty;
        for (var i = since + 1; i <= revision; i++)
        {
            changes = Rect32.Union(changes, _history[i % HistoryLength]);
        }
        return changes;
    }

    /// <summary>Gives the pixels of an area to the one that changes them.</summary>
    /// <remarks>Disposing one copy ends the change for all copies. Do not keep a row beyond the change.</remarks>
    public ref struct Writer : IDisposable
    {
        private WritableBitmap? _bitmap;
        private readonly long _accessId;
        private readonly Rect32 _area;

        internal Writer(WritableBitmap bitmap, Rect32 area)
        {
            _bitmap = bitmap;
            _accessId = bitmap._accessId;
            _area = area;
        }

        /// <summary>Gets the area that changes.</summary>
        public readonly Rect32 Area => _area;

        /// <summary>Gets the bytes of a row of the area, without the pixels at its left and its right.</summary>
        /// <param name="y">The number of the row. The top one of the area is 0.</param>
        /// <remarks>With <see cref="BitmapAlpha.Opaque"/>, write the full alpha, or set the top two bits of <see cref="BitmapFormat.Rgb10Srgb"/>.</remarks>
        /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
        /// <exception cref="ObjectDisposedException">The change has ended.</exception>
        public readonly Span<byte> GetRow(int y)
        {
            ObjectDisposedException.ThrowIf(_bitmap is null || _bitmap._accessId != _accessId, typeof(Writer));
            ArgumentOutOfRangeException.ThrowIfNegative(y);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, _area.Height);
            var bytesPerPixel = _bitmap.Format.BytesPerPixel;
            return _bitmap._pixels.AsSpan((_area.Top + y) * _bitmap.Stride + _area.Left * bytesPerPixel, _area.Width * bytesPerPixel);
        }

        /// <summary>Gets all pixels of the bitmap, for a renderer that only changes the ones in the area.</summary>
        internal readonly BitmapSpan Target
        {
            get
            {
                ObjectDisposedException.ThrowIf(_bitmap is null || _bitmap._accessId != _accessId, typeof(Writer));
                return new(_bitmap._size, _bitmap.Format, _bitmap.Alpha, _bitmap._pixels, _bitmap.Stride);
            }
        }

        /// <summary>Ends the change, and lets other threads read and write. Do not use the rows any more.</summary>
        public void Dispose()
        {
            var bitmap = _bitmap;
            _bitmap = null;
            if (bitmap is not null && bitmap._accessId == _accessId)
            {
                bitmap.EndWrite(_area);
                bitmap.Exit();
            }
        }

        /// <summary>Ends the change for one that only knows afterwards what it has changed.</summary>
        /// <param name="changes">The pixels that have changed, or an empty rectangle.</param>
        /// <returns>The revision of the pixels. No other change gets the same one.</returns>
        internal long End(Rect32 changes)
        {
            var bitmap = _bitmap;
            _bitmap = null;
            ObjectDisposedException.ThrowIf(bitmap is null || bitmap._accessId != _accessId, typeof(Writer));
            if (!changes.IsEmpty)
            {
                bitmap.EndWrite(changes);
            }
            var revision = bitmap.Revision;
            bitmap.Exit();
            return revision;
        }
    }

    /// <summary>Gives the pixels to one that reads them, and what has changed.</summary>
    /// <remarks>Disposing one copy ends the reading for all copies. Do not keep the pixels beyond it.</remarks>
    public ref struct Reader : IDisposable
    {
        private WritableBitmap? _bitmap;
        private readonly long _accessId;

        internal Reader(WritableBitmap bitmap)
        {
            _bitmap = bitmap;
            _accessId = bitmap._accessId;
            Revision = bitmap.Revision;
        }

        /// <summary>Gets the revision of the pixels. Keep it to ask for the changes the next time.</summary>
        public long Revision { get; }

        /// <summary>Gets the bytes of all rows, the top one first.</summary>
        /// <exception cref="ObjectDisposedException">The reader is disposed.</exception>
        public readonly ReadOnlySpan<byte> Pixels
        {
            get
            {
                ObjectDisposedException.ThrowIf(_bitmap is null || _bitmap._accessId != _accessId, typeof(Reader));
                return _bitmap._pixels;
            }
        }

        /// <summary>Gets the bytes of a row.</summary>
        /// <param name="y">The number of the row. The top one is 0.</param>
        /// <exception cref="ArgumentOutOfRangeException">There is no such row.</exception>
        /// <exception cref="ObjectDisposedException">The reader is disposed.</exception>
        public readonly ReadOnlySpan<byte> GetRow(int y)
        {
            ObjectDisposedException.ThrowIf(_bitmap is null || _bitmap._accessId != _accessId, typeof(Reader));
            ArgumentOutOfRangeException.ThrowIfNegative(y);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, _bitmap.Height);
            return _bitmap._pixels.AsSpan(y * _bitmap.Stride, _bitmap.Stride);
        }

        /// <summary>Gets one rectangle around everything that has changed since a revision.</summary>
        /// <param name="revision">The revision that the caller has, or 0 for none.</param>
        /// <returns>
        /// An empty rectangle if nothing has changed. The whole bitmap if the revision is too old: the areas of at least 16 revisions are
        /// remembered.
        /// </returns>
        /// <exception cref="ObjectDisposedException">The reader is disposed.</exception>
        public readonly Rect32 GetChangesSince(long revision)
        {
            ObjectDisposedException.ThrowIf(_bitmap is null || _bitmap._accessId != _accessId, typeof(Reader));
            return _bitmap.GetChanges(revision, Revision);
        }

        /// <summary>Ends the reading, and lets other threads write. Do not use the pixels any more.</summary>
        public void Dispose()
        {
            var bitmap = _bitmap;
            _bitmap = null;
            if (bitmap is not null && bitmap._accessId == _accessId)
            {
                bitmap.Exit();
            }
        }
    }
}
