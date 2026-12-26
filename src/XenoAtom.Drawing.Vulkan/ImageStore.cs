// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Helpers;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The textures with the images of an <see cref="ImageCache"/>.</summary>
/// <remarks>
/// <para>
/// The pixels of a <see cref="Bitmap"/> are written once, in a submission of their own. So it does not matter when the GPU draws a frame. A
/// texture that is disposed stays alive as long as a recording needs it.
/// </para>
/// <para>
/// The pixels of a <see cref="WritableBitmap"/> change. A recording that is on its way keeps its pixels, because the new ones go to another
/// texture. Two or three of them take turns, and each one only gets the area that has changed since it was written.
/// </para>
/// </remarks>
/// <param name="device">The device.</param>
/// <param name="maxLength">The most bytes that are written together.</param>
internal sealed class ImageStore(GraphicsDevice device, int maxLength = ImageWriter.DefaultMaxLength) : IDisposable
{
    // Of a bitmap whose pixels change. More are only there as long as recordings need them.
    private const int MaxTextures = 3;

    private readonly GraphicsDevice _device = device;
    private readonly ImageWriter _writer = new(device, maxLength);

    /// <summary>
    /// Gets or sets what is called with each new texture before an image is written. A test fills it with numbers that no draw may read.
    /// </summary>
    internal Action<ImageTexture>? TextureCreated { get; set; }

    /// <summary>
    /// Brings the images of a frame to the GPU, before all commands that are submitted later. If there is no memory for one, the cache has
    /// <see cref="ImageCache.HasFailedImages"/>. After an exception, the cache has to forget everything.
    /// </summary>
    /// <param name="cache">The images, after <see cref="ImageCache.EndFrame"/>.</param>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> that is one of the images.</exception>
    public void Upload(ImageCache cache)
    {
        DisposeOldPages(cache);
        for (var images = cache.NewImages; !images.IsEmpty;)
        {
            var page = cache[images[0]].Page;
            if (page is null)
            {
                images = images[1..]; // There was no memory for its page, which it shares with the one before
                continue;
            }

            var count = 1;
            if (page.OpaqueView is { } description)
            {
                if (!TryCreateView(page, description))
                {
                    cache.Fail(page);
                }
            }
            else if (page.Texture is null && !TryCreateTexture(page))
            {
                cache.Fail(page);
            }
            else if (page.IsShared)
            {
                count = WriteShared(cache, page, images);
            }
            else
            {
                Write(page.Texture!, cache[images[0]]);
            }
            images = images[count..];
        }
        cache.OnUploaded();
        foreach (var index in cache.LiveImages)
        {
            if (cache[index] is { State: null, Page: { } page } && cache.IsFirstUpdate(page))
            {
                Update(cache, index);
            }
        }
    }

    /// <summary>Gets a texture for the pixels of a picture image, which are drawn next. If it is not a shared one, no recording reads it.</summary>
    /// <param name="page">The page of the image. Whoever draws the pixels gives it the texture then.</param>
    /// <returns>The texture, or null if there is no memory for it.</returns>
    public ImageTexture? GetTarget(ImagePage page)
    {
        if (page.IsShared || page.IsDrawnByFrames)
        {
            return page.Texture is not null || TryCreateTexture(page) ? page.Texture : null;
        }
        var next = GetFreeTexture(page);
        DisposeFreeTextures(page, next);
        return next is not null || TryCreateTexture(page, out next) ? next : null;
    }

    /// <summary>Makes the smaller levels of pictures that were drawn into a texture.</summary>
    /// <param name="commands">What has drawn them.</param>
    /// <param name="texture">What <see cref="GetTarget"/> gave.</param>
    /// <param name="cache">The images.</param>
    /// <param name="indices">The pictures in the cache. All of them are in this texture.</param>
    public void AddLevels(CommandBuffer commands, ImageTexture texture, ImageCache cache, ReadOnlySpan<int> indices)
    {
        _writer.BeginLevels();
        foreach (var index in indices)
        {
            ref readonly var image = ref cache[index];
            _writer.AddLevels(image.Size, new(Point32.Zero, image.Size), image.Place, image.Levels);
        }
        _writer.DrawLevels(commands, texture);
    }

    /// <summary>Says that a recording reads the images of this frame.</summary>
    public void AddReader(ImageCache cache, RecordingToken recording)
    {
        foreach (var index in cache.LiveImages)
        {
            cache[index].Page?.Texture?.Readers.Add(recording);
        }
    }

    /// <summary>Disposes the textures and views of the pages that have left.</summary>
    public static void DisposeOldPages(ImageCache cache)
    {
        foreach (var page in cache.OldPages)
        {
            foreach (var texture in page.Textures)
            {
                texture.Dispose();
            }
            page.Textures.Clear();
            page.Texture = null;
            page.View?.Dispose();
            page.View = null;
        }
        cache.OldPages.Clear();
    }

