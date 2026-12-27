// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>
/// The decoder for files with a single image, and for those of the same format that have frames instead. A subclass reads the header, and creates the
/// source of the rows or the animation.
/// </summary>
internal abstract class ImageFileDecoder(BitmapDecodeOptions options) : FileDecoder(options)
{
    private RowSource? _source;
    private RowWriter? _writer;
    private bool _isFinished;
    private bool _isFrameComplete;
    private BitmapDecodeException? _failure;

    // The target of the last call. Its revision tells whether somebody else has written into it.
    private readonly WeakReference<WritableBitmap?> _target = new(null);
    private long _targetRevision;
    private Rect32 _available;

    /// <inheritdoc />
    public sealed override int FrameCount => Info is null ? 0 : Animation?.FrameCount ?? 1;

    /// <inheritdoc />
    public sealed override int? LoopCount => Animation?.LoopCount;

    /// <summary>Gets the frames, if the header of the file has promised some. The subclass sets them when it has read it.</summary>
    protected Animation? Animation { get; set; }

    /// <summary>Finds out whether all pixels have arrived, without decoding them.</summary>
    protected abstract bool HasAllPixels();

    /// <summary>Creates the source of the rows, which begins at the first one.</summary>
    /// <exception cref="BitmapDecodeException">The profile of the image is not supported.</exception>
    protected abstract RowSource CreateSource();

    /// <inheritdoc />
    protected sealed override bool ReadFrames()
    {
        if (Animation is not null)
        {
            var isAtEnd = Animation.ReadFrames(File, IsFileComplete);
            if (!isAtEnd || Animation.FrameCount > 0)
            {
                return isAtEnd;
            }

            // The promise was wrong, so the file only has its image.
            Animation.Dispose();
            Animation = null;
        }
        return _isFrameComplete = _isFrameComplete || IsFileComplete || HasAllPixels();
    }

    /// <inheritdoc />
    protected sealed override BitmapFrameInfo GetFrameInfo(int index) => Animation?.GetFrame(index) ?? new() { IsComplete = _isFrameComplete };

    /// <inheritdoc />
    protected sealed override BitmapDecodeResult DecodeFrame(int frame, WritableBitmap target, CancellationToken cancellationToken)
    {
        if (Animation is not null)
        {
            return Animation.Decode(frame, File, IsFileComplete, target, cancellationToken);
        }
        if (_failure is not null)
        {
            throw new BitmapDecodeException(_failure.Error, _failure.Message, _failure);
        }

        var access = target.LockWrite();
        var changes = Rect32.Empty;
        try
        {
            if (!_target.TryGetTarget(out var last) || last != target || target.Revision != _targetRevision)
            {
                StartTarget(target);
            }
            if (_isFinished)
            {
                return new() { Available = _available, IsFinal = true };
            }

            _source ??= CreateSource();
            _writer ??= new(_source.Size, _source.Layout, Orientation, target, _source.Profile);
            _writer.SetTarget(target);
            try
            {
                _source.Read(File, IsFileComplete, _writer, cancellationToken);
            }
            finally
            {
                changes = _writer.EndPart();
                _available = _writer.ValidArea;
            }
            if (_source.IsFinished)
            {
                _isFinished = true;
                _isFrameComplete = true;
                FreeSource();
            }
            return new() { Available = _available, Changed = changes, IsFinal = _isFinished };
        }
        catch (OperationCanceledException) when (_source is { CanRepeat: true })
        {
            // It can be in the middle of anything. A source that writes each row once stops between two of them.
            _source.Dispose();
            _source = null;
            throw;
        }
        catch (BitmapDecodeException e)
        {
            _failure = e;
            FreeSource();
            throw;
        }
        finally
        {
            _targetRevision = access.End(changes);
        }
    }

    /// <inheritdoc />
    protected override void Free()
    {
        FreeSource();
        Animation?.Dispose();
    }

    // Begins at the first row, unless the source still knows all of them.
    private void StartTarget(WritableBitmap target)
    {
        _target.SetTarget(target);
        _writer?.Dispose();
        _writer = null;
        if (_source is { CanRepeat: false })
        {
            _source.Dispose();
            _source = null;
        }
        _isFinished = false;
        _available = Rect32.Empty;
    }

    private void FreeSource()
    {
        _writer?.Dispose();
        _writer = null;
        _source?.Dispose();
        _source = null;
    }
}
