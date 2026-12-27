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
/// An image that is too large for one texture has pages with parts of it, whose levels the processor makes. A place in them is written once, before a draw reads
/// it. So a recording that is on its way does not see what comes to such a texture.
/// </para>
/// <para>
/// The frames of a <see cref="VideoImage"/> also go into textures that take turns. If its planes are in memory, each frame is converted once, as above. The
/// pixels of planes that are textures count when the GPU executes the commands of the caller, so these commands convert them, in each frame that draws them.
/// Smaller levels are added when somebody needs them. Whoever reads the others already does not see it.
/// </para>
/// </remarks>
/// <param name="device">The device.</param>
/// <param name="maxLength">The most bytes that are written together.</param>
internal sealed partial class ImageStore(GraphicsDevice device, int maxLength = ImageWriter.DefaultMaxLength) : IDisposable
{
    private readonly GraphicsDevice _device = device;
    private readonly ImageWriter _writer = new(device, maxLength);
    private VideoWriter? _videoWriter; // Most programs have no video
    private GainMapWriter? _gainMapWriter; // Most programs have no gain map

    /// <summary>Gets the pipelines for videos: slot 0 for standard videos, slot 1 lazily for HDR highlight roll-off.</summary>
    internal PipelineSet<VideoPipelines> VideoPipelines { get; } = new(i => new(device, hasRollOff: i != 0), 2, isChain: false);

    /// <summary>Gets the compute pipelines for gain maps (slot 0) and HDR bitmap highlight roll-off (slot 1).</summary>
    internal PipelineSet<GainMapPipelines> GainMapPipelines { get; } = new(i => new(device, isRollOff: i != 0), 2, isChain: false);

    /// <summary>
    /// Gets or sets what is called with each new texture before an image is written. A test fills it with numbers that no draw may read.
    /// </summary>
    internal Action<ImageTexture>? TextureCreated { get; set; }

    /// <summary>The workers that halve parts of large images. They keep the memory for the next part.</summary>
    internal ImageReducer Reducer { get; private set; } = new() { MaxHelpers = Math.Min(Environment.ProcessorCount - 1, TileBatch.MostHelpers) };

    /// <summary>Releases the memory that the workers kept. A late helper only knows the old reducer.</summary>
    public void Trim() => Reducer = new() { MaxHelpers = Reducer.MaxHelpers };

    /// <summary>How many pixels of large images have been read from their bitmaps, not copied on the GPU. For tests.</summary>
    internal long PixelsRead { get; private set; }