    /// <inheritdoc />
    public void Dispose() => _writer.Dispose();

    // Writes as many of the first images as are in a page and fit in a batch.
    private int WriteShared(ImageCache cache, ImagePage page, ReadOnlySpan<int> images)
    {
        var (count, length) = (0, 0L);
        foreach (var index in images)
        {
            ref readonly var image = ref cache[index];
            if (image.Page != page)
            {
                break;
            }
            var nextLength = length + ImageWriter.GetLength(GetBitmap(image).Format, image.Size);
            if (nextLength > _writer.MaxLength && count > 0)
            {
                break;
            }
            (count, length) = (count + 1, nextLength);
        }

        using var batch = _writer.Begin(page.Texture!, (int)length);
        foreach (var index in images[..count])
        {
            ref readonly var image = ref cache[index];
            var bitmap = GetBitmap(image);
            var area = new Rect32(Point32.Zero, image.Size);
            batch.AddPixels(bitmap.Pixels, bitmap.Stride, bitmap.Format, bitmap.Alpha, area, image.Place);
            batch.AddLevels(image.Size, area, image.Place, image.Levels);
        }
        batch.Submit();
        return count;
    }

    private void Write(ImageTexture texture, in CachedImage image)
    {
        var bitmap = GetBitmap(image);
        Write(texture, image, bitmap.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, new(Point32.Zero, bitmap.Size));
    }

    private void Write(ImageTexture texture, in CachedImage image, ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, Rect32 area)
    {
        if (size != image.Size)
        {
            var small = ImageShrinker.Shrink(pixels, size, format, alpha, image.Size);
            _writer.Write(texture, small.Pixels, small.Size, small.Format, small.Alpha, new(Point32.Zero, small.Size), image.Place, image.Levels);
            return;
        }
        _writer.Write(texture, pixels, size, format, alpha, area, image.Place, image.Levels);
    }

    // Finds a texture with the pixels of a bitmap as they are now, or writes them.
    private void Update(ImageCache cache, int index)
    {
        ref readonly var image = ref cache[index];
        if (image.Page is not { } page || !image.Source.TryGetTarget(out var source))
        {
            return;
        }
        var bitmap = (WritableBitmap)source;

        // As long as the pixels are the same, nobody waits for a thread that writes the next ones.
        var isNew = page.Texture?.Revision != bitmap.Revision;
        var next = isNew ? null : page.Texture;
        next ??= GetFreeTexture(page);
        DisposeFreeTextures(page, next);
        if (!isNew)
        {
            return;
        }
        if (next is null && !TryCreateTexture(page, out next))
        {
            cache.Fail(page);
            return;
        }

        using var reader = bitmap.LockRead();
        var changes = reader.GetChangesSince(next.Revision);
        next.Revision = 0; // If something fails
        if (!changes.IsEmpty)
        {
            Write(next, image, reader.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, changes);
        }
        next.Revision = reader.Revision;
        page.Texture = next;
    }

    // One that no recording needs, or null. The one with the newest pixels needs the smallest area.
    private static ImageTexture? GetFreeTexture(ImagePage page)
    {
        ImageTexture? result = null;
        foreach (var texture in page.Textures)
        {
            if ((result is null || texture.Revision > result.Revision) && !texture.Readers.HasAny())
            {
                result = texture;
            }
        }
        return result;
    }

    // Also when a video has stopped, the recordings that needed so many textures are over at some time.
    private static void DisposeFreeTextures(ImagePage page, ImageTexture? next)
    {
        for (var i = page.Textures.Count - 1; i >= 0 && page.Textures.Count > MaxTextures; i--)
        {
            if (page.Textures[i] != next && !page.Textures[i].Readers.HasAny())
            {
                page.Textures[i].Dispose();
                page.Textures.RemoveAt(i);
            }
        }
    }

    private bool TryCreateTexture(ImagePage page)
    {
        if (!TryCreateTexture(page, out var texture))
        {
            return false;
        }
        page.Texture = texture;
        return true;
    }

    // The size and the format are right, so what can fail is that there is no memory.
    private bool TryCreateTexture(ImagePage page, [NotNullWhen(true)] out ImageTexture? texture)
    {
        try
        {
            texture = new(_device, page.Size, page.Levels, page.IsFloat);
            page.Textures.Add(texture);
            if (page.IsShared)
            {
                _writer.Clear(texture); // No image has the places between them. A texture with one image gets all its pixels
            }
            TextureCreated?.Invoke(texture);
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            texture = null;
            return false;
        }
    }

    private bool TryCreateView(ImagePage page, in TextureViewDescription description)
    {
        try
        {
            page.View = _device.CreateTextureView(description);
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    // The picture that is drawn keeps it alive.
    private static Bitmap GetBitmap(in CachedImage image)
        => image.Source.TryGetTarget(out var source) ? (Bitmap)source : throw new InvalidOperationException("An image of the frame is not there any more.");
}
