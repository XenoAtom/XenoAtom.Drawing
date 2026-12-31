// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Gpu;

/// <summary>A frame of a <see cref="VideoImage"/>, which shows it as a slot shows its content. As long as somebody reads it, it does not change.</summary>
/// <param name="video">The video.</param>
internal sealed class VideoFrame(VideoImage video) : ImageSource
{
    private readonly VideoLayout _layout = video.Layout;
    private byte[] _bytes = [];
    private int _chromaStart;
    private int _secondStart;
    private int _alphaStart;

    /// <summary>How many read the frame. The <see cref="VideoImage"/> changes it.</summary>
    public int Readers;

    /// <summary>The number of the frame in its video, from 1 on. This object can be another frame later, with another number.</summary>
    public long Revision;

    /// <summary>Gets the video. A renderer has one place for all of its frames.</summary>
    public VideoImage Video { get; } = video;

    /// <inheritdoc />
    public override Size32 Size => _layout.VisibleArea.Size;

    /// <summary>Gets whether there are planes. Without them, the picture is black or transparent.</summary>
    public bool HasPlanes { get; private set; }

    /// <summary>Gets the planes of the application, if <see cref="HasTextures"/> is true.</summary>
    public VideoTextures Textures { get; private set; }

    /// <summary>Gets whether the planes are textures of the application, and not a copy in memory.</summary>
    public bool HasTextures => Textures.Y is not null;

    /// <summary>Gets whether both color differences are in one plane.</summary>
    public bool HasPairs { get; private set; }

    /// <summary>Gets whether there is an alpha.</summary>
    public bool HasAlpha { get; private set; }

    /// <summary>Gets the visible samples of the brightness. All rows begin with a number of 32 bits.</summary>
    public ReadOnlySpan<byte> Y => _bytes.AsSpan(0, _chromaStart);

    /// <summary>Gets the first color difference of the visible pixels, or both.</summary>
    public ReadOnlySpan<byte> U => _bytes.AsSpan(_chromaStart.._secondStart);

    /// <summary>Gets the second color difference, or nothing if <see cref="HasPairs"/> is true.</summary>
    public ReadOnlySpan<byte> V => _bytes.AsSpan(_secondStart.._alphaStart);

    /// <summary>Gets the alpha of the visible pixels.</summary>
    public ReadOnlySpan<byte> Alpha => _bytes.AsSpan(_alphaStart, HasAlpha ? _chromaStart : 0);

    /// <summary>Gets the number of bytes from a row of <see cref="Y"/> or <see cref="Alpha"/> to the next one.</summary>
    public int StrideY => GetStride(_layout.VisibleArea.Width);

    /// <summary>Gets the number of bytes from a row of a color difference to the next one.</summary>
    public int StrideChroma => GetStride(_layout.ChromaArea.Width * (HasPairs ? 2 : 1));

    /// <summary>Takes textures of the application.</summary>
    public void Set(in VideoTextures textures, bool hasAlpha)
    {
        (Textures, HasPairs, HasAlpha, HasPlanes) = (textures, textures.HasPairs, hasAlpha && textures.Alpha is not null, true);
        _bytes = []; // A video rarely goes from one kind to the other
        _chromaStart = _secondStart = _alphaStart = 0;
    }

    /// <summary>Copies the visible samples of planes in memory.</summary>
    /// <param name="planes">The planes. They were checked with the layout.</param>
    /// <param name="hasAlpha">Whether an alpha counts.</param>
    public void Copy(in VideoPlanes planes, bool hasAlpha)
    {
        (Textures, HasPairs, HasAlpha) = (default, planes.HasPairs, hasAlpha && !planes.Alpha.IsEmpty);
        var (visible, chroma) = (_layout.VisibleArea, _layout.ChromaArea);
        var (lengthY, lengthChroma) = ((long)StrideY * visible.Height, (long)StrideChroma * chroma.Height);
        var length = lengthY * (HasAlpha ? 2 : 1) + lengthChroma * (HasPairs ? 1 : 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Array.MaxLength, nameof(planes));
        if (_bytes.Length < length)
        {
            _bytes = GC.AllocateUninitializedArray<byte>((int)length);
        }
        _chromaStart = (int)lengthY;
        _secondStart = _chromaStart + (int)lengthChroma;
        _alphaStart = _secondStart + (HasPairs ? 0 : (int)lengthChroma);

        CopyArea(planes.Y, planes.StrideY, visible, samples: 1, _bytes.AsSpan(0, _chromaStart), StrideY);
        CopyArea(planes.U, planes.StrideU, chroma, HasPairs ? 2 : 1, _bytes.AsSpan(_chromaStart.._secondStart), StrideChroma);
        if (!HasPairs)
        {
            CopyArea(planes.V, planes.StrideV, chroma, samples: 1, _bytes.AsSpan(_secondStart.._alphaStart), StrideChroma);
        }
        if (HasAlpha)
        {
            CopyArea(planes.Alpha, planes.StrideAlpha, visible, samples: 1, _bytes.AsSpan(_alphaStart, _chromaStart), StrideY);
        }
        HasPlanes = true;
    }

    /// <inheritdoc />
    public override string ToString() => Video.ToString();

    /// <inheritdoc />
    internal override bool IsOpaque => Video.IsOpaque;

    /// <inheritdoc />
    internal override ImageColors Colors => Video.Colors;

    /// <inheritdoc />
    internal override bool CanBeKept => !HasTextures;

    /// <inheritdoc />
    internal override bool DependsOnHeadroom => Video.Format.EffectivePeakLuminance is not null;

    /// <inheritdoc />
    internal override Bitmap? FallbackBitmap => Video.Fallback;

    /// <inheritdoc />
    internal override Rect32 GetChangesSince(ref long revision)
    {
        // Without its textures, everybody sees the fallback, which never changes.
        var current = Textures.IsDisposed ? -Revision : Revision;
        var isKnown = revision == current;
        revision = current;
        return isKnown ? Rect32.Empty : new(Point32.Zero, Size);
    }

    /// <inheritdoc />
    internal override void EndRead() => Video.EndRead(this);

    /// <summary>Forgets the textures of the application, so that nobody keeps them alive.</summary>
    public void Clear()
    {
        GpuBackend.Release(Textures);
        Textures = default;
    }

    private void CopyArea(ReadOnlySpan<byte> plane, int stride, Rect32 area, int samples, Span<byte> target, int targetStride)
    {
        var bytesPerPixel = samples * _layout.Format.BytesPerSample;
        var source = plane[checked((int)((long)area.Top * stride + area.Left * bytesPerPixel))..];
        BitmapMemory.CopyRows(source, stride, target, targetStride, area.Width * bytesPerPixel, area.Height);
    }

    // The shaders read numbers with 32 bits, so each row begins with one.
    private int GetStride(int samples) => (samples * _layout.Format.BytesPerSample + 3) & ~3;
}