    /// <summary>
    /// Brings the images of a frame to the GPU, before all commands that are submitted later. If there is no memory for one, the cache has
    /// <see cref="ImageCache.HasFailedImages"/> or <see cref="ImageCache.FailedWindows"/>. A second call for the same frame only adds what it needs now. After an
    /// exception, the cache has to forget everything.
    /// </summary>
    /// <param name="cache">The images, after <see cref="ImageCache.EndFrame"/>.</param>
    /// <param name="commands">The commands of the frame, outside of a pass. The ones that have drawn a picture also make its smaller levels.</param>
    /// <param name="isPicture">Whether they draw a picture, and with it the ones that it shows. Otherwise, only a page with
    /// <see cref="ImagePage.IsDrawnByFrames"/> has its pixels from these commands.</param>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> that is one of the images.</exception>
    public void Upload(ImageCache cache, CommandBuffer commands, bool isPicture = false)
    {
        // A window that has just left can still have most of the pixels of the new one.
        foreach (var image in cache.LargeImages)
        {
            Update(cache, image);
        }
        if (cache.OldPages.Count > 0)
        {
            TakeOldTextures(cache);
        }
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
            if (cache[index] is { State: null, Large: null, Page: { IsGainMap: true } gainMapPage } && cache.IsFirstUpdate(gainMapPage))
            {
                UpdateGainMap(cache, index);
            }
            else if (cache[index] is { State: null, Large: null, Page: { IsRollOff: true } rollOffPage } && cache.IsFirstUpdate(rollOffPage))
            {
                UpdateRollOff(cache, index);
            }
            else if (cache[index] is { State: null, Large: null, Page: { IsVideo: false } page } && cache.IsFirstUpdate(page))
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
            var rollOffHeadroom = cache[index].GainMapWeight;
            var rollOffBits = BitConverter.DoubleToInt64Bits(rollOffHeadroom);
            var next = FindTexture(page, frame, recording, rollOffBits) ?? GetFreeTexture(page);
            page.DisposeFreeTextures(next);

            // No usual video is larger than a texture, so there is no smaller copy for one.
            if (cache.IsLargerThanTexture(page.Size) || (next is null && !TryCreateTexture(page, out next)) || !TryPrepareVideo(frame, next, page.NeededLevels, cache.FrameNumber, rollOffHeadroom))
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
            var rollOffHeadroom = cache[index].GainMapWeight;
            var rollOffBits = BitConverter.DoubleToInt64Bits(rollOffHeadroom);
            var texture = page.Texture!;
            var writtenLevels = texture.WriterFrame == cache.FrameNumber && texture.RollOffHeadroomBits == rollOffBits ? texture.WrittenLevels : 0;
            if (writtenLevels < page.NeededLevels)
            {
                System.Numerics.Vector4? rollOff = rollOffHeadroom > 0
                    ? GainMapFormula.GetRollOffParameters(rollOffHeadroom, frame.Video.Format.EffectivePeakLuminance!.Value)
                    : null;
                _videoWriter!.Record(commands, frame, texture, page.NeededLevels, writtenLevels, rollOff);
                (texture.Revision, texture.WrittenLevels, texture.Writer, texture.WriterFrame, texture.RollOffHeadroomBits) = (0, page.NeededLevels, commands.CurrentRecording, cache.FrameNumber, rollOffBits);
            }
        }
    }

    /// <summary>Generates mip levels <c>1..levels-1</c> of a plane page texture on <paramref name="commands"/> using <c>ImageReduce16</c>.</summary>
    public void GenerateMipmaps(CommandBuffer commands, ImageTexture texture, Size32 size, int levels)
    {
        if (levels <= 1)
        {
            return;
        }
        using var batch = _writer.Begin(texture, commands);
        batch.AddLevels(size, new(Point32.Zero, size), Point32.Zero, levels);
        batch.Submit();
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
        page.DisposeFreeTextures(next);
        return next is not null || TryCreateTexture(page, out next) ? next : null;
    }

    /// <summary>Says that a recording reads the images of this frame.</summary>
    public void AddReader(ImageCache cache, RecordingToken recording)
    {
        foreach (var index in cache.LiveImages)
        {
            cache[index].Page?.Texture?.Readers.Add(recording);
        }
        foreach (var image in cache.LargeImages)
        {
            if (image.WholeIndex >= 0)
            {
                cache[image.WholeIndex].Page?.Texture?.Readers.Add(recording);
            }
            foreach (var page in image.Pages)
            {
                if (image.IsLive && cache.IsInFrame(page))
                {
                    page.Texture?.Readers.Add(recording);
                }
            }
        }
    }

    // A scroll can bring one photo into view for each one that leaves. A late recording still needs its own pixels.
    private static void TakeOldTextures(ImageCache cache)
    {
        foreach (var index in cache.NewImages)
        {
            if (cache[index].Page is not { CanReset: true, Texture: null } page)
            {
                continue;
            }
            foreach (var old in cache.OldPages)
            {
                // IsFloat selects both the texture format and its view in ImageTexture.
                if (old.CanReset && old.Texture is { } texture && old.PhotoFormat == page.PhotoFormat && texture.Size == page.Size
                    && texture.Levels == page.Levels && texture.IsFloat == page.IsFloat && !texture.Readers.HasAny())
                {
                    old.Textures.Remove(texture);
                    old.Texture = null;
                    texture.WrittenArea = default;
                    page.Textures.Add(texture);
                    page.Texture = texture;
                    break;
                }
            }
        }
    }

    /// <summary>Disposes the textures, views and gain map sources of the pages that have left.</summary>
    public static void DisposeOldPages(ImageCache cache, bool keepPhotos = false)
    {
        var pages = cache.OldPages;
        var kept = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            var page = pages[i];
            if (keepPhotos && page.CanReset)
            {
                pages[kept++] = page;
                continue;
            }
            foreach (var texture in page.Textures)
            {
                texture.Dispose();
            }
            page.Textures.Clear();
            page.Texture = null;
            page.GainMapSources?.Dispose();
            page.GainMapSources = null;
            page.View?.Dispose();
            page.View = null;
            cache.Recycle(page);
        }
        pages.RemoveRange(kept, pages.Count - kept);
        foreach (var sources in cache.OldSources)
        {
            sources.Dispose();
        }
        cache.OldSources.Clear();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _gainMapWriter?.Dispose();
        GainMapPipelines.Dispose();
        _videoWriter?.Dispose();
        VideoPipelines.Dispose();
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
    private static ImageTexture? FindTexture(ImagePage page, VideoFrame frame, RecordingToken recording, long rollOffBits)
    {
        foreach (var texture in page.Textures)
        {
            if (texture.RollOffHeadroomBits == rollOffBits && (frame.HasTextures ? texture.Writer == recording : texture.Revision == frame.Revision))
            {
                return texture;
            }
        }
        return null;
    }

    // Does all for a video that needs much memory, so that nothing of it can fail later.
    private bool TryPrepareVideo(VideoFrame frame, ImageTexture texture, int levels, long frameNumber, double rollOffHeadroom)
    {
        try
        {
            _videoWriter ??= new(_device, _writer, VideoPipelines);
            _videoWriter.Prepare(frame.Video.Format, frameNumber, frame.HasTextures, texture.IsFloat, hasRollOff: rollOffHeadroom > 0);
            var rollOffBits = BitConverter.DoubleToInt64Bits(rollOffHeadroom);
            var writtenLevels = texture.Revision == frame.Revision && texture.RollOffHeadroomBits == rollOffBits ? texture.WrittenLevels : 0;
            if (!frame.HasTextures && writtenLevels < levels)
            {
                System.Numerics.Vector4? rollOff = rollOffHeadroom > 0
                    ? GainMapFormula.GetRollOffParameters(rollOffHeadroom, frame.Video.Format.EffectivePeakLuminance!.Value)
                    : null;
                _videoWriter.Write(frame, texture, levels, writtenLevels, rollOff);
                (texture.Revision, texture.WrittenLevels, texture.RollOffHeadroomBits) = (frame.Revision, levels, rollOffBits);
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
                    batch.CopyPixels(old, new(Point32.Zero, old.Size), Point32.Zero, 1);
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
        cache.OnLevelsAdded();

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
        _writer.Write(texture, pixels, size, format, alpha, area, image.Place, texture.Levels);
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
        page.DisposeFreeTextures(next);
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
        Write(next, ref image, bitmap, reader);
    }

    private void Write(ImageTexture next, ref CachedImage image, WritableBitmap bitmap, scoped in WritableBitmap.Reader reader)
    {
        var changes = reader.GetChangesSince(next.Revision);
        next.Revision = 0; // If something fails
        if (!changes.IsEmpty)
        {
            Write(next, ref image, reader.Pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, changes);
        }
        next.Revision = reader.Revision;
        image.Page!.Texture = next;
    }

    // Brings what the frame shows of a large image to its textures.
    private void Update(ImageCache cache, LargeImage image)
    {
        if (!image.Source.TryGetTarget(out var source))
        {
            return;
        }
        if (image.IsRollOff && source is Bitmap hdrBitmap)
        {
            UpdateLargeRollOff(cache, image, hdrBitmap);
            return;
        }
        if (source is Bitmap bitmap)
        {
            WritePages(cache, image, bitmap.Pixels, bitmap.Format, bitmap.Alpha, default);
            return;
        }
        if (source is GainMapImage gainMap)
        {
            UpdateLargeGainMap(cache, image, gainMap);
            return;
        }
        var live = (WritableBitmap)source;
        var whole = image.WholeIndex < 0 ? null : cache[image.WholeIndex].Page;
        var revision = live.Revision;
        var needsWhole = whole is not null && whole.Texture?.Revision != revision;
        if (whole is not null && !needsWhole)
        {
            whole.DisposeFreeTextures(whole.Texture);
        }
        if (HasAllPixels(cache, image, revision) && !needsWhole)
        {
            return; // Nobody waits for a thread that writes the next ones
        }

        // Make room for the pattern before locking the bitmap. The windows and the pattern must read the same revision.
        ImageTexture? next = null;
        if (whole is not null && needsWhole)
        {
            next = GetFreeTexture(whole);
            whole.DisposeFreeTextures(next);
            if (next is null && !TryCreateLargeTexture(cache, whole, out next))
            {
                whole = null;
            }
        }
        using var reader = live.LockRead();
        if (whole is not null && whole.Texture?.Revision != reader.Revision)
        {
            // The bitmap can have changed while we took the lock.
            next ??= GetFreeTexture(whole);
            if (next is not null || TryCreateLargeTexture(cache, whole, out next))
            {
                Write(next, ref cache[image.WholeIndex], live, reader);
            }
        }
        WritePages(cache, image, reader.Pixels, live.Format, live.Alpha, reader);
    }

    private static bool HasAllPixels(ImageCache cache, LargeImage image, long revision)
    {
        var result = true;
        foreach (var page in image.Pages)
        {
            if (cache.IsInFrame(page))
            {
                page.DisposeFreeTextures(page.Texture);
                result &= page.Texture is { } texture && texture.Revision == revision && page.Window!.GetAreaToWrite(texture.WrittenArea) == texture.WrittenArea;
            }
        }
        return result;
    }

    private void WritePages(ImageCache cache, LargeImage image, ReadOnlySpan<byte> pixels, BitmapFormat format, BitmapAlpha alpha, scoped in WritableBitmap.Reader reader)
    {
        for (var i = image.Pages.Count - 1; i >= 0; i--)
        {
            var page = image.Pages[i];
            if (!cache.IsInFrame(page))
            {
                continue;
            }
            var texture = page.Texture;
            if (image.IsLive && texture?.Revision != reader.Revision)
            {
                texture = GetFreeTexture(page);
                page.DisposeFreeTextures(texture);
            }
            if (texture is null)
            {
                if (!TryCreateLargeTexture(cache, page, out texture))
                {
                    continue;
                }
                CopyWindow(cache, page.Window!, texture, reader);
            }
            page.Texture = texture;

            var (window, old) = (page.Window!, texture.WrittenArea);
            if (image.IsLive)
            {
                var changes = Rect32.Intersect(reader.GetChangesSince(texture.Revision), old);
                if (!changes.IsEmpty)
                {
                    var changed = window.IsCrop ? window.Area : window.IsSmallCopy ? window.AlignPixels(changes) : ImageWindow.Align(changes, window.Level, image.Size);
                    WriteArea(texture, window, pixels, format, alpha, changed);
                }
                texture.Revision = reader.Revision;
            }
            var area = window.GetAreaToWrite(old);
            if (old.IsEmpty)
            {
                WriteArea(texture, window, pixels, format, alpha, area);
            }
            else if (area != old)
            {
                WriteArea(texture, window, pixels, format, alpha, new(area.Left, area.Top, area.Right, old.Top));
                WriteArea(texture, window, pixels, format, alpha, new(area.Left, old.Top, old.Left, old.Bottom));
                WriteArea(texture, window, pixels, format, alpha, new(old.Right, old.Top, area.Right, old.Bottom));
                WriteArea(texture, window, pixels, format, alpha, new(area.Left, old.Bottom, area.Right, area.Bottom));
            }
            texture.WrittenArea = area;
        }
    }

    // Take all levels from the window that saves the most work. Its pixels need not be up to date: WritePages brings the changes.
    private void CopyWindow(ImageCache cache, ImageWindow window, ImageTexture target, scoped in WritableBitmap.Reader reader)
    {
        if (window.IsCrop)
        {
            return;
        }
        ImageTexture? source = null;
        Rect32 overlap = default;
        Rect32 from = default;
        var least = Count(window.GetAreaToWrite(default));
        Find(window.Image.Pages, reader);
        Find(cache.OldPages, reader);
        if (source is null)
        {
            return;
        }

        var place = new Point32((overlap.Left - window.Area.Left) >> window.Level, (overlap.Top - window.Area.Top) >> window.Level);
        using var batch = _writer.Begin(target, 0);
        batch.CopyPixels(source, from, place, target.Levels);
        batch.Submit();
        target.WrittenArea = overlap;
        target.Revision = source.Revision;

        void Find(List<ImagePage> pages, scoped in WritableBitmap.Reader changes)
        {
            foreach (var page in pages)
            {
                if (page.Window is not { } other || other.Image != window.Image || other.Level != window.Level || other.IsSmallCopy != window.IsSmallCopy)
                {
                    continue;
                }
                foreach (var texture in page.Textures)
                {
                    if (texture == target || texture.Levels != target.Levels)
                    {
                        continue;
                    }
                    var common = Rect32.Intersect(texture.WrittenArea, window.Area);
                    if (common.IsEmpty)
                    {
                        continue;
                    }
                    var cost = Count(window.GetAreaToWrite(common)) - Count(common);
                    if (window.Image.IsLive && texture.Revision != changes.Revision)
                    {
                        var dirty = Rect32.Intersect(changes.GetChangesSince(texture.Revision), common);
                        if (!dirty.IsEmpty)
                        {
                            cost += Count(window.IsSmallCopy ? window.AlignPixels(dirty) : ImageWindow.Align(dirty, window.Level, window.Image.Size));
                        }
                    }
                    if (cost < least || (cost == least && source is not null && texture.Revision > source.Revision))
                    {
                        (least, source, overlap) = (cost, texture, common);
                        from = ImageReducer.GetPixels(common.Offset(new(-other.Area.Left, -other.Area.Top)), window.Level);
                    }
                }
            }
        }

        static long Count(Rect32 area) => (long)area.Width * area.Height;
    }

    // Writes some pixels of a large image into all levels of a texture.
    private void WriteArea(ImageTexture texture, ImageWindow window, ReadOnlySpan<byte> pixels, BitmapFormat format, BitmapAlpha alpha, Rect32 area)
    {
        if (area.IsEmpty)
        {
            return;
        }

        PixelsRead += (long)area.Width * area.Height;
        // The processor makes the levels, except for the largest one if it is the image itself. The GPU makes the ones of the small copy.
        var (image, hasImage) = (window.Image, window.Level == 0);
        var size = image.Size;
        var way = new Size32(-window.Area.Left, -window.Area.Top);
        if (window.IsCrop)
        {
            // Its first square starts at the corner of the part, not at a multiple of its side.
            pixels = pixels[((area.Top * size.Width + area.Left) * format.BytesPerPixel)..];
            size = area.Size;
            area = new(Point32.Zero, size);
            way = default;
        }
        var count = window.IsSmallCopy ? 1 : texture.Levels;
        var (firstLevel, reducedCount) = hasImage ? (1, count - 1) : (window.Level, count);
        var side = 1L << (window.Level + count - 1);
        var rowsPerBatch = Math.Max(1, _writer.MaxLength / GetLength(GetRows(area.Top, side))) * side;
        for (var top = area.Top; top < area.Bottom;)
        {
            var part = GetRows(top, rowsPerBatch);
            top = part.Bottom;
            using var batch = _writer.Begin(texture, (int)GetLength(part));
            if (hasImage)
            {
                var stride = image.Size.Width * format.BytesPerPixel;
                batch.AddPixels(pixels[(window.Area.Top * stride + window.Area.Left * format.BytesPerPixel)..], stride, format, alpha, part.Offset(way), Point32.Zero);
            }
            if (reducedCount > 0)
            {
                var target = batch.AddLevels(ImageReducer.GetFormat(format, isFloat: texture.IsFloat), alpha == BitmapAlpha.Opaque ? alpha : BitmapAlpha.PremultipliedLinear,
                    ImageReducer.GetPixels(part.Offset(way), firstLevel), firstLevel - window.Level, reducedCount);
                Reducer.Reduce(pixels, size, format, alpha, part, firstLevel, reducedCount, image.SmallLevel + 1, target, image.Size.Width, isFloat: texture.IsFloat);
            }
            if (window.IsSmallCopy && top == area.Bottom)
            {
                batch.AddLevels(texture.Size, ImageReducer.GetPixels(area, window.Level), Point32.Zero, texture.Levels);
            }
            batch.Submit();
        }

        Rect32 GetRows(int top, long count) => new(area.Left, top, area.Right, (int)Math.Min(top + count, area.Bottom));

        long GetLength(Rect32 part) => (hasImage ? ImageWriter.GetLength(format, part.Size) : 0) + ImageReducer.GetLength(format, part, firstLevel, reducedCount, isFloat: texture.IsFloat);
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

    // The old pages were kept for copies. Let them go if the new texture needs the memory.
    private bool TryCreateLargeTexture(ImageCache cache, ImagePage page, [NotNullWhen(true)] out ImageTexture? texture)
    {
        if (TryCreateTexture(page, out texture))
        {
            return true;
        }
        if (cache.OldPages.Count > 0)
        {
            DisposeOldPages(cache);
            if (TryCreateTexture(page, out texture))
            {
                return true;
            }
        }
        cache.Fail(page);
        return false;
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
