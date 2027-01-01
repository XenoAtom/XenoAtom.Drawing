// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Gpu;

/// <summary>What a texture has: one image, or many small ones. The texture can also be one of the application.</summary>
/// <param name="order">A number that no other page has.</param>
/// <param name="size">The size of the texture.</param>
/// <param name="levels">The number of its levels, until <see cref="SetLevels"/>.</param>
/// <param name="isFloat">Whether a color has 16 bits for each number.</param>
/// <param name="isShared">Whether it has many images.</param>
/// <param name="source">The texture of the application, which has all levels already, or null.</param>
internal sealed class ImagePage(long order, Size32 size, int levels, bool isFloat, bool isShared, TextureImage? source = null) : TexturePage
{
    // Rows of images with a similar height, from the top to the bottom.
    private UnsafeList<Shelf> _shelves = new();
    private long _bytes = source is null ? ImageLevels.GetBytes(size, levels, isFloat) : 0; // The budget is for our own

    // Not the image itself, or the cache would keep it alive.
    private readonly BindableResource? _resource = source?.Resource;
    private readonly TextureView? _applicationView = source?.View;
    private int _bottom;

    private long _levelsFrame;

    public long Order { get; private set; } = order;

    public Size32 Size { get; private set; } = size;

    /// <summary>Gets the number of levels that its texture needs. The one that is there can have fewer until <c>ImageStore</c> replaces it.</summary>
    public int Levels { get; private set; } = levels;

    public bool IsFloat { get; private set; } = isFloat;

    public bool IsShared { get; } = isShared;

    /// <summary>
    /// Gets whether it has a picture that is drawn again by the commands of each frame, because it shows a texture of the application. Then one texture is
    /// enough: each recording writes it before it reads it.
    /// </summary>
    public bool IsDrawnByFrames { get; init; }

    /// <summary>Gets whether it has a video.</summary>
    public bool IsVideo { get; init; }

    /// <summary>Gets the kind of applied shader processing for this page (gain map or HDR highlight roll-off).</summary>
    public AppliedImageKind AppliedKind { get; init; }

    /// <summary>Gets whether this page holds an applied gain map or highlight roll-off image.</summary>
    public bool IsApplied => AppliedKind != AppliedImageKind.None;

    /// <summary>Gets whether it has an applied gain map image.</summary>
    public bool IsGainMap => AppliedKind == AppliedImageKind.GainMap;

    /// <summary>Source textures (base and per-level raw maps) owned by this applied gain map page, or null.</summary>
    public GainMapPageSources? GainMapSources;

    /// <summary>Gets how many levels of a video this frame reads until now. Most frames need only the largest one.</summary>
    public int NeededLevels { get; private set; }

    /// <summary>The last frame that drew one of its images.</summary>
    public long LastFrame;

    // Mark all pages that leave together so we need only one pass over their images.
    public bool IsLeaving;

    /// <summary>The age for the budget. The small copy is the last to leave when a view zooms in.</summary>
    public long LastUse => Window is { IsSmallCopy: true } copy ? copy.Image.LastFrame : LastFrame;

    /// <summary>The last frame that has looked for changes of its pixels.</summary>
    public long LastUpdate;

    /// <summary>How many pixels were given to images. A place is never given twice.</summary>
    public long UsedArea;

    /// <summary>How many of these belong to images that are still there.</summary>
    public long LiveArea;

    /// <summary>The texture that the next recording reads, or null if there is none yet. Only <c>ImageStore</c> sets it.</summary>
    public ImageTexture? Texture;

    /// <inheritdoc />
    public override BindableResource Resource => View is { } view ? view : _resource ?? Texture!.View;

    /// <summary>Gets the texture of the application, or null if it is one of ours.</summary>
    public Texture? ApplicationTexture { get; } = source?.DeviceTexture;

    /// <summary>Gets what keeps a version of a surface from being written again too soon.</summary>
    public SurfaceReaders? SurfaceReaders { get; } = source?.SurfaceReaders;

    /// <summary>Gets the view of ours that this texture needs, because nothing may look at its alpha, or null if it needs none.</summary>
    public TextureViewDescription? OpaqueView { get; } = source?.OpaqueView;

    /// <summary>Gets what it has of a large image, or null for all others.</summary>
    public ImageWindow? Window { get; init; }

    /// <summary>The view for <see cref="OpaqueView"/>, or null if there is none yet. Only <c>ImageStore</c> sets it.</summary>
    public TextureView? View;

    /// <summary>Gets whether the application has disposed its texture. The memory of the texture is only free without <see cref="View"/>.</summary>
    public bool IsDisposed => ApplicationTexture is { IsDisposed: true } || _applicationView is { IsDisposed: true };

    /// <summary>All textures of ours. There are several only if the pixels change while recordings still need the old ones.</summary>
    public readonly List<ImageTexture> Textures = [];

