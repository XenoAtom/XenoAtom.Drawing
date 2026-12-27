// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Collections;
using static XenoAtom.Drawing.Processes.Resources;

namespace XenoAtom.Drawing.Processes;

/// <summary>Loads one ordered sequence of messages made by a <see cref="PictureWriter"/> of the same build.</summary>
/// <remarks>
/// Use one loader per connection. Finish drawing before the next load, which can change slots and writable bitmaps in earlier pictures.
/// Treat the loaded resources as read-only. Keep the input stable for the whole call. Copy shared memory first if the sender can still write it.
/// </remarks>
public sealed partial class PictureLoader
{
    private readonly Resources _resources = new() { Limit = 512L << 20 };

    private Resource? _current;
    private string? _failure;
    private bool _busy;
    private bool _callback;

    internal Resources Table => _resources;

    /// <summary>Gets the maximum message length and the budget for resources and working storage, in bytes. The default is 512 MiB.</summary>
    /// <remarks>Cap the transport before reading. This excludes the caller's buffers, old frames it keeps, external pixels and renderer memory.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not positive.</exception>
    public long MaxBytes
    {
        get => _resources.Limit;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            _resources.Limit = value;
        }
    }

    /// <summary>Gets the function that finds an image of the application by its number, or returns null to draw nothing and try again next frame.</summary>
    /// <remarks>Return only images the sender is allowed to use. The image must have the recorded size. Without a function these images are empty.</remarks>
    public Func<ulong, ImageSource?>? GetImage { get; init; }

    /// <summary>Reads exactly one message. A refusal is final and every later call returns the same reason.</summary>
    /// <param name="message">The complete message, delivered once and in order.</param>
    /// <param name="picture">The loaded picture on success, otherwise null.</param>
    /// <param name="error">The reason for refusal, or null on success.</param>
    /// <returns>Whether a picture was loaded.</returns>
    /// <exception cref="InvalidOperationException">A load is already in progress.</exception>
    /// <remarks>An exception from <see cref="GetImage"/> propagates to the caller and ends this connection.</remarks>
    public bool TryLoad(ReadOnlySpan<byte> message, [NotNullWhen(true)] out Picture? picture, [NotNullWhen(false)] out string? error)
    {
        if (_busy)
        {
            throw new InvalidOperationException("The loader is busy.");
        }
        if (_failure is null)
        {
            _busy = true;
            var completed = false;
            try
            {
                if (message.Length > MaxBytes)
                {
                    throw new InvalidDataException("The message exceeds MaxBytes.");
                }
                var input = new Input(message);
                if (new Guid(input.Take(16)) != Resources.Build)
                {
                    throw new InvalidDataException("The picture was written by a different build.");
                }
                if (input.Long() != checked(++_resources.Sequence))
                {
                    throw new InvalidDataException("The picture message is out of order.");
                }
                picture = Load(ref input, message);
                error = null;
                completed = true;
                return true;
            }
            catch (Exception ex) when (!_callback && ex is InvalidDataException or ArgumentException or InvalidOperationException or OverflowException)
            {
                _failure = ex is InvalidDataException ? ex.Message : "Invalid picture data.";
            }
            finally
            {
                if (!completed)
                {
                    _failure ??= _callback ? "The image callback failed." : "The picture could not be loaded.";
                    foreach (var (source, number) in _addedGlyphs.AsSpan())
                    {
                        source.Remove(number);
                    }
                    _resources.Discard();
                }
                _addedGlyphs.Clear();
                if (_resources.TrimBuffers)
                {
                    _recorder = null;
                    _scopes = new();
                    _clipShapes = new();
                    _filterChanges = new();
                    _addedGlyphs = new();
                    _changes = new();
                    _external = new();
                    _resources.TrimBuffers = false;
                }
                _busy = false;
                _current = null;
            }
        }
        picture = null;
        error = _failure;
        return false;
    }

    private Picture Load(ref Input input, ReadOnlySpan<byte> message)
    {
        while (true)
        {
            var kind = (Record)input.Tag((int)Record.Pixels);
            switch (kind)
            {
                case Record.Frame:
                    var root = _resources.Find(input.UInt());
                    Require(input.Left.IsEmpty && root.Value is Picture);
                    _resources.Finish(root, null);
                    ApplyChanges(message);
                    return (Picture)root.Value;
                case Record.SetSlot:
                case Record.Pixels:
                    ReadChange(ref input, kind);
                    break;
                default:
                    var item = _resources.Add(kind);
                    _current = item;
                    item.Value = kind switch
                    {
                        Record.Picture => ReadPicture(ref input),
                        Record.Path => ReadPath(ref input),
                        Record.Dashes => ReadDashes(ref input),
                        Record.Gradient => ReadGradient(ref input),
                        Record.Pattern => ReadPattern(ref input),
                        Record.Font => ReadSource(ref input),
                        Record.Run => ReadRun(ref input),
                        Record.Text => ReadText(ref input),
                        Record.Filter => ReadFilter(ref input),
                        _ => ReadImage(ref input, kind),
                    };
                    _current = null;
                    break;
            }
        }
    }

    private Resource Current => _current ?? throw new InvalidDataException("No definition is open.");

    private void Charge(long bytes) => _resources.Charge(Current, bytes);

    private Resource Reference(uint id)
    {
        var item = _resources.Find(id);
        Require(item.Id < Current.Id);
        Current.Link(item);
        Require(Current.PictureDepth <= Picture.MaxDepth);
        return item;
    }

    private T Read<T>(ref Input input)
    {
        var item = Reference(input.UInt());
        return item.Value is T value ? value : throw new InvalidDataException("Unexpected picture resource kind.");
    }

    private T? Optional<T>(ref Input input) where T : class
    {
        var id = input.UInt();
        if (id == 0)
        {
            return null;
        }
        return Reference(id).Value as T ?? throw new InvalidDataException("Unexpected picture resource kind.");
    }
}
