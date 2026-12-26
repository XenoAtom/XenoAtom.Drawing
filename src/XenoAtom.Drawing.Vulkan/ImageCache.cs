// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>What a texture has: one image, or many small ones. The texture can also be one of the application.</summary>
/// <param name="order">A number that no other page has.</param>
/// <param name="size">The size of the texture.</param>
/// <param name="levels">The number of its levels.</param>
/// <param name="isFloat">Whether a color has 16 bits for each number.</param>
/// <param name="isShared">Whether it has many images.</param>
/// <param name="source">The texture of the application, which has all levels already, or null.</param>
internal sealed class ImagePage(long order, Size32 size, int levels, bool isFloat, bool isShared, TextureImage? source = null) : TexturePage
{
    // Rows of images with a similar height, from the top to the bottom.
    private UnsafeList<Shelf> _shelves = new();
    private readonly long _bytes = source is null ? GetBytes(size, levels, isFloat) : 0; // The budget is for our own

    // Not the image itself, or the cache would keep it alive.
    private readonly BindableResource? _resource = source?.Resource;
    private readonly TextureView? _applicationView = source?.View;
    private int _bottom;

    public long Order { get; } = order;

    public Size32 Size { get; } = size;

    public int Levels { get; } = levels;

    public bool IsFloat { get; } = isFloat;

    public bool IsShared { get; } = isShared;

    /// <summary>Gets the size of an image that is too large for a texture, so that the largest level is a smaller copy. It is empty for all others.</summary>
    public Size32 ReducedFrom { get; init; }

    /// <summary>Gets whether its largest level is a smaller copy of the image.</summary>
    public bool IsReduced => ReducedFrom != default;

    /// <summary>The last frame that drew one of its images.</summary>
    public long LastFrame;

    /// <summary>How many pixels were given to images. A place is never given twice.</summary>
    public long UsedArea;

    /// <summary>How many of these belong to images that are still there.</summary>
    public long LiveArea;

    /// <summary>The texture that the next recording reads, or null if there is none yet. Only <c>ImageStore</c> sets it.</summary>
    public ImageTexture? Texture;

    /// <inheritdoc />
    public override BindableResource Resource => View is { } view ? view : _resource ?? Texture!.View;

    /// <summary>Gets the texture of the application, or null if it is one of ours.</summary>
    public Texture? ApplicationTexture { get; } = source?.Texture;

    /// <summary>Gets the view of ours that this texture needs, because nothing may look at its alpha, or null if it needs none.</summary>
    public TextureViewDescription? OpaqueView { get; } = source?.OpaqueView;

    /// <summary>The view for <see cref="OpaqueView"/>, or null if there is none yet. Only <c>ImageStore</c> sets it.</summary>
    public TextureView? View;

    /// <summary>Gets whether the application has disposed its texture. The memory of the texture is only free without <see cref="View"/>.</summary>
    public bool IsDisposed => ApplicationTexture is { IsDisposed: true } || _applicationView is { IsDisposed: true };

    /// <summary>All textures of ours. There are several only if the pixels change while recordings still need the old ones.</summary>
    public readonly List<ImageTexture> Textures = [];

    /// <summary>Gets how many bytes all textures have, with their levels.</summary>
    public long Bytes => _bytes * Math.Max(1, Textures.Count);

    /// <summary>Gets how many bytes a texture has.</summary>
    public static long GetBytes(Size32 size, int levels, bool isFloat)
    {
        var area = 0L;
        for (var i = 0; i < levels; i++)
        {
            area += (long)Math.Max(1, size.Width >> i) * Math.Max(1, size.Height >> i);
        }
        return area * (isFloat ? 8 : 4);
    }

    /// <summary>Finds a free place.</summary>
    /// <param name="size">The size of the place, a multiple of the alignment.</param>
    /// <param name="alignment">What divides the place: a power of two.</param>
    /// <param name="place">The place.</param>
    public bool TryAdd(Size32 size, int alignment, out Point32 place)
    {
        foreach (ref var shelf in _shelves.AsSpan())
        {
            // A row that is much higher would lose the rest of its height.
            var x = Align(shelf.Right, alignment);
            if (shelf.Height >= size.Height && shelf.Height <= size.Height + size.Height / 4 && shelf.Top % alignment == 0 && x + size.Width <= Size.Width)
            {
                shelf.Right = x + size.Width;
                place = new(x, shelf.Top);
                return true;
            }
        }

        var top = Align(_bottom, alignment);
        if (size.Width > Size.Width || top + size.Height > Size.Height)
        {
            place = default;
            return false;
        }
        _shelves.Add(new() { Top = top, Height = size.Height, Right = size.Width });
        _bottom = top + size.Height;
        place = new(0, top);
        return true;
    }

