// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing.Codecs;

/// <summary>
/// The frames of a file. Each one is drawn over the ones before it into an image that belongs to this class, and then copied to the target. A subclass
/// finds the frames in the file, and draws their pixels.
/// </summary>
/// <remarks>
/// The image has red, green, blue and alpha with 8 bits, and the colors of the file. So frames are mixed as browsers do it, and converted afterwards.
/// </remarks>
internal abstract class Animation : IDisposable
{
    public const int BytesPerPixel = 4;

    // One that is shown, one that waits, and one for the next frame
    private const int MaxTargetCount = 3;

    private readonly BitmapOrientation _orientation;
    private readonly ColorProfile _profile;
    private UnsafeList<AnimationFrame> _frames = new();
    private long _framePixelCount; // Of all frames that were found
    private UnsafeList<AnimationTarget> _targets = new();
    private byte[] _image = [];

    // What is below the area of the current frame, if it comes back.
    private byte[] _saved = [];

    // The frame that is in the image, or -1 if the image is anything, and whether nothing of this frame is missing
    private int _current = -1;
    private bool _isDrawn;

    /// <summary>Prepares the frames of a file whose size is in the limits of the options.</summary>
    /// <param name="size">The size of all frames, before they are turned.</param>
    /// <param name="orientation">How to turn them.</param>
    /// <param name="profile">What their colors mean. It is supported.</param>
    /// <param name="options">The limits, and whether a frame can be incomplete.</param>
    /// <exception cref="BitmapDecodeException">The image has more bytes than an array. Its bitmap can have fewer for each pixel.</exception>
    protected Animation(Size32 size, BitmapOrientation orientation, ColorProfile profile, BitmapDecodeOptions options)
    {
        if ((long)size.Width * size.Height * BytesPerPixel > Array.MaxLength)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, $"The image has {size.Width} × {size.Height} pixels, too many for an animation.");
        }
        Size = size;
        Options = options;
        _orientation = orientation;
        _profile = profile;
    }

    /// <summary>Gets the size of all frames, before they are turned.</summary>
    protected Size32 Size { get; }

    protected BitmapDecodeOptions Options { get; }

    /// <summary>Gets the number of frames that were found until now.</summary>
    public int FrameCount => _frames.Count;

    /// <summary>Gets how often the animation is played, where 0 means for ever. It is <c>null</c> if there is a single frame.</summary>
    public int? LoopCount => FrameCount > 1 ? PlayCount : null;

    /// <summary>Gets what the file says about the number of times, or 1 if it does not say anything.</summary>
    protected int PlayCount { get; set; } = 1;

    /// <summary>
    /// Gets the number of rows of the image that have something to show while the first frame arrives. The subclass sets it when it draws.
    /// </summary>
    protected int AvailableRowCount { get; set; }

    /// <summary>Gets the number of bytes that the image and what can come back need.</summary>
    public static long GetMemory(Size32 size) => 2L * size.Width * size.Height * BytesPerPixel;

    public BitmapFrameInfo GetFrame(int index)
    {
        ref readonly var frame = ref _frames[index];
        return new() { Duration = frame.Duration, IsComplete = frame.IsComplete, NeedsEarlierFrames = frame.Start < index };
    }

    /// <summary>Finds the frames that are new in the file.</summary>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <returns>Whether all frames have arrived.</returns>
    public abstract bool ReadFrames(ReadOnlySpan<byte> file, bool isComplete);

    /// <summary>Draws a frame into the image, as far as it has arrived.</summary>
    /// <param name="index">The number of the frame.</param>
    /// <param name="isNew">Whether to begin with it. Otherwise, the last call has not finished it.</param>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing more comes for this frame. The file can go on.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Whether the frame is finished.</returns>
    /// <exception cref="BitmapDecodeException">The pixels are damaged or incomplete, and the options do not allow it.</exception>
    protected abstract bool Draw(int index, bool isNew, ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken);

    /// <summary>Draws the rows of a frame that a source gives.</summary>
    /// <returns>Whether the source is finished.</returns>
    /// <exception cref="BitmapDecodeException">The pixels are damaged or incomplete, and the options do not allow it.</exception>
    protected bool ReadRows(RowSource source, FrameWriter writer, ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        try
        {
            source.Read(file, isComplete, writer, cancellationToken);
        }
        finally
        {
            writer.EndPart();
        }

        // Nothing comes below the last row of the frame.
        AvailableRowCount = writer.ValidEnd == writer.Area.Bottom ? Size.Height : writer.ValidEnd;
        return source.IsFinished;
    }

    /// <summary>Adds a frame that was found.</summary>
    /// <exception cref="BitmapDecodeException">There are more frames than the memory allows, or they have too many pixels together.</exception>
    protected void AddFrame(AnimationFrame frame)
    {
        var index = _frames.Count;
        if ((index + 1L) * Unsafe.SizeOf<AnimationFrame>() > Options.MaxMemory)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The file has more than {index:N0} frames. {nameof(BitmapDecodeOptions)}.{nameof(BitmapDecodeOptions.MaxMemory)} allows no more."));
        }
        _framePixelCount += (long)frame.Area.Width * frame.Area.Height;
        if (_framePixelCount > Options.MaxAnimationPixels)
        {
            throw new BitmapDecodeException(BitmapDecodeError.LimitExceeded, string.Create(CultureInfo.InvariantCulture, $"The first {index + 1:N0} frames have {_framePixelCount:N0} pixels together. {nameof(BitmapDecodeOptions)}.{nameof(BitmapDecodeOptions.MaxAnimationPixels)} allows {Options.MaxAnimationPixels:N0}."));
        }

        // All is transparent before the first frame, and after one that began with nothing and leaves nothing.
        var isFirst = index == 0 || _frames[index - 1] is { Disposal: FrameDisposal.Clear } previous && (previous.Start == index - 1 || IsWhole(previous));
        if (isFirst && frame.Disposal == FrameDisposal.Restore)
        {
            // Nothing comes back, so this is the same.
            frame.Disposal = FrameDisposal.Clear;
        }

        // What comes back after a frame has to be drawn before it, also if nobody can see it below this frame.
        isFirst |= frame.ReplacesArea && IsWhole(frame) && frame.Disposal != FrameDisposal.Restore;
        frame.Start = isFirst ? index : _frames[index - 1].Start;
        _frames.Add(frame);
    }

    /// <summary>Notes that all of the last frame has arrived.</summary>
    protected void CompleteFrame() => _frames[_frames.Count - 1].IsComplete = true;

    protected Rect32 GetArea(int index) => _frames[index].Area;

    /// <summary>Gets whether nothing is below a frame, because it needs no earlier one.</summary>
    protected bool IsFirst(int index) => _frames[index].Start == index;

    /// <summary>Gets the part of an area that is inside of the image.</summary>
    protected Rect32 Clip(Rect32 area) => Rect32.Intersect(area, new(Point32.Zero, Size));

    /// <summary>Gets a part of a row of the image, for reading and writing.</summary>
    public Span<byte> GetRow(int y, int left, int right) => _image.AsSpan((y * Size.Width + left) * BytesPerPixel, (right - left) * BytesPerPixel);

    /// <summary>Notes that pixels of the image have changed. The area is inside of it.</summary>
    public void AddChange(Rect32 area)
    {
        foreach (var target in _targets.AsSpan())
        {
            target.Missing = Rect32.Union(target.Missing, area);
        }
    }

    /// <summary>Writes a frame into a target that fits.</summary>
    public BitmapDecodeResult Decode(int index, ReadOnlySpan<byte> file, bool isComplete, WritableBitmap target, CancellationToken cancellationToken)
    {
        // The first frame is shown while it arrives. A part of a later one would show two moments at once.
        if (index > 0 && !_frames[index].IsComplete)
        {
            return default;
        }

        DrawUntil(index, file, isComplete, cancellationToken);
        var rowCount = index > 0 ? Size.Height : AvailableRowCount;
        if (rowCount == 0)
        {
            return new() { IsFinal = _isDrawn };
        }
        var copy = GetTarget(target);
        var changes = copy.Write(this, _orientation);
        return new() { Available = _orientation.Turn(new Rect32(0, 0, Size.Width, rowCount), Size), Changed = changes, IsFinal = _isDrawn };
    }

    /// <summary>Makes a bitmap of the first frame of a whole file.</summary>
    /// <exception cref="BitmapDecodeException">The pixels are damaged or incomplete, and the options do not allow it.</exception>
    public Bitmap DecodeFirst(ReadOnlySpan<byte> file, CancellationToken cancellationToken)
    {
        DrawUntil(0, file, isComplete: true, cancellationToken);
        if (AvailableRowCount == 0)
        {
            throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The file has not one complete row of pixels.");
        }
        using var writer = new RowWriter(Size, RowLayout.Rgba8, _orientation, Options.Format, _profile);
        WriteRows(writer, 0, AvailableRowCount);
        return writer.ToBitmap();
    }

    public virtual void Dispose()
    {
        foreach (var target in _targets.AsSpan())
        {
            target.Dispose();
        }
        _targets.Clear();
        Return(ref _image);
        Return(ref _saved);
    }

    /// <summary>Copies rows of the image.</summary>
    public void WriteRows(RowWriter writer, int start, int end)
    {
        for (var y = writer.MoveTo(start); y < end; y++)
        {
            GetRow(y, 0, Size.Width).CopyTo(writer.GetRow());
            writer.EndRow();
        }
    }

    /// <summary>Gets memory of the pool that has at least a length, and keeps its content.</summary>
    protected static void Grow(ref byte[] memory, int length, int usedLength)
    {
        if (memory.Length < length)
        {
            var larger = ArrayPool<byte>.Shared.Rent(length);
            memory.AsSpan(0, usedLength).CopyTo(larger);
            Return(ref memory);
            memory = larger;
        }
    }

    protected static void Return(ref byte[] memory)
    {
        if (memory.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(memory);
            memory = [];
        }
    }

    // Draws the frame, and all others before it that it needs.
    private void DrawUntil(int index, ReadOnlySpan<byte> file, bool isComplete, CancellationToken cancellationToken)
    {
        var isNew = false;
        if (_current > index || _current < _frames[index].Start)
        {
            Grow(ref _image, Size.Width * Size.Height * BytesPerPixel, 0);
            Begin(_frames[index].Start);
            isNew = true;
        }

        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (isNew || !_isDrawn)
                {
                    // If a complete frame is too short, there is nothing to wait for, also if the file goes on.
                    _isDrawn = Draw(_current, isNew, file, isComplete || _frames[_current].IsComplete, cancellationToken);
                }
                if (_current == index)
                {
                    return;
                }
                MoveNext();
                isNew = true;
            }
        }
        catch
        {
            // The image can have a part of a frame. The next call begins again.
            _current = -1;
            throw;
        }
    }

    // Begins with a frame that needs no other one.
    private void Begin(int index)
    {
        ClearArea(new(Point32.Zero, Size));
        _current = index;
        _isDrawn = false;
        Save();
    }

    private void MoveNext()
    {
        if (_frames[_current + 1].Start == _current + 1)
        {
            // The same as if somebody had asked only for this one, also if some of its pixels are missing.
            Begin(_current + 1);
            return;
        }

        var area = Clip(_frames[_current].Area);
        switch (_frames[_current].Disposal)
        {
            case FrameDisposal.Clear:
                ClearArea(area);
                break;
            case FrameDisposal.Restore:
                Restore(area);
                break;
        }
        _current++;
        _isDrawn = false;
        Save();
    }

    private bool IsWhole(in AnimationFrame frame) => frame.Area.Contains(new Rect32(Point32.Zero, Size));

    private void ClearArea(Rect32 area)
    {
        for (var y = area.Top; y < area.Bottom; y++)
        {
            GetRow(y, area.Left, area.Right).Clear();
        }
        AddChange(area);
    }

    private void Save()
    {
        ref readonly var frame = ref _frames[_current];
        if (frame.Disposal != FrameDisposal.Restore)
        {
            return;
        }
        var area = Clip(frame.Area);
        var length = area.Width * BytesPerPixel;
        Grow(ref _saved, length * area.Height, 0);
        for (var y = area.Top; y < area.Bottom; y++)
        {
            GetRow(y, area.Left, area.Right).CopyTo(_saved.AsSpan((y - area.Top) * length));
        }
    }

    private void Restore(Rect32 area)
    {
        var length = area.Width * BytesPerPixel;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            _saved.AsSpan((y - area.Top) * length, length).CopyTo(GetRow(y, area.Left, area.Right));
        }
        AddChange(area);
    }

    // Finds what is known about a target, or forgets the one that was not used for the longest time.
    private AnimationTarget GetTarget(WritableBitmap bitmap)
    {
        for (var i = 0; i < _targets.Count; i++)
        {
            var target = _targets[i];
            if (target.Bitmap == bitmap)
            {
                _targets.RemoveAt(i);
                _targets.Add(target);
                return target;
            }
        }

        if (_targets.Count == MaxTargetCount)
        {
            _targets[0].Dispose();
            _targets.RemoveAt(0);
        }
        var result = new AnimationTarget(bitmap, new(Size, RowLayout.Rgba8, _orientation, bitmap, _profile)) { Missing = new(Point32.Zero, Size) };
        _targets.Add(result);
        return result;
    }
}