    /// <summary>Gets how many bytes all textures have, with their levels and any owned gain map sources.</summary>
    public long Bytes => _bytes * Math.Max(1, Textures.Count) + (GainMapSources?.Bytes ?? 0);

    /// <summary>Keeps the next texture and the ones that recordings still read. An active page can also keep spare textures for writes.</summary>
    public void DisposeFreeTextures(ImageTexture? next, int keep = 3)
    {
        for (var i = Textures.Count - 1; i >= 0; i--)
        {
            var texture = Textures[i];
            if ((Textures.Count > keep || texture.Levels < Levels) && texture != next && !texture.Readers.HasAny())
            {
                texture.Dispose();
                Textures.RemoveAt(i);
            }
        }
    }

    /// <summary>Only a whole, fixed bitmap on a page of its own can give or take a texture.</summary>
    public bool CanReset => Photo is not null && Window is null;

    // The bitmap can be gone before its texture leaves. Keep its format and reuse its weak reference.
    public WeakReference<ImageSource>? Photo { get; init; }
    public (BitmapFormat Format, BitmapAlpha Alpha) PhotoFormat;

    /// <summary>Gives the empty page to the next photo.</summary>
    public void Reset(long order, Bitmap photo, bool isFloat)
    {
        Debug.Assert(CanReset && Textures.Count == 0);
        Photo!.SetTarget(photo);
        (Order, Size, IsFloat) = (order, photo.Size, isFloat);
        SetLevels(1);
        (LastFrame, LastUpdate, UsedArea, LiveArea) = (0, 0, 0, 0);
    }

    /// <summary>Changes the number of levels.</summary>
    public void SetLevels(int levels)
    {
        Levels = levels;
        _bytes = ImageLevels.GetBytes(Size, levels, IsFloat);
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

    /// <summary>Starts to count the levels of a video, unless this frame has done it.</summary>
    /// <param name="frame">The <see cref="ImageCache.FrameNumber"/>.</param>
    public void BeginLevels(long frame)
    {
        if (_levelsFrame != frame)
        {
            (_levelsFrame, NeededLevels) = (frame, 1);
        }
    }

    /// <summary>Says that this frame reads so many levels of a video.</summary>
    public void NeedLevels(int count) => NeededLevels = Math.Max(NeededLevels, count);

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

    /// <summary>How many levels it can have, with the largest one.</summary>
    public int Levels;

    /// <summary>Whether the texture has the pixels of all levels, and not only the ones of the largest.</summary>
    public bool HasLevels;

    /// <summary>The last frame that needed smaller levels which were not there.</summary>
    public long LastFrameWithoutLevels;

    /// <summary>The numbers of the pixels that are drawn, which can differ between a texture and its fallback.</summary>
    public ImageColors Colors;

    /// <summary>How many pixels of the page it takes.</summary>
    public long Area;

    /// <summary>The last frame that drew it.</summary>
    public long LastFrame;

    /// <summary>The image if it is too large for one texture, or null for all others. Its pixels are in other pages.</summary>
    public LargeImage? Large;

    /// <summary>What its pixels show if it is a <see cref="PictureImage"/>, or null for all others.</summary>
    public PictureImageState? State;

    /// <summary>Whether a picture was drawn into its place. Recordings can read it there.</summary>
    public bool IsDrawn;

    /// <summary>For an applied <see cref="GainMapImage"/>, the signed weight currently assigned to this entry.</summary>
    public double GainMapWeight;

    /// <summary>For an applied <see cref="GainMapImage"/>, its <see cref="ImageSource.Id"/>, or 0 for all other images.</summary>
    public long GainMapSourceId;
}

/// <summary>
/// Decides in which texture each image is, and which ones leave when there are too many. It knows the pages, but no object of the GPU.
/// </summary>
/// <remarks>
/// <para>
/// Small images share pages, so that many of them need few textures. An image that is larger, or one whose pixels change, has a page of its own.
/// </para>
/// <para>
/// An image gets its smaller levels when a draw needs them for the first time, see <see cref="UseLevels"/>. A page of its own has no memory for them before.
/// A shared page always has it, but nobody makes levels that are not needed.
/// </para>
/// <para>
/// An image that is larger than a texture, or that needs more than the budget with all levels, is a <see cref="LargeImage"/>. A draw of it gets a page with
/// the part that it shows, or one with a small copy of the image.
/// </para>
/// <para>
/// A place is written once. When most of a shared page is of no use any more, the page leaves, and the images that are drawn again get a place in
/// another one. A recording that still needs the page keeps its texture alive.
/// </para>
/// <para>
/// In a frame, call <see cref="BeginFrame"/>, then <see cref="GetImage"/> for all images, and then <see cref="EndFrame"/>. The images of
/// <see cref="NewImages"/> need their pixels or their view, the ones of <see cref="LiveImages"/> may have changed, the ones of
/// <see cref="ImagesWithoutLevels"/> need these, and the pages of <see cref="OldPages"/> are not used any more.
/// </para>
/// <para>
/// The pictures that a frame shows as images are frames of their own before it. All of these are parts of one frame, and what one of them has used stays for
/// the others.
/// </para>
/// </remarks>
internal sealed partial class ImageCache : IPictureImagePixels
{
    /// <summary>What the textures can have if nobody says something else: 256 MB.</summary>
    public const long DefaultMaxBytes = ImageLevels.DefaultMaxBytes;