    private static int Align(int value, int alignment) => (value + alignment - 1) & -alignment;

    private struct Shelf
    {
        public int Top;
        public int Height;
        public int Right;
    }
}

/// <summary>An image that has a place in a texture.</summary>
internal struct CachedImage
{
    /// <summary>The image. The cache does not keep it alive.</summary>
    public WeakReference<ImageSource> Source;

    /// <summary>The <see cref="ImageSource.Id"/> of the image.</summary>
    public long Id;

    /// <summary>Its page, or null if there was no memory for it, or if this is not an image any more.</summary>
    public ImagePage? Page;

    /// <summary>Where the largest level is.</summary>
    public Point32 Place;

    /// <summary>The size of the largest level, which is smaller than the image if this is too large for a texture.</summary>
    public Size32 Size;

    public int Levels;

    /// <summary>The range of the pixels that are drawn, which can differ between a texture and its fallback.</summary>
    public bool HasExtendedRange;

    /// <summary>How many pixels of the page it takes.</summary>
    public long Area;

    /// <summary>The last frame that drew it.</summary>
    public long LastFrame;

    /// <summary>Gets what a paint needs to know of it.</summary>
    public readonly ImagePlace GetPlace() => new(Place, Size, Levels, HasExtendedRange);
}

/// <summary>
/// Decides in which texture each image is, and which ones leave when there are too many. It knows the pages, but no object of the GPU.
/// </summary>
/// <remarks>
/// <para>
/// Small images share pages, so that many of them need few textures. An image that is larger, or one whose pixels change, has a page of its own.
/// </para>
/// <para>
/// A place is written once. When most of a shared page is of no use any more, the page leaves, and the images that are drawn again get a place in
/// another one. A recording that still needs the page keeps its texture alive.
/// </para>
/// <para>
/// In a frame, call <see cref="BeginFrame"/>, then <see cref="GetImage"/> for all images, and then <see cref="EndFrame"/>. The images of
/// <see cref="NewImages"/> need their pixels or their view, the ones of <see cref="LiveImages"/> may have changed, and the pages of
/// <see cref="OldPages"/> are not used any more.
/// </para>
/// </remarks>
internal sealed class ImageCache
{
    /// <summary>What the textures can have if nobody says something else: 256 MB.</summary>
    public const long DefaultMaxBytes = 256L << 20;

    private const int MinPageSize = 512;
    private const int MaxPageSize = 2048;

    // The smallest level of a shared image has 4 to 7 pixels in its longer direction. This is the number for the largest shared image.
    private const int SharedLevels = 7;

    // The time between two looks for images that nobody has any more. With 60 frames in a second, these are 2 seconds.
    private const int SweepInterval = 120;

    private readonly int _maxTextureSize;
    private readonly long _maxBytes;
    private readonly Comparison<int> _comparison;
    private readonly List<ImagePage> _pages = [];
    private readonly List<ImagePage> _oldPages = [];
    private UnsafeDictionary<long, int> _indices = new();
    private UnsafeList<CachedImage> _images = new();
    private UnsafeList<int> _freeIndices = new();
    private UnsafeList<int> _newImages = new();
    private UnsafeList<int> _liveImages = new();
    private UnsafeList<int> _failedImages = new();
    private long _frame;
    private long _pageCount;
    private int _reducedPages;

    /// <summary>Creates a cache without images.</summary>
    /// <param name="maxTextureSize">The largest width and height of a texture.</param>
    /// <param name="maxBytes">How many bytes the textures can have. What a single frame draws can need more.</param>
    public ImageCache(int maxTextureSize, long maxBytes = DefaultMaxBytes)
    {
        _maxTextureSize = Math.Min(maxTextureSize, ushort.MaxValue); // GpuImage and GpuImageJob pack two sizes in one uint.
        _maxBytes = maxBytes;
        _comparison = (left, right) => this[left].Page!.Order.CompareTo(this[right].Page!.Order);
    }

    /// <summary>Gets the number of images.</summary>
    public int Count => _images.Count - _freeIndices.Count;

    /// <summary>Gets how many bytes the textures have.</summary>
    public long Bytes
    {
        get
        {
            var bytes = 0L;
            foreach (var page in _pages)
            {
                bytes += page.Bytes;
            }
            return bytes;
        }
    }

    /// <summary>Gets the pages.</summary>
    public IReadOnlyList<ImagePage> Pages => _pages;

    /// <summary>
    /// Gets the images whose pixels are not on the GPU yet, and the textures of the application that need an <see cref="ImagePage.OpaqueView"/>.
    /// After <see cref="EndFrame"/>, the ones of a page follow each other. The ones whose pixels change are not among them.
    /// </summary>
    public ReadOnlySpan<int> NewImages => _newImages.AsSpan();

