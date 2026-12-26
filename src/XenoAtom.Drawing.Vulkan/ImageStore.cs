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
/// The smaller levels come with the pixels if a draw of the same frame needs them. When a later frame is the first one, a texture that has no memory for them
/// is replaced by one that has it, and the GPU copies the pixels.
/// </para>
/// <para>
/// The pixels of a <see cref="WritableBitmap"/> change. A recording that is on its way keeps its pixels, because the new ones go to another
/// texture. Two or three of them take turns, and each one only gets the area that has changed since it was written.
/// </para>
/// <para>
/// The frames of a <see cref="VideoImage"/> also go into textures that take turns. If its planes are in memory, each frame is converted once, as above. The
/// pixels of planes that are textures count when the GPU executes the commands of the caller, so these commands convert them, in each frame that draws them.
/// Smaller levels are added when somebody needs them. Whoever reads the others already does not see it.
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
    private VideoWriter? _videoWriter; // Most programs have no video

    /// <summary>
    /// Gets or sets what is called with each new texture before an image is written. A test fills it with numbers that no draw may read.
    /// </summary>
    internal Action<ImageTexture>? TextureCreated { get; set; }

    /// <summary>
    /// Brings the images of a frame to the GPU, before all commands that are submitted later. If there is no memory for one, the cache has
    /// <see cref="ImageCache.HasFailedImages"/>. After an exception, the cache has to forget everything.
    /// </summary>
    /// <param name="cache">The images, after <see cref="ImageCache.EndFrame"/>.</param>
    /// <param name="commands">The commands of the frame, outside of a pass. The ones that have drawn a picture also make its smaller levels.</param>
    /// <param name="isPicture">Whether they draw a picture, and with it the ones that it shows. Otherwise, only a page with
    /// <see cref="ImagePage.IsDrawnByFrames"/> has its pixels from these commands.</param>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> that is one of the images.</exception>
    public void Upload(ImageCache cache, CommandBuffer commands, bool isPicture = false)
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
                Write(page.Texture!, ref cache[images[0]]);
            }
            images = images[count..];
        }
        cache.OnUploaded();
        foreach (var index in cache.LiveImages)
        {
            if (cache[index] is { State: null, Page: { IsVideo: false } page } && cache.IsFirstUpdate(page))
            {
                Update(cache, index);
            }
        }
        AddLevels(cache, commands, isPicture);
    }

    /// <summary>
    /// Finds a texture for each video of a frame, and converts the frames whose planes are in memory, before all commands that are submitted later. If there is no
    /// memory for one, the cache has <see cref="ImageCache.HasFailedImages"/>. A second call for the same frame only adds the levels that it needs now.
    /// </summary>
    /// <param name="cache">The images, after <see cref="Upload"/>.</param>
    /// <param name="slots">What the videos show.</param>
    /// <param name="recording">The recording that reads them.</param>
    public void PrepareVideos(ImageCache cache, FrameSlots slots, RecordingToken recording)
    {
        foreach (var index in cache.LiveImages)
        {
            if (!TryGetVideo(cache, index, slots, out var page, out var frame))
            {
                continue;
            }
            var next = FindTexture(page, frame, recording) ?? GetFreeTexture(page);
            DisposeFreeTextures(page, next);

            // The conversion does not make a smaller copy for a video that is larger than a texture. No usual video is.
            if (page.IsReduced || (next is null && !TryCreateTexture(page, out next)) || !TryPrepareVideo(frame, next, page.NeededLevels, cache.FrameNumber))
            {
                cache.Fail(page);
                continue;
            }
            page.Texture = next;
        }
    }

    /// <summary>Converts the videos whose planes are textures of the application, with the commands of a recording that reads them.</summary>
    /// <param name="cache">The images, after <see cref="PrepareVideos"/>.</param>
    /// <param name="slots">What the videos show.</param>
    /// <param name="commands">The commands, outside of a pass.</param>
    public void RecordVideos(ImageCache cache, FrameSlots slots, CommandBuffer commands)
    {
        foreach (var index in cache.LiveImages)
        {
            if (!TryGetVideo(cache, index, slots, out var page, out var frame) || !frame.HasTextures)
            {
                continue;
            }
            var texture = page.Texture!;
            var writtenLevels = texture.WriterFrame == cache.FrameNumber ? texture.WrittenLevels : 0;
            if (writtenLevels < page.NeededLevels)
            {
                _videoWriter!.Record(commands, frame, texture, page.NeededLevels, writtenLevels);
                (texture.Revision, texture.WrittenLevels, texture.Writer, texture.WriterFrame) = (0, page.NeededLevels, commands.CurrentRecording, cache.FrameNumber);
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
    public void Dispose()
    {
        _videoWriter?.Dispose();
        _writer.Dispose();
    }

    // Finds the page of an image and the frame that it shows, if it is a video.
    private static bool TryGetVideo(ImageCache cache, int index, FrameSlots slots, [NotNullWhen(true)] out ImagePage? page, [NotNullWhen(true)] out VideoFrame? frame)
    {
        ref readonly var image = ref cache[index];
        page = image.Page;
        frame = page is { IsVideo: true } && image.Source.TryGetTarget(out var source) ? slots.Get(source).Image as VideoFrame : null;
        return page is not null && frame is not null;
    }

    // One that has the frame already, or null. With two histories, two windows of a renderer can show different frames of the same video in turns. If the
    // commands of the caller convert the frames, a recording needs one texture for all of them, because it writes each one before it reads it.
    private static ImageTexture? FindTexture(ImagePage page, VideoFrame frame, RecordingToken recording)
    {
        foreach (var texture in page.Textures)
        {
            if (frame.HasTextures ? texture.Writer == recording : texture.Revision == frame.Revision)
            {
                return texture;
            }
        }
        return null;
    }

    // Does all for a video that needs much memory, so that nothing of it can fail later.
    private bool TryPrepareVideo(VideoFrame frame, ImageTexture texture, int levels, long frameNumber)
    {
        try
        {
            _videoWriter ??= new(_device, _writer);
            _videoWriter.Prepare(frame.Video.Format, frameNumber);
            var writtenLevels = texture.Revision == frame.Revision ? texture.WrittenLevels : 0;
            if (!frame.HasTextures && writtenLevels < levels)
            {
                _videoWriter.Write(frame, texture, levels, writtenLevels);
                (texture.Revision, texture.WrittenLevels) = (frame.Revision, levels);
            }
            return true;
        }
        catch (GraphicsException ex) when (ex is not GraphicsDeviceLostException)
        {
            return false;
        }
    }

    // Makes the smaller levels of the images that still lack them.
    private void AddLevels(ImageCache cache, CommandBuffer commands, bool isPicture)
    {
        for (var images = cache.ImagesWithoutLevels; !images.IsEmpty;)
        {
            ref readonly var first = ref cache[images[0]];
            if (first.HasLevels || first.Page is not { } page)
            {
                images = images[1..]; // They came with its pixels, or there was no memory for its page
                continue;
            }
            var (old, texture) = (page.Texture!, page.Texture!);
            if (old.Levels < page.Levels)
            {
                if (!TryCreateTexture(page, out var larger))
                {
                    cache.FailLevels(page);
                    images = images[1..];
                    continue;
                }
                texture = larger;
            }

            var hasPixelsOfFrame = HasPixelsOfFrame(first);
            var count = 0;
            using (var batch = hasPixelsOfFrame ? _writer.Begin(texture, commands) : _writer.Begin(texture, 0))
            {
                if (texture != old)
                {
                    batch.CopyPixels(old);
                }
                do
                {
                    ref var image = ref cache[images[count]];
                    if (!image.HasLevels)
                    {
                        batch.AddLevels(image.Size, new(Point32.Zero, image.Size), image.Place, image.Levels);
                        image.HasLevels = true;
                    }
                    count++;
                }
                while (count < images.Length && cache[images[count]].Page == page && HasPixelsOfFrame(cache[images[count]]) == hasPixelsOfFrame);
                batch.Submit();
            }
            if (texture != old)
            {
                texture.Revision = old.Revision;
                page.Texture = texture;
                page.Textures.Remove(old);
                old.Dispose();
            }
            images = images[count..];
        }

        // Whether the commands of the frame draw the pixels, so that only they can read them.
        bool HasPixelsOfFrame(in CachedImage image) => image.State is not null && (isPicture || image.Page!.IsDrawnByFrames);
    }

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
            ref var image = ref cache[index];
            var bitmap = GetBitmap(image);
            var area = new Rect32(Point32.Zero, image.Size);
            batch.AddPixels(bitmap.Pixels, bitmap.Stride, bitmap.Format, bitmap.Alpha, area, image.Place);
            if (cache.NeedsLevels(image))
            {
                batch.AddLevels(image.Size, area, image.Place, image.Levels);
                image.HasLevels = true;
            }
        }
        batch.Submit();
        return count;
    }

    private void Write(ImageTexture texture, ref CachedImage image)
    {
        var bitmap = GetBitmap(image);
        Write(texture, ref image, bitmap.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, new(Point32.Zero, bitmap.Size));
    }

    // Writes an image that has the texture alone, with all levels of the texture.
    private void Write(ImageTexture texture, ref CachedImage image, ReadOnlySpan<byte> pixels, Size32 size, BitmapFormat format, BitmapAlpha alpha, Rect32 area)
    {
        if (size != image.Size)
        {
            var small = ImageShrinker.Shrink(pixels, size, format, alpha, image.Size);
            _writer.Write(texture, small.Pixels, small.Size, small.Format, small.Alpha, new(Point32.Zero, small.Size), image.Place, texture.Levels);
        }
        else
        {
            _writer.Write(texture, pixels, size, format, alpha, area, image.Place, texture.Levels);
        }
        image.HasLevels = texture.Levels > 1;
    }

    // Finds a texture with the pixels of a bitmap as they are now, or writes them.
    private void Update(ImageCache cache, int index)
    {
        ref var image = ref cache[index];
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
            Write(next, ref image, reader.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, changes);
        }
        next.Revision = reader.Revision;
        page.Texture = next;
    }

    // One that no recording needs and that has all levels, or null. The one with the newest pixels needs the smallest area.
    private static ImageTexture? GetFreeTexture(ImagePage page)
    {
        ImageTexture? result = null;
        foreach (var texture in page.Textures)
        {
            if ((result is null || texture.Revision > result.Revision) && texture.Levels == page.Levels && !texture.Readers.HasAny())
            {
                result = texture;
            }
        }
        return result;
    }

    // Also when a video has stopped, the recordings that needed so many textures are over at some time. The ones that are too old to have all levels leave too.
    private static void DisposeFreeTextures(ImagePage page, ImageTexture? next)
    {
        for (var i = page.Textures.Count - 1; i >= 0; i--)
        {
            var texture = page.Textures[i];
            if ((page.Textures.Count > MaxTextures || texture.Levels < page.Levels) && texture != next && !texture.Readers.HasAny())
            {
                texture.Dispose();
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