    private const int MinPageSize = 512;
    private const int MaxPageSize = 2048;

    // The smallest level of a shared image has 4 to 7 pixels in its longer direction. This is the number for the largest shared image.
    private const int SharedLevels = 7;

    // The small copy of a large image, and the image itself for patterns, are images of their own. No ImageSource.Id is so large.
    private const long SmallCopyKey = 1L << 62;
    private const long WholeImageKey = 1L << 61;

    // The time between two looks for images that nobody has any more. With 60 frames in a second, these are 2 seconds.
    internal const int SweepInterval = 120;

    private readonly int _maxTextureSize;
    // Window sizes and mip levels depend on _maxBytes. Only page eviction uses the retention budget.
    private readonly long _maxBytes;
    private readonly long? _retainedBytes;
    private readonly Comparison<int> _comparison;
    private readonly List<ImagePage> _pages = [];
    private readonly List<ImagePage> _oldPages = [];
    private readonly List<GainMapPageSources> _oldSources = [];
    private readonly ImagePage _pageOfLargeImages = new(-1, default, 1, isFloat: false, isShared: false); // It has nothing
    private readonly List<LargeImage> _largeImages = [];
    private UnsafeDictionary<long, int> _indices = new();
    private UnsafeList<CachedImage> _images = new();
    private UnsafeList<ImagePage> _freePages = new();
    private UnsafeList<int> _freeIndices = new();
    private UnsafeList<int> _newImages = new();
    private UnsafeList<int> _liveImages = new();
    private UnsafeList<int> _imagesWithoutLevels = new();
    private UnsafeList<int> _failedImages = new();
    private long _frame;
    private long _firstFrame; // The first part of the current one
    private long _previousFrame; // The first part of the previous frame
    private long _topFrame; // Incremented once per top-level frame (not per sub-pass)
    private int _framesSinceSweep;
    private FrameSlots? _slots;
    private RenderOptions _options;
    private double? _pictureHeadroom;
    private long _pageCount;

    /// <summary>Creates a cache without images.</summary>
    /// <param name="maxTextureSize">The largest width and height of a texture.</param>
    /// <param name="maxBytes">How many bytes the textures can have. What a single frame draws can need more.</param>
    /// <param name="retainedBytes">An optional limit for what stays between frames.</param>
    public ImageCache(int maxTextureSize, long maxBytes = DefaultMaxBytes, long? retainedBytes = null)
    {
        _maxTextureSize = Math.Min(maxTextureSize, ushort.MaxValue); // GpuImage and GpuImageJob pack two sizes in one uint.
        _maxBytes = maxBytes;
        _retainedBytes = retainedBytes;
        _comparison = (left, right) => this[left].Page!.Order.CompareTo(this[right].Page!.Order);
    }

    /// <summary>Gets the largest texture side for a gain map page so a 1.5x map window still fits within <c>_maxTextureSize</c>.</summary>
    private int MaxGainMapTextureSize => Math.Max(1, (_maxTextureSize - 4) * 2 / 3);

    /// <summary>Gets what the windows of large images can have.</summary>
    public ImageWindowLimits WindowLimits => new(_maxTextureSize, _maxBytes);

    /// <summary>Gets what the windows of <paramref name="image"/> can have.</summary>
    public ImageWindowLimits GetWindowLimits(LargeImage image) => new(image.IsGainMap ? MaxGainMapTextureSize : _maxTextureSize, _maxBytes);

    /// <summary>Gets the largest width and height of a picture image: one that the GPU can also draw into.</summary>
    public int MaxPictureSize { get; init; } = ushort.MaxValue;

    /// <summary>Gets the number of images.</summary>
    public int Count => _images.Count - _freeIndices.Count;

    /// <summary>Gets how many images were thrown out since the cache was created.</summary>
    public long RemovedCount { get; private set; }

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

    /// <summary>
    /// Gets the images of this frame that need smaller levels and did not have them. New ones and those that change can have got them with their pixels, see
    /// <see cref="CachedImage.HasLevels"/>. After <see cref="EndFrame"/>, the ones of a page follow each other.
    /// </summary>
    public ReadOnlySpan<int> ImagesWithoutLevels => _imagesWithoutLevels.AsSpan();

