// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Writes a sequence of pictures for one <see cref="PictureLoader"/> of the same build.</summary>
/// <remarks>
/// Use one writer per connection and call it on one thread at a time. Send each complete message exactly once and in order.
/// A failed write, a lost message or a refusal ends the connection. Start again with a new writer and loader.
/// The writer keeps weak references to the resources of the application.
/// </remarks>
public sealed partial class PictureWriter
{
    private readonly MessageWriter _out = new();

    private readonly MessageResources _resources = new();

    private readonly ConditionalWeakTable<object, MessageResource> _known = new();

    private UnsafeDictionary<Stroke, MessageResource> _dashes = new();

    private UnsafeList<(object Value, bool Ready)> _pending = new();

    private UnsafeList<ImageSource> _samples = new();

    private MessageResource? _current;
    private bool _discover;
    private bool _failed;
    private bool _busy;

    internal MessageResources Table => _resources;

    /// <summary>Gets the function that gives a number of the application for a video, surface view, snapshot or texture.</summary>
    /// <remarks>Keep the association while the image can be used. The receiving application checks each number.</remarks>
    public Func<ImageSource, ulong>? GetImageId { get; init; }

    /// <summary>Appends one message. The caller frames it and owns the output buffer.</summary>
    /// <param name="picture">The root of the frame. Keep unchanged parts in pictures of their own.</param>
    /// <param name="output">Where the message goes.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">A write is active, an earlier write failed, or this thread already locked an input bitmap.</exception>
    /// <exception cref="NotSupportedException">An image of the application needs <see cref="GetImageId"/> or a resource is unknown.</exception>
    /// <exception cref="OverflowException">The connection has run out of sequence numbers or resource ids.</exception>
    /// <remarks>Errors of the buffer, glyph source or image callback propagate to the caller.</remarks>
    public void Write(Picture picture, IBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(output);
        if (_busy || _failed)
        {
            throw new InvalidOperationException("The writer is busy or an earlier write failed.");
        }
        _busy = true;
        try
        {
            _out.Target = output;
            Span<byte> stamp = stackalloc byte[16];
            MessageResources.Build.TryWriteBytes(stamp);
            _out.Bytes(stamp);
            _out.Long(checked(++_resources.Sequence));
            var root = Define(picture);
            _resources.Finish(root, this);
            _out.Byte((byte)MessageRecord.Frame);
            _out.UInt(root.Id);
            GC.KeepAlive(picture);
        }
        catch
        {
            _failed = true;
            throw;
        }
        finally
        {
            _pending.Clear();
            _samples.Clear();
            _current = null;
            _out.Target = null;
            _busy = false;
        }
    }

    private MessageResource? Known(object value)
    {
        if (value is Stroke stroke)
        {
            return _dashes.TryGetValue(stroke, out var item) ? item : null;
        }
        return _known.TryGetValue(value, out var found) ? found : null;
    }

    internal void Forget(MessageResource item)
    {
        if (item.Kind == MessageRecord.Dashes && item.Value is Stroke stroke)
        {
            _dashes.Remove(stroke);
        }
        else if (item.Source is { } source && source.TryGetTarget(out var value))
        {
            _known.Remove(value);
        }
    }

    // Visit inputs before their user without putting a chain of picture images on the call stack.
    // The discovery pass uses the same calls to Ref as the write, with output turned off.
    private MessageResource Define(object value)
    {
        if (Known(value) is { } found)
        {
            return found;
        }
        _pending.Add((value, false));
        while (_pending.Count != 0)
        {
            var (part, ready) = _pending.Pop();
            if (Known(part) is not null)
            {
                continue;
            }
            var kind = Kind(part);
            if (!ready && kind is MessageRecord.Picture or MessageRecord.Pattern or MessageRecord.PictureImage or MessageRecord.GainMap or MessageRecord.Filter or MessageRecord.Run)
            {
                _pending.Add((part, true));
                var target = _out.Target;
                _out.Target = null;
                _discover = true;
                WritePart(part);
                _discover = false;
                _out.Target = target;
                continue;
            }
            var item = _resources.Add(kind);
            _current = item;
            if (part is Stroke stroke)
            {
                item.Value = part;
                _dashes.Add(stroke, item);
            }
            else
            {
                item.Source = new(part);
                _known.Add(part, item);
            }
            _out.Byte((byte)kind);
            WritePart(part);
            _current = null;
        }
        return Known(value) ?? throw new InvalidOperationException("The root was not defined.");
    }

    private static MessageRecord Kind(object value) => value switch
    {
        Picture => MessageRecord.Picture,
        GeometryPath => MessageRecord.Path,
        Stroke => MessageRecord.Dashes,
        Gradient => MessageRecord.Gradient,
        ImagePattern => MessageRecord.Pattern,
        Bitmap => MessageRecord.Bitmap,
        WritableBitmap => MessageRecord.Writable,
        ImageSlot => MessageRecord.Slot,
        PictureImage => MessageRecord.PictureImage,
        GainMapImage => MessageRecord.GainMap,
        ImageSource => MessageRecord.External,
        GlyphSource => MessageRecord.Font,
        string => MessageRecord.Text,
        GlyphRun => MessageRecord.Run,
        LayerFilter => MessageRecord.Filter,
        _ => throw new NotSupportedException("Unknown picture resource."),
    };

    private MessageResource Current => _current ?? throw new InvalidOperationException("No definition is open.");

    private void Charge(long bytes)
    {
        if (!_discover)
        {
            _resources.Charge(Current, bytes);
        }
    }

    private void Ref(object? value)
    {
        if (value is null)
        {
            _out.UInt(0);
        }
        else if (_discover)
        {
            if (Known(value) is null)
            {
                _pending.Add((value, false));
            }
        }
        else
        {
            var child = Known(value) ?? throw new InvalidOperationException("Missing picture resource.");
            Current.Link(child);
            _out.UInt(child.Id);
        }
    }

    private void WritePart(object value)
    {
        switch (value)
        {
            case Picture picture:
                WritePicture(picture);
                break;
            case GeometryPath path:
                WritePath(path);
                break;
            case Stroke stroke:
                WriteDashes(stroke);
                break;
            case Gradient gradient:
                WriteGradient(gradient);
                break;
            case ImagePattern pattern:
                WritePattern(pattern);
                break;
            case ImageSource image:
                WriteImage(image);
                break;
            case GlyphSource source:
                WriteSource(source);
                break;
            case string text:
                WriteText(text);
                break;
            case GlyphRun run:
                WriteRun(run);
                break;
            case LayerFilter filter:
                WriteFilter(filter);
                break;
            default:
                throw new NotSupportedException("Unknown picture resource.");
        }
    }
}