    /// <summary>Gets the images of this frame whose pixels can change.</summary>
    public ReadOnlySpan<int> LiveImages => _liveImages.AsSpan();

    /// <summary>Gets whether an image of this frame has no page, because there was no memory for it.</summary>
    public bool HasFailedImages => _failedImages.Count > 0;

    /// <summary>Gets whether a page has <see cref="ImagePage.IsReduced"/>. Most programs never have one.</summary>
    public bool HasReducedImages => _reducedPages > 0;

    /// <summary>Whether this frame prepared the image. Skipping a failed image can make room for commands beyond the original paint limit.</summary>
    public bool IsPrepared(ImageSource source) => _indices.TryGetValue(source.Id, out var index) && this[index].LastFrame == _frame && this[index].Page is not null;

    /// <summary>Gets the pages that have left.</summary>
    public List<ImagePage> OldPages => _oldPages;

    /// <summary>Gets an image by the index that <see cref="GetImage"/> returned.</summary>
    public ref CachedImage this[int index] => ref _images.UnsafeGetRefAt(index);

    /// <summary>Starts a frame. The indices of the last one are not valid any more.</summary>
    public void BeginFrame()
    {
        _frame++;
        _liveImages.Clear();
        foreach (var index in _failedImages.AsSpan())
        {
            Remove(index); // The next draw tries again
        }
        _failedImages.Clear();
        if (_frame % SweepInterval == 0)
        {
            RemoveLostImages();
        }
        for (var i = _pages.Count - 1; i >= 0; i--)
        {
            if (_pages[i].IsDisposed)
            {
                Leave(_pages[i]); // Our view would keep the memory of the texture
            }
        }
    }

    /// <summary>Gets the place of an image, and gives it one if it has none.</summary>
    /// <param name="source">The image.</param>
    /// <param name="isFloat">Whether its pixels need 16 bits for each number.</param>
    /// <param name="isLive">Whether its pixels can change.</param>
    /// <returns>Its index, until the next frame begins. It has no page if there was no memory for it in this frame.</returns>
    public int GetImage(ImageSource source, bool isFloat, bool isLive)
    {
        ref var index = ref _indices.GetValueRefOrAddDefault(source.Id, out var exists);
        if (!exists)
        {
            index = AddImage(source, isFloat, isLive);
        }
        ref var image = ref this[index];
        if (image.LastFrame != _frame)
        {
            image.LastFrame = _frame;
            image.Page!.LastFrame = _frame;
            if (isLive)
            {
                _liveImages.Add(index);
            }
        }
        return index;
    }

    /// <summary>Gets an image that is a texture of the application. It needs no place and no pixels.</summary>
    /// <param name="source">The image.</param>
    /// <returns>Its index, until the next frame begins.</returns>
    public int GetTexture(TextureImage source)
    {
        ref var index = ref _indices.GetValueRefOrAddDefault(source.Id, out var exists);
        if (!exists)
        {
            var page = new ImagePage(_pageCount++, source.Size, source.Levels, isFloat: false, isShared: false, source);
            _pages.Add(page);
            index = AddImage(new() { Source = new(source), Id = source.Id, Page = page, Size = source.Size, Levels = source.Levels, HasExtendedRange = source.HasExtendedRange, Area = (long)source.Size.Width * source.Size.Height });
            if (page.OpaqueView is not null)
            {
                _newImages.Add(index);
            }
        }
        ref var image = ref this[index];
        if (image.LastFrame != _frame)
        {
            image.LastFrame = _frame;
            image.Page!.LastFrame = _frame;
        }
        return index;
    }

    /// <summary>Lets pages leave until there are not too many bytes. The ones of this frame stay.</summary>
    public void EndFrame()
    {
        if (_newImages.Count > 1)
        {
            _newImages.AsSpan().Sort(_comparison);
        }
        for (var bytes = Bytes; bytes > _maxBytes;)
        {
            ImagePage? oldest = null;
            foreach (var page in _pages)
            {
                if (page.LastFrame < _frame && page.Bytes > 0 && (oldest is null || page.LastFrame < oldest.LastFrame))
                {
                    oldest = page;
                }
            }
            if (oldest is null)
            {
                return;
            }
            bytes -= oldest.Bytes;
            Leave(oldest);
        }
    }

    /// <summary>Says that the new images have their pixels and views.</summary>
    public void OnUploaded() => _newImages.Clear();

    /// <summary>Says that there is no memory for a page. Its images have none until the next frame, which tries again.</summary>
    public void Fail(ImagePage page)
    {
        for (var i = 0; i < _images.Count; i++)
        {
            if (this[i].Page == page)
            {
                this[i].Page = null;
                _failedImages.Add(i);
            }
        }
        RemovePage(page);
    }

