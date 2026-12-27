// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>A texture with images: one, or many small ones. Its pixels are multiplied by their alpha.</summary>
internal sealed class ImageTexture : IDisposable
{
    private readonly TextureView[] _sources;
    private readonly TextureView[] _targets;

    /// <summary>The recordings that read or write it. Only a texture whose pixels change needs them.</summary>
    public ReaderList Readers = new();

    /// <summary>The <see cref="WritableBitmap.Revision"/> or the <see cref="VideoFrame.Revision"/> of its pixels, or 0 if they are not known.</summary>
    public long Revision;

    /// <summary>For a part of a large image, the pixels of the image that it has. For a small copy, these are none or all.</summary>
    public Rect32 WrittenArea;

    /// <summary>For a video, how many levels have its frame.</summary>
    public int WrittenLevels;

    /// <summary>For a video whose planes are textures of the application, the recording that writes the frame. Only this one can read it.</summary>
    public RecordingToken Writer;

    /// <summary>For such a video, the <see cref="ImageCache.FrameNumber"/> in which it was written. Later commands can change the planes.</summary>
    public long WriterFrame;

    /// <summary>For a rolled-off video texture, the effective headroom bits for which the texture was written (0 when no roll-off).</summary>
    public long RollOffHeadroomBits;

    /// <summary>Creates a texture whose pixels are not written yet.</summary>
    /// <param name="device">The device.</param>
    /// <param name="size">The size of the largest level.</param>
    /// <param name="levels">The number of levels. Each one has half the size of the one before.</param>
    /// <param name="isFloat">Whether a color has 16 bits for each number, in linear light. Otherwise it has 8 bits, encoded for sRGB.</param>
    public ImageTexture(GraphicsDevice device, Size32 size, int levels, bool isFloat)
    {
        (Size, IsFloat) = (size, isFloat);

        // A shader cannot write a format that is encoded. So it writes the encoded bytes itself, and only who reads them has this format.
        var format = isFloat ? PixelFormat.R16_G16_B16_A16_Float : PixelFormat.R8_G8_B8_A8_UNorm;
        var readFormat = isFloat ? format : PixelFormat.R8_G8_B8_A8_UNorm_SRgb;
        var usage = TextureUsage.Sampled | TextureUsage.Storage | (isFloat ? 0 : TextureUsage.MutableFormat);
        Texture = device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, (uint)levels, 1, format, usage));
        _sources = new TextureView[levels - 1];
        _targets = new TextureView[levels];
        try
        {
            View = device.CreateTextureView(new TextureViewDescription(Texture, readFormat));
            for (var i = 0; i < levels; i++)
            {
                _targets[i] = device.CreateTextureView(new TextureViewDescription(Texture, format, (uint)i, 1, 0, 1));
                if (i < levels - 1)
                {
                    _sources[i] = device.CreateTextureView(new TextureViewDescription(Texture, format, (uint)i, 1, 0, 1));
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Gets the texture.</summary>
    public Texture Texture { get; }

    /// <summary>Gets all levels for a shader, which reads linear light.</summary>
    public TextureView View { get; }

    /// <summary>Gets the size of the largest level.</summary>
    public Size32 Size { get; }

    /// <summary>Gets the number of levels.</summary>
    public int Levels => _targets.Length;

    /// <summary>Gets whether a color has 16 bits for each number.</summary>
    public bool IsFloat { get; }

    /// <summary>Gets a level for a shader that writes the next one.</summary>
    public TextureView GetSource(int level) => _sources[level];

    /// <summary>Gets a level for a shader that writes it.</summary>
    public TextureView GetTarget(int level) => _targets[level];

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var view in _sources)
        {
            view?.Dispose(); // It is null if the constructor failed
        }
        foreach (var view in _targets)
        {
            view?.Dispose(); // It is null if the constructor failed
        }
        View?.Dispose();
        Texture.Dispose();
    }
}