    /// <summary>Gets the large images of this frame. Their pages can lack pixels.</summary>
    public List<LargeImage> LargeImages => _largeImages;

    /// <summary>Gets how many windows of large images this frame does not have, because there was no memory for them.</summary>
    public int FailedWindows { get; private set; }

    /// <summary>Gets the number of the frame, which all of its parts have.</summary>
    public long FrameNumber => _firstFrame;

    /// <summary>Gets how many images of this frame have no page, because there was no memory for them.</summary>
    public int FailedImages => _failedImages.Count;

    /// <summary>Gets whether there is such an image.</summary>
    public bool HasFailedImages => _failedImages.Count > 0;

    /// <summary>Gets whether an image of this frame lacks its smaller levels, because there was no memory for them.</summary>
    public bool HasFailedLevels { get; private set; }

    /// <summary>Whether this frame prepared the image. Skipping a failed image can make room for commands beyond the original paint limit.</summary>
    /// <param name="source">The image.</param>
    /// <param name="isWhole">Whether the draw needs all of it, see <see cref="GetWholeImage"/>.</param>
    public bool IsPrepared(ImageSource source, bool isWhole)
    {
        return IsReady(source.Id, out var index) && (!isWhole || this[index].Large is not { } large || IsLargerThanTexture(large.Size) || IsReady(source.Id | WholeImageKey, out _));

        bool IsReady(long id, out int index) => _indices.TryGetValue(id, out index) && this[index].LastFrame == _frame && this[index].Page is not null;
    }

    /// <summary>Gets whether this frame draws something from a page.</summary>
    public bool IsInFrame(ImagePage page) => page.LastFrame == _frame;

    /// <summary>Gets whether no part of this frame has looked for changes in a page yet, and notes that one does now.</summary>
    public bool IsFirstUpdate(ImagePage page)
    {
        var isFirst = page.LastUpdate < _firstFrame;
        page.LastUpdate = _frame;
        return isFirst;
    }

    /// <summary>Gets the pages that have left.</summary>
    public List<ImagePage> OldPages => _oldPages;

    /// <summary>Keeps empty pages for the next photos that come into view together.</summary>
    public void Recycle(ImagePage page)
    {
        // The most pages ever in use bounds this list. Clear and Trim leave no active page.
        if (page.CanReset && _pages.Count > 0)
        {
            _freePages.Add(page);
        }
    }

    /// <summary>Gets the dropped gain map sources waiting for disposal.</summary>
    public List<GainMapPageSources> OldSources => _oldSources;

    /// <summary>Gets the current top-level frame count (incremented once per render, not per sub-pass).</summary>
    public long TopFrame => _topFrame;

    /// <summary>Gets an image by the index that <see cref="GetImage"/> returned.</summary>
    public ref CachedImage this[int index] => ref _images.UnsafeGetRefAt(index);