    // Forgets a page with all its images.
    private void Leave(ImagePage page)
    {
        for (var i = 0; i < _images.Count; i++)
        {
            if (this[i].Page == page)
            {
                Remove(i);
            }
        }
        RemovePage(page);
    }

    private void RemovePage(ImagePage page)
    {
        _pages.Remove(page);
        _oldPages.Add(page);
        _reducedPages -= page.IsReduced ? 1 : 0;
    }

    /// <summary>
    /// Forgets everything. This is needed after a frame that ended with an exception, because nobody knows which images have their pixels.
    /// </summary>
    public void Clear()
    {
        _oldPages.AddRange(_pages);
        _pages.Clear();
        _indices.Clear();
        _images.Clear();
        _freeIndices.Clear();
        _newImages.Clear();
        _liveImages.Clear();
        _failedImages.Clear();
        _reducedPages = 0;
    }

    private int AddImage(ImageSource source, bool isFloat, bool isLive)
    {
        var size = source.Size;
        var image = new CachedImage { Source = new(source), Id = source.Id, HasExtendedRange = source.HasExtendedRange };
        if (ImageLevels.IsShared(size, isLive) && _maxTextureSize >= MinPageSize)
        {
            // Each level begins at a whole pixel, and no two images have a pixel together.
            image.Levels = ImageLevels.GetCount(size, isShared: true);
            var alignment = 1 << (image.Levels - 1);
            var place = new Size32((size.Width + alignment - 1) & -alignment, (size.Height + alignment - 1) & -alignment);
            image.Area = (long)place.Width * place.Height;
            image.Page = FindPlace(place, alignment, isFloat, out image.Place);
        }
        else
        {
            while (Math.Max(size.Width, size.Height) > _maxTextureSize)
            {
                size = new(Math.Max(1, size.Width / 2), Math.Max(1, size.Height / 2));
            }
            image.Levels = ImageLevels.GetCount(size, isShared: false);
            image.Area = (long)size.Width * size.Height;
            image.Page = new(_pageCount++, size, image.Levels, isFloat, isShared: false) { ReducedFrom = size == source.Size ? default : source.Size };
            _reducedPages += image.Page.IsReduced ? 1 : 0;
            _pages.Add(image.Page);
        }
        image.Size = size;
        var index = AddImage(image);
        if (!isLive)
        {
            _newImages.Add(index);
        }
        return index;
    }

    private int AddImage(in CachedImage image)
    {
        image.Page!.UsedArea += image.Area;
        image.Page.LiveArea += image.Area;
        int index;
        if (_freeIndices.Count > 0)
        {
            index = _freeIndices[_freeIndices.Count - 1];
            _freeIndices.UnsafeSetCount(_freeIndices.Count - 1);
            this[index] = image;
        }
        else
        {
            index = _images.Count;
            _images.Add(image);
        }
        return index;
    }

    private ImagePage FindPlace(Size32 size, int alignment, bool isFloat, out Point32 place)
    {
        // The last page has the most room.
        var count = 0;
        for (var i = _pages.Count - 1; i >= 0; i--)
        {
            var page = _pages[i];
            if (page.IsShared && page.IsFloat == isFloat)
            {
                if (page.TryAdd(size, alignment, out place))
                {
                    return page;
                }
                count++;
            }
        }

        // A few icons do not need a large page.
        var pageSize = Math.Min(MinPageSize << Math.Min(count, BitOperations.Log2(MaxPageSize / MinPageSize)), _maxTextureSize);
        var newPage = new ImagePage(_pageCount++, new(pageSize, pageSize), Math.Min(SharedLevels, BitOperations.Log2((uint)pageSize) + 1), isFloat, isShared: true);
        _pages.Add(newPage);
        var isAdded = newPage.TryAdd(size, alignment, out place);
        Debug.Assert(isAdded);
        return newPage;
    }

    private void Remove(int index)
    {
        ref var image = ref this[index];
        if (image.Page is not null)
        {
            image.Page.LiveArea -= image.Area;
        }
        _indices.Remove(image.Id);
        image = default;
        _freeIndices.Add(index);
    }

    // The images that nobody has any more, and the shared pages that are mostly empty because of it.
    private void RemoveLostImages()
    {
        for (var i = 0; i < _images.Count; i++)
        {
            if (this[i].Page is not null && !this[i].Source.TryGetTarget(out _))
            {
                Remove(i);
            }
        }
        for (var i = _pages.Count - 1; i >= 0; i--)
        {
            var page = _pages[i];
            var isFull = page.UsedArea * 2 > (long)page.Size.Width * page.Size.Height;
            if (page.LiveArea == 0 || (isFull && page.LiveArea * 4 < page.UsedArea))
            {
                Leave(page);
            }
        }
    }
}
