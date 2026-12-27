// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>The stable image of a surface. A frame reads it once, as it reads an image slot.</summary>
internal abstract partial class SurfaceView : ImageSource
{
    private SurfacePixels? _current;
    private UnsafeList<SurfacePixels> _spares = new();
    private long _revision = 1;
    private bool _seen;
    private bool _isWriting;

    protected SurfaceView(Size32 size, in SurfaceOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        if (options.BlendSpace is not (BlendSpace.Linear or BlendSpace.EncodedSrgb or BlendSpace.EncodedDisplayP3))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.BlendSpace, "This blend space does not exist.");
        }
        (Size, Options) = (size, options);
    }

    public override Size32 Size { get; }
    public SurfaceOptions Options { get; }
    internal override bool IsOpaque => Options.IsOpaque;
    internal override ImageColors Colors => GetImageColors(Options);
    internal override bool IsSlot => true;

    internal static ImageColors GetImageColors(SurfaceOptions options)
    {
        var colors = options.IsFloat16 ? ImageColors.Extended : ImageColors.Srgb;
        if (options.BlendSpace.IsEncoded())
        {
            colors |= ImageColors.EncodedAlpha;
            if (options.BlendSpace.IsDisplayP3())
            {
                colors |= ImageColors.DisplayP3;
            }
        }
        return colors;
    }

    protected BitmapAlpha Storage => IsOpaque ? BitmapAlpha.Opaque : Options.BlendSpace.IsEncoded()
        ? BitmapAlpha.PremultipliedEncoded : BitmapAlpha.PremultipliedLinear;

    protected RenderOptions RenderOptions => new() { ContinuesTarget = true, BlendSpace = Options.BlendSpace };

    protected SurfacePixels Current
    {
        get
        {
            ObjectDisposedException.ThrowIf(_current is null, typeof(DrawingSurface));
            _current.CheckAlive();
            return _current;
        }
        init
        {
            value.Missing = Rect32.Empty;
            _current = value;
        }
    }

    public SurfacePixels Acquire()
    {
        if (_isWriting)
        {
            throw new ArgumentException("The surface cannot draw its own view. Draw a snapshot instead.");
        }
        return Current.Acquire();
    }

    internal override SlotState ReadSlot()
    {
        var pixels = Acquire();
        _seen = true;
        return new(pixels, new(Point32.Zero, Size), _revision);
    }

    public RenderResult Draw(in PictureContent content)
    {
        var previous = Current;
        if (content.Commands.IsEmpty)
        {
            return default(RenderResult).Add(content.Effects);
        }
        if (_isWriting)
        {
            throw new InvalidOperationException("The surface is already being drawn.");
        }

        var target = previous.CanWrite ? previous : GetSpare();
        var published = false;
        _isWriting = true;
        try
        {
            var result = Render(previous, target, content);
            if (!content.HasLiveImages && CanDivide(result, content))
            {
                // The GPU submitted nothing. Try shorter recordings on a private version, because a later part can still fail.
                // A live image might change between the parts, so a recording with one always stays together.
                if (target == previous)
                {
                    target = GetSpare();
                }
                result = DrawHalves(previous, target, content);
            }
            if (result.IsComplete)
            {
                var writes = content.GetWrites(Matrix3x2F64.Identity, new(Point32.Zero, Size));
                var area = Rect32.Empty;
                for (var i = 0; i < writes.Count; i++)
                {
                    area = Rect32.Union(area, writes[i]);
                }
                Publish(previous, target, area);
                published = true;
            }
            return result;
        }
        finally
        {
            _isWriting = false;
            if (!published && target != previous && !_spares.AsSpan().Contains(target))
            {
                target.EndRead();
            }
        }
    }

    protected abstract SurfacePixels CreatePixels();
    protected abstract RenderResult Render(SurfacePixels previous, SurfacePixels target, in PictureContent content);

    private static bool CanDivide(RenderResult result, in PictureContent content)
        => (result.OmittedBy & RenderLimitKinds.Blending) != 0 && content.Commands.Length > 1;

    private RenderResult DrawHalves(SurfacePixels previous, SurfacePixels target, in PictureContent content)
    {
        var middle = content.Commands.Length / 2;
        var first = DrawPart(previous, target, content with { Commands = content.Commands[..middle] });
        if (!first.IsComplete)
        {
            return first;
        }
        // This version now has writes that the current one lacks. If the second part fails, restore it all on its next use.
        target.Missing = new(Point32.Zero, Size);
        return first.Add(DrawPart(target, target, content with { Commands = content.Commands[middle..] }));
    }

    private RenderResult DrawPart(SurfacePixels previous, SurfacePixels target, in PictureContent content)
    {
        var result = Render(previous, target, content);
        return CanDivide(result, content) ? DrawHalves(previous, target, content) : result;
    }

    // A snapshot, a frame in a history, or replayable GPU commands can still read a spare.
    private SurfacePixels GetSpare()
    {
        for (var i = _spares.Count - 1; i >= 0; i--)
        {
            if (_spares[i].CanWrite)
            {
                return _spares[i];
            }
        }
        return CreatePixels();
    }

    private void Publish(SurfacePixels previous, SurfacePixels target, Rect32 writes)
    {
        target.Changes = _seen ? writes : Rect32.Union(previous.Changes, writes);
        if (_seen)
        {
            _revision++;
            _seen = false;
        }
        if (target != previous)
        {
            var index = _spares.AsSpan().IndexOf(target);
            if (index >= 0)
            {
                _spares.RemoveAt(index);
            }
            else if (_spares.Count == 3)
            {
                _spares[0].EndRead();
                _spares.RemoveAt(0);
            }
            _spares.Add(previous);
            target.Missing = Rect32.Empty;
            _current = target;
        }
        foreach (var spare in _spares.AsSpan())
        {
            spare.Missing = Rect32.Union(spare.Missing, writes);
        }
    }

    public void Trim()
    {
        _ = Current; // Check the surface and its renderer.
        ReleaseSpares();
    }

    public void Close()
    {
        if (_current is { } current)
        {
            _current = null;
            current.EndRead();
            ReleaseSpares();
        }
    }

    private void ReleaseSpares()
    {
        foreach (var spare in _spares.AsSpan())
        {
            spare.EndRead();
        }
        _spares = new();
        foreach (var read in _reads.AsSpan())
        {
            read.Close();
        }
        _reads = new();
    }
}

/// <summary>One version. The surface owns the first reference. Each frame and each snapshot takes another.</summary>
internal abstract class SurfacePixels(ImageSource image) : ImageSource
{
    private int _references = 1;

    internal ImageSource Image { get; } = image;
    public override Size32 Size => Image.Size;
    internal override bool IsOpaque => Image.IsOpaque;
    internal override ImageColors Colors => Image.Colors;
    internal override bool IsLive => false; // While a frame has a reference the pixels cannot change.

    /// <summary>The writes since the preceding version that a reader could have seen.</summary>
    public Rect32 Changes { get; set; }

    /// <summary>The pixels to bring up to date if this version is used for writing again.</summary>
    public Rect32 Missing { get; set; } = new(Point32.Zero, image.Size);

    public virtual void CheckAlive()
    {
    }

    public virtual bool CanWrite => Volatile.Read(ref _references) == 1;

    public SurfacePixels Acquire()
    {
        CheckAlive();
        Interlocked.Increment(ref _references);
        return this;
    }

    internal override void EndRead()
    {
        if (Interlocked.Decrement(ref _references) == 0)
        {
            Release();
        }
    }

    protected virtual void Release()
    {
    }
}