    /// <summary>Starts a frame. The indices of the last one are not valid any more.</summary>
    /// <param name="isPart">Whether it is another part of the last one. Then the images that were used in the others stay, and their pixels do not change.</param>
    public void BeginFrame(bool isPart = false)
    {
        _frame++;
        if (!isPart)
        {
            _previousFrame = _firstFrame;
            _firstFrame = _frame;
            _topFrame++;
        }
        _liveImages.Clear();
        _imagesWithoutLevels.Clear();
        _largeImages.Clear();
        HasFailedLevels = false;
        FailedWindows = 0;
        foreach (var index in _failedImages.AsSpan())
        {
            Remove(index); // The next draw tries again
        }
        _failedImages.Clear();
        if (isPart)
        {
            return;
        }
        if (++_framesSinceSweep == SweepInterval)
        {
            _framesSinceSweep = 0;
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
        Use(index, isLive);
        return index;
    }

    /// <summary>Says that this frame draws a large image, before any other question about it.</summary>
    public void Use(LargeImage image)
    {
        if (image.LastFrame != _frame)
        {
            image.BeginFrame(_frame);
            _largeImages.Add(image);
        }
    }

    /// <summary>Gets the page with the part of a large image that a draw reads.</summary>
    /// <param name="image">The image.</param>
    /// <param name="draw">What the draw reads.</param>
    public ImagePage GetWindow(LargeImage image, in LargeImageDraw draw)
    {
        var page = image.FindWindow(draw);
        if (page is null)
        {
            var area = image.GetArea(draw, GetWindowLimits(image));
            var window = new ImageWindow(image, draw.Level, area, isSmallCopy: false);
            var size = window.IsCrop ? ImageReducer.GetPixels(new(Point32.Zero, area.Size), draw.Level).Size : ImageWindow.GetTextureSize(area, draw.Level);
            // The third level also serves a view just beyond the next change of level.
            page = new(_pageCount++, size, draw.LevelCount > 1 ? 3 : 1, image.IsFloat, isShared: false)
            {
                Window = window,
                AppliedKind = image.AppliedKind,
                LiveArea = 1, // It stays until its image leaves
            };
            _pages.Add(page);
            image.Pages.Add(page);
        }
        page.Window!.Need(draw.Area, isFirst: page.LastFrame != _frame);
        page.LastFrame = _frame;
        return page;
    }

    /// <summary>Gets the small copy of a large image.</summary>
    /// <param name="image">The image.</param>
    /// <returns>Its index, until the next frame begins.</returns>
    public int GetSmallCopy(LargeImage image)
    {
        var key = image.Key | SmallCopyKey;
        if (!_indices.TryGetValue(key, out var index))
        {
            var area = new Rect32(Point32.Zero, image.Size);
            var size = ImageReducer.GetPixels(area, image.SmallLevel).Size;
            var levels = ImageLevels.GetCount(size, isShared: false);
            var page = new ImagePage(_pageCount++, size, levels, image.IsFloat, isShared: false)
            {
                Window = new(image, image.SmallLevel, area, isSmallCopy: true),
                AppliedKind = image.AppliedKind,
            };
            _pages.Add(page);
            image.Pages.Add(page);
            index = AddImage(new()
            {
                Source = image.Source, Id = key, Page = page, Size = size, Levels = levels, HasLevels = true, Colors = image.Colors, Area = (long)size.Width * size.Height,
            });
            _indices.Add(key, index);
        }
        Use(index, isLive: false); // Whoever writes the windows also writes the copy
        return index;
    }

    /// <summary>Gets a large image as a whole, for a draw that reads all of it. If it is larger than a texture, this is the small copy.</summary>
    /// <param name="image">The image.</param>
    /// <returns>Its index, until the next frame begins.</returns>
    public int GetWholeImage(LargeImage image)
    {
        if (IsLargerThanTexture(image.Size, image.IsGainMap))
        {
            return GetSmallCopy(image);
        }
        var source = GetSource(image);
        var isLive = source is WritableBitmap || image.IsApplied;
        var key = image.Key | WholeImageKey;
        if (!_indices.TryGetValue(key, out var index))
        {
            CachedImage entry;
            if (image.IsApplied)
            {
                var page = CreateAppliedPage(image.Size, image.AppliedKind);
                entry = new()
                {
                    Source = new(source),
                    Id = key,
                    Page = page,
                    Size = image.Size,
                    Levels = page.Levels,
                    HasLevels = true,
                    Colors = image.Colors,
                    Area = (long)image.Size.Width * image.Size.Height,
                    GainMapWeight = image.GainMapWeight,
                };
            }
            else
            {
                entry = Create(source, image.Size, image.IsFloat, isLive) with { Id = key, Colors = image.Colors };
            }
            index = AddImage(entry);
            _indices.Add(key, index);
            if (!isLive)
            {
                _newImages.Add(index);
            }
        }
        else if (image.IsApplied && this[index].GainMapWeight != image.GainMapWeight)
        {
            this[index].GainMapWeight = image.GainMapWeight;
            TouchGainMapSources(this[index].Page);
        }
        Use(index, isLive: false); // The windows and the whole image are updated together
        if (isLive)
        {
            image.WholeIndex = index;
        }
        return index;
    }

    /// <summary>Gets the place of a video, whatever frame it shows, and gives it one if it has none.</summary>
    /// <returns>Its index, until the next frame begins.</returns>
    public int GetVideo(VideoImage source)
    {
        var index = GetImage(source, source.IsFloat, isLive: true);
        this[index].Page!.BeginLevels(_firstFrame);
        return index;
    }

    /// <summary>Says that a draw of this frame reads the smaller levels of an image.</summary>
    /// <param name="index">The index of the image.</param>
    public void UseLevels(int index)
    {
        ref var image = ref this[index];
        if (!image.HasLevels && image.LastFrameWithoutLevels != _frame)
        {
            image.LastFrameWithoutLevels = _frame;
            _imagesWithoutLevels.Add(index);
            if (image.Page is { IsShared: false } page)
            {
                page.SetLevels(image.Levels);
            }
        }
    }

    /// <summary>Gets whether a draw of this frame needs smaller levels of an image that were not there when it began.</summary>
    public bool NeedsLevels(in CachedImage image) => image.LastFrameWithoutLevels == _frame;

    /// <summary>Says for which frame <see cref="IPictureImagePixels"/> is asked, until <see cref="ClearPictureOptions"/>.</summary>
    /// <param name="options">Its options.</param>
    /// <param name="slots">Its table.</param>
    /// <param name="headroom">The effective display headroom of the target, or null when unset.</param>
    public void SetPictureOptions(in RenderOptions options, FrameSlots? slots, double? headroom) => (_options, _slots, _pictureHeadroom) = (options, slots, headroom);

    /// <summary>Forgets the frame of <see cref="SetPictureOptions"/>.</summary>
    public void ClearPictureOptions()
    {
        FieldHelper.Clear(ref _options);
        _slots = null;
        FieldHelper.Clear(ref _pictureHeadroom);
    }

    /// <summary>Gets or sets why this frame can show a picture image that it has not looked for: see <see cref="PictureImagePlan.OmittedBy"/>.</summary>
    public RenderLimitKinds PicturesOmittedBy { get; set; }

    /// <summary>Gets a picture image that this frame has looked for, or -1. It has no pixels unless <see cref="PictureImageState.HasPixels"/> says so.</summary>
    /// <returns>Its index, until the next frame begins.</returns>
    public int FindPicture(PictureImage source) => _indices.TryGetValue(source.Id, out var index) && this[index].LastFrame >= _firstFrame ? index : -1;

    /// <summary>Gets an image that has a place. This is for tests.</summary>
    internal CachedImage Find(ImageSource source) => this[_indices[source.Id]];

    /// <summary>Gets a picture image with pixels.</summary>
    /// <returns>Its index, until the next frame begins.</returns>
    public int GetPicture(PictureImage source)
    {
        var index = _indices[source.Id];
        ref var image = ref this[index];
        if (image.LastFrame != _frame)
        {
            image.LastFrame = image.Page!.LastFrame = _frame;
            if (image.Page is { IsShared: false, IsDrawnByFrames: false })
            {
                _liveImages.Add(index); // Its textures take turns, so they need to know their readers
            }
        }
        return index;
    }

    /// <inheritdoc />
    public Size32 GetSize(PictureImage image) => Reduce(image.PixelSize, Math.Min(MaxPictureSize, _maxTextureSize));

    bool IPictureImagePixels.HasPixels(PictureImage image, PictureImageInfo info, long turn)
    {
        var (state, isLive, size) = (default(PictureImageState), image.Picture.HasLiveImages, GetSize(image));
        if (_indices.TryGetValue(image.Id, out var index))
        {
            ref var old = ref this[index];
            state = old.State!;
            state.Update(image, size, _options, _slots!, turn, canBeKept: !info.HasTexture, _pictureHeadroom);
            var isInPlace = old.Page is { } page && page.IsDrawnByFrames == info.HasTexture && (state.HasPixels || !page.IsShared || !old.IsDrawn);
            if (isInPlace)
            {
                old.LastFrame = old.Page!.LastFrame = _frame;
                return state.HasPixels;
            }

            // A place in a shared page is written once. An image that is drawn again gets a page of its own, whose textures take turns.
            isLive |= old.IsDrawn;
            if (old.Page is { IsShared: false } own)
            {
                Leave(own);
            }
            else
            {
                Remove(index);
            }
        }
        else
        {
            state = new(drawsFallbacks: false);
            state.Update(image, size, _options, _slots!, turn, canBeKept: !info.HasTexture, _pictureHeadroom);
        }
        var next = Create(image, size, isFloat: true, isLive, info.HasTexture);
        next.State = state;
        next.LastFrame = next.Page!.LastFrame = _frame;
        _indices.Add(image.Id, AddImage(next));
        return false;
    }

    void IPictureImagePixels.LeaveOut(PictureImage image, RenderLimitKinds reason) => this[_indices[image.Id]].State!.LeaveOut(reason);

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
            index = AddImage(new() { Source = new(source), Id = source.Id, Page = page, Size = source.Size, Levels = source.Levels, HasLevels = true, Colors = source.Colors, Area = (long)source.Size.Width * source.Size.Height });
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

    /// <summary>Lets pages leave until there are not too many bytes. The ones of this frame stay; while more parts follow, the ones of the previous frame stay too.</summary>
    public void EndFrame(bool isLastPart = true)
    {
        if (_newImages.Count > 1)
        {
            _newImages.AsSpan().Sort(_comparison);
        }
        if (_imagesWithoutLevels.Count > 1)
        {
            _imagesWithoutLevels.AsSpan().Sort(_comparison);
        }
        var keepSince = isLastPart ? _firstFrame : _previousFrame;
        if (isLastPart)
        {
            foreach (var page in _pages)
            {
                if (page.GainMapSources is { } sources && _topFrame - sources.LastWeightChangeFrame >= SweepInterval)
                {
                    DropGainMapSources(page);
                }
            }
        }
        if (_retainedBytes.HasValue)
        {
            return; // A combined budget applies once, after all uploads and draws.
        }
        for (var bytes = ReleaseOldCopies(keepSince); bytes > _maxBytes;)
        {
            // Drop steady gain map sources before evicting any page, except those whose weight changed in this frame or the one before.
            ImagePage? oldestSourcePage = null;
            foreach (var page in _pages)
            {
                if (page.GainMapSources is { } sources && _topFrame - sources.LastWeightChangeFrame > 1
                    && (oldestSourcePage is null || sources.LastWeightChangeFrame < oldestSourcePage.GainMapSources!.LastWeightChangeFrame))
                {
                    oldestSourcePage = page;
                }
            }
            if (oldestSourcePage is not null)
            {
                bytes -= oldestSourcePage.GainMapSources!.Bytes;
                DropGainMapSources(oldestSourcePage);
                continue;
            }

            ImagePage? oldest = null;
            foreach (var page in _pages)
            {
                if (page.LastUse < keepSince && page.Bytes > 0 && (oldest is null || page.LastUse < oldest.LastUse
                    || page.LastUse == oldest.LastUse && oldest.Window is { IsSmallCopy: true } && page.Window is { IsSmallCopy: false }))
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

    /// <summary>After the last draw is recorded, even its own pages can leave. Recordings keep the textures they read.</summary>
    public void TrimToBudget()
    {
        var left = _retainedBytes.GetValueOrDefault();
        if (left == 0)
        {
            Clear();
            return;
        }
        if (ReleaseOldCopies(_frame + 1) <= left)
        {
            return;
        }

        // A small budget can evict thousands of pages at once. Give the images of this frame first choice.
        ChoosePages(current: true);
        ChoosePages(current: false);
        for (var i = 0; i < _images.Count; i++)
        {
            if (this[i].Page is { IsLeaving: true })
            {
                Remove(i);
            }
        }
        var kept = 0;
        for (var i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            if (page.IsLeaving)
            {
                page.IsLeaving = false;
                Retire(page);
            }
            else
            {
                _pages[kept++] = page;
            }
        }
        _pages.RemoveRange(kept, _pages.Count - kept);

        void ChoosePages(bool current)
        {
            for (var i = _pages.Count - 1; i >= 0; i--) // The newest first
            {
                var page = _pages[i];
                if ((page.LastUse >= _firstFrame) != current)
                {
                    continue;
                }
                if (page.Bytes > left && page.GainMapSources is not null)
                {
                    DropGainMapSources(page);
                }
                page.IsLeaving = page.Bytes > left;
                if (!page.IsLeaving)
                {
                    left -= page.Bytes;
                }
            }
        }
    }

    /// <summary>Says that the new images have their pixels and views.</summary>
    public void OnUploaded() => _newImages.Clear();

    /// <summary>Says that the images have the smaller levels that they need, or that there was no memory.</summary>
    public void OnLevelsAdded() => _imagesWithoutLevels.Clear();

    /// <summary>Says that there is no memory for a page. Its images have none until the next frame, which tries again.</summary>
    public void Fail(ImagePage page)
    {
        if (page.Window is { IsSmallCopy: false, IsCrop: false } window)
        {
            // A smaller copy needs less.
            window.Image.Fail(window.Level);
            FailedWindows++;
            RemovePage(page);
            return;
        }
        for (var i = 0; i < _images.Count; i++)
        {
            if (this[i].Page != page)
            {
                continue;
            }
            RemoveVersion(i);
            this[i].Page = null;
            if (this[i].State is { } state)
            {
                state.LeaveOut(RenderLimitKinds.Memory);
            }
            else
            {
                _failedImages.Add(i);
            }
        }
        RemovePage(page);
        if (page.Window is { Image: { } large } && _indices.TryGetValue(large.Key, out var index) && this[index].Page is not null)
        {
            // There is nothing smaller, so nothing of the image is drawn.
            RemoveVersion(index);
            this[index].Page = null;
            _failedImages.Add(index);
        }
    }

    /// <summary>Says that there is no memory for the smaller levels of a page with one image. The next frame that needs them tries again.</summary>
    public void FailLevels(ImagePage page)
    {
        page.SetLevels(page.Texture!.Levels);
        HasFailedLevels = true;
    }

    // Release versions that nobody reads and count the bytes that are left in the same pass.
    private long ReleaseOldCopies(long keepSince)
    {
        var bytes = 0L;
        foreach (var page in _pages)
        {
            // A zoom keeps the small copy, but old recordings need its other versions only until they finish.
            if (page.Window is not null && page.LastFrame < keepSince && page.Textures.Count > 1)
            {
                page.DisposeFreeTextures(page.Texture, keep: 1);
            }
            bytes += page.Bytes;
        }
        return bytes;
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
        Retire(page);
    }

    private void Retire(ImagePage page)
    {
        _oldPages.Add(page);
        page.Window?.Image.Pages.Remove(page);
    }

    private void DropGainMapSources(ImagePage page)
    {
        if (page.GainMapSources is { } sources)
        {
            _oldSources.Add(sources);
            page.GainMapSources = null;
        }
    }

    /// <summary>
    /// Forgets everything. This is needed after a frame that ended with an exception, because nobody knows which images have their pixels.
    /// </summary>
    public void Clear()
    {
        RemovedCount += Count;
        _oldPages.AddRange(_pages);
        _pages.Clear();
        _indices.Clear();
        _images.Clear();
        _freeIndices.Clear();
        _freePages.Clear();
        _newImages.Clear();
        _liveImages.Clear();
        _imagesWithoutLevels.Clear();
        _failedImages.Clear();
        _largeImages.Clear();
        ClearGainMaps();
        HasFailedLevels = false;
    }

    /// <summary>Gets whether no texture can have a size.</summary>
    public bool IsLargerThanTexture(Size32 size, bool isGainMap = false)
        => Math.Max(size.Width, size.Height) > (isGainMap ? MaxGainMapTextureSize : _maxTextureSize);

    // The picture that is drawn keeps it alive.
    private static ImageSource GetSource(LargeImage image)
        => image.Source.TryGetTarget(out var source) ? source : throw new InvalidOperationException("An image of the frame is not there any more.");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Use(int index, bool isLive)
    {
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
    }

    // Finds a page. The size can be less than the one of a picture image, which then says itself that it is reduced.
    private CachedImage Create(ImageSource source, Size32 size, bool isFloat, bool isLive, bool isDrawnByFrames = false)
    {
        var image = new CachedImage { Id = source.Id, Colors = source.Colors };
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
            // An image that has left its shared page looks as before.
            image.Levels = ImageLevels.GetCount(size, isShared: source is PictureImage { Picture.HasLiveImages: false } && ImageLevels.IsShared(size, isLive: false));
            image.Area = (long)size.Width * size.Height;
            image.HasLevels = source is VideoImage; // It has room for all, and makes the ones that a frame reads: ImagePage.NeededLevels
            var photo = isLive ? null : source as Bitmap;
            if (photo is not null && _freePages.Count > 0)
            {
                image.Page = _freePages[_freePages.Count - 1];
                _freePages.RemoveAt(_freePages.Count - 1);
                image.Page.Reset(_pageCount++, photo, isFloat);
            }
            else
            {
                image.Page = new(_pageCount++, size, image.HasLevels ? image.Levels : 1, isFloat, isShared: false)
                {
                    IsDrawnByFrames = isDrawnByFrames,
                    IsVideo = source is VideoImage,
                    Photo = photo is null ? null : new(photo),
                };
            }
            if (photo is not null)
            {
                image.Page.PhotoFormat = (photo.Format, photo.Alpha);
            }
            _pages.Add(image.Page);
        }
        image.Source = image.Page.Photo ?? new(source);
        image.Size = size;
        return image;
    }

    private static Size32 Reduce(Size32 size, int maxLength)
    {
        while (Math.Max(size.Width, size.Height) > maxLength)
        {
            size = ImageLevels.GetNextSize(size);
        }
        return size;
    }

    // A call of its own: with this struct on its stack, GetImage would clear it for each image that is there already.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int AddImage(ImageSource source, bool isFloat, bool isLive)
    {
        if (source is Bitmap or WritableBitmap && ImageLevels.GetSmallLevel(source.Size, isFloat, isLive, _maxTextureSize, _maxBytes) is > 0 and var smallLevel)
        {
            return AddImage(new() { Source = new(source), Id = source.Id, Page = _pageOfLargeImages, Size = source.Size, Large = new(source, source.Colors, isFloat, smallLevel) });
        }

        var index = AddImage(Create(source, source.Size, isFloat, isLive));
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
        if (image.Source is null)
        {
            return;
        }
        RemovedCount++;
        if (image.Page is not null)
        {
            image.Page.LiveArea -= image.Area;
        }
        if (image.Large is { } large)
        {
            for (var i = large.Pages.Count - 1; i >= 0; i--)
            {
                var page = large.Pages[i];
                if (page.Window!.IsSmallCopy)
                {
                    Leave(page); // Also remove its own entry. It cannot stay with a link to the old image.
                }
                else
                {
                    RemovePage(page);
                }
            }
            if (_indices.TryGetValue(large.Key | WholeImageKey, out var wholeIndex))
            {
                if (this[wholeIndex].Page is { } wholePage)
                {
                    Leave(wholePage);
                }
                else
                {
                    Remove(wholeIndex);
                }
            }
        }
        RemoveVersion(index);
        _indices.Remove(image.Id);
        image = default;
        _freeIndices.Add(index);
    }

    // The images that nobody has any more, and the shared pages that are mostly empty because of it.
    private void RemoveLostImages()
    {
        for (var i = 0; i < _images.Count; i++)
        {
            if (this[i].Source is { } source && !source.TryGetTarget(out _))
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
