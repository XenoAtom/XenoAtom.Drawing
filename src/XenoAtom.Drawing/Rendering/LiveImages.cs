// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Copies of the images whose pixels change, as they were when the frame began, and the pixels of picture images.</summary>
/// <remarks>
/// All are copied before the target is locked. So a frame has the same pixels of an image in all its parts, an image can be drawn into itself, and two threads
/// that draw two images into each other do not wait for each other. Only a picture image that is not drawn again can show older pixels: those from just before
/// the frame, if another thread writes the image while the frame begins. The next frame then draws it.
/// </remarks>
internal sealed class LiveImages : ILiveImageVisitor, IPictureImagePixels
{
    // A copy that was not used in so many frames leaves.
    private const int MaxAge = 16;

    // To draw a picture takes longer than to copy pixels.
    private const int MaxAgeOfPictures = 120;

    private UnsafeDictionary<long, LiveImage> _images = new();
    private readonly LiveImageFinder _finder = new();
    private UnsafeList<long> _oldImages = new();
    private readonly FrameSlots _ownSlots = new(); // If nobody else has read the slots
    private readonly PictureImagePlan _plan;
    private UnsafeDictionary<long, KeptPicture> _pictures = new();
    private readonly ImageVersions<KeptGainMap> _gainMaps = new();
    private UnsafeList<ImageVersion<KeptGainMap>> _oldGainMaps = new();
    public FrameCancellation? Cancellation
    {
        get => _finder.Cancellation;
        set => _finder.Cancellation = value;
    }

    private RenderOptions _options;
    private double? _headroom;
    private FrameClock _clock;

    public LiveImages() : this(new())
    {
    }

    /// <summary>Creates the images of a renderer.</summary>
    /// <param name="limiter">What cuts the pictures that have a limit.</param>
    public LiveImages(WorkLimiter limiter) => (_plan, Slots) = (new(limiter), _ownSlots);

    /// <summary>Gets the memory for the pixels of a picture image, which nobody has to clear. Only tests set it.</summary>
    internal Func<int, byte[]> Allocate { get; init; } = static length => GC.AllocateUninitializedArray<byte>(length);

    /// <summary>The limit for picture pixels alone. A combined image budget takes its place after the frame.</summary>
    internal long MaxBytesOfPictures { get; init; } = ImageLevels.DefaultMaxBytes;

    /// <summary>Gets how many bytes they have, without their smaller copies.</summary>
    public long BytesOfPictures { get; private set; }

    /// <summary>Gets the number of copies.</summary>
    public int Count => _images.Count;

    /// <summary>Gets the number of copies, picture images and images with their light changed for the display.</summary>
    public int EntryCount
    {
        get
        {
            var count = _images.Count + _pictures.Count;
            foreach (var _ in _gainMaps)
            {
                count++;
            }
            return count;
        }
    }

    /// <summary>Gets how many of them were thrown out since this was created.</summary>
    public long RemovedCount { get; private set; }

    /// <summary>Gets what the slots show in this frame.</summary>
    public FrameSlots Slots { get; private set; }

    /// <summary>Gets the picture images to draw before the frame, from the first one to the last one. Each needs <see cref="SetDrawn"/>.</summary>
    public ReadOnlySpan<PictureImageStep> Steps => _plan.Steps;

    /// <inheritdoc cref="PictureImagePlan.OmittedBy"/>
    public RenderLimitKinds OmittedBy => _plan.OmittedBy;

    /// <summary>
    /// Copies what has changed in the images of a picture, and finds its <see cref="Steps"/>. Also the images that nobody sees are copied, such as in too many
    /// layers. In a picture image, this is only done for one that has to be drawn.
    /// </summary>
    /// <param name="content">The picture.</param>
    /// <param name="view">The full target rectangle for plane page planning.</param>
    /// <param name="area">The pixels that the frame draws.</param>
    /// <param name="options">Its options.</param>
    /// <param name="extent">How much of its target the frame draws.</param>
    /// <param name="slots">What the slots show, as far as somebody has read them for this frame, or null.</param>
    /// <param name="headroom">The display headroom of the target, or null when unset.</param>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image.</exception>
    public void Update(in PictureContent content, Rect32 view, in PixelArea area, in RenderOptions options, FrameExtent extent = FrameExtent.Complete, FrameSlots? slots = null, double? headroom = null)
    {
        EndFrame(); // An exception can have left something
        Slots = slots ?? _ownSlots;
        Slots.Cancellation = Cancellation;
        _clock.Begin(extent);
        _headroom = headroom;
        if (content.HasLiveImages)
        {
            // This compares the images with the kept pixels, so it comes before the copies: what another thread draws in between is then only drawn again in
            // the next frame. The other way round, nobody would see that the pixels are old.
            _options = options;
            _plan.Find(content, options.Transform, view, area, Slots, this);
            foreach (ref readonly var step in _plan.Steps)
            {
                _finder.Find(step.Picture.Content, this);
            }
            _finder.Find(content, this);
        }
        Sweep(current: null, 0);
        if (BytesOfPictures > MaxBytesOfPictures)
        {
            RemoveOldPictures();
        }
    }

    /// <summary>Gets the pixels of a picture image.</summary>
    /// <param name="image">The image. The frame needs it.</param>
    public ImagePyramid Get(PictureImage image) => _pictures[image.Id].Levels;

    /// <summary>Gets what is known of the pixels of a picture image, or null if this frame does not need it.</summary>
    public PictureImageState? GetState(PictureImage image) => _pictures.TryGetValue(image.Id, out var picture) && picture.LastUse.Frame == _clock.Frame ? picture.State : null;

    /// <summary>Gets where to draw the pixels of a picture image. They are not cleared.</summary>
    public BitmapSpan GetTarget(PictureImage image)
    {
        var pixels = _pictures[image.Id].Pixels;
        return new(pixels.Size, pixels.Format, pixels.Alpha, pixels.Bytes, pixels.Stride);
    }

    /// <summary>Says that the pixels of a picture image are drawn.</summary>
    /// <param name="image">The image.</param>
    /// <param name="result">What is missing in them.</param>
    public void SetDrawn(PictureImage image, RenderResult result)
    {
        var picture = _pictures[image.Id];
        picture.Levels.Restart();
        picture.State.SetDrawn(result, isReduced: image.PixelSize != image.Size);
    }

    /// <summary>Forgets what the slots showed, so that nobody keeps the images alive.</summary>
    public void EndFrame()
    {
        Slots.Cancellation = null;
        _ownSlots.Clear();
        Slots = _ownSlots;
        _plan.Clear();
        _options = default;
        _headroom = null;
    }

    /// <summary>Gets the copy of an image that <see cref="Update(in PictureContent, Rect32, in PixelArea, in RenderOptions, FrameExtent, FrameSlots?, double?)"/> has found.</summary>
    public ImagePyramid Get(WritableBitmap image) => _images[image.Id].Levels;

    /// <summary>Gets a per-level applied pyramid for a <see cref="GainMapImage"/> at <paramref name="weight"/>, reusing buffers when headroom moves.</summary>
    public ImagePyramid Get(GainMapImage image, double weight)
        => GetApplied(image, weight);

    /// <summary>Gets a per-level highlight roll-off pyramid for an HDR <see cref="Bitmap"/> at <paramref name="headroom"/>, reusing buffers when headroom moves.</summary>
    public ImagePyramid GetRollOff(Bitmap image, double headroom)
        => GetApplied(image, headroom);

    private ImagePyramid GetApplied(ImageSource source, double number)
    {
        var version = _gainMaps.Find(source.Id, number);
        if (version is null && _gainMaps.FindOldest(source.Id) is { } oldest && oldest.Value.LastUse.Frame != _clock.Frame)
        {
            // This frame has not used it, so a headroom that moves allocates nothing.
            version = oldest;
            version.Value.Levels.SetGainMapWeight(number);
        }
        if (version is null)
        {
            var levels = source is GainMapImage gainMap ? new ImagePyramid(gainMap, number) : new ImagePyramid((Bitmap)source, number);
            version = _gainMaps.Add(source.Id, number, new(levels));
        }
        else
        {
            _gainMaps.Use(version, number);
        }
        version.Value.LastUse = _clock.Use(version.Value.LastUse);
        return version.Value.Levels;
    }

    void ILiveImageVisitor.Visit(ImageSource image, bool needsAllPixels)
    {
        Update(Slots.GetDrawn(image, needsAllPixels));
    }

    Size32 IPictureImagePixels.GetSize(PictureImage image) => image.PixelSize;

    bool IPictureImagePixels.HasPixels(PictureImage image, PictureImageInfo info, long turn)
    {
        var picture = GetPicture(image);
        picture.State.Update(image, image.PixelSize, _options, Slots, turn, canBeKept: true, _headroom); // Of a texture, only its fallback can be drawn here
        return picture.State.HasPixels;
    }

    void IPictureImagePixels.LeaveOut(PictureImage image, RenderLimitKinds reason) => GetPicture(image).State.LeaveOut(reason);

    private KeptPicture GetPicture(PictureImage image)
    {
        if (!_pictures.TryGetValue(image.Id, out var picture))
        {
            picture = new(image, Allocate); // Without memory for it, the table stays as it is
            _pictures.Add(image.Id, picture);
            BytesOfPictures += picture.Pixels.Bytes.Length;
        }
        picture.LastUse = _clock.Use(picture.LastUse);
        return picture;
    }

    private void Update(ImageSource? image)
    {
        if (image is SurfacePixels pixels)
        {
            image = pixels.Image;
        }
        if (image is WritableBitmap bitmap)
        {
            Update(bitmap);
        }
        else if (image is { IsLive: true, FallbackBitmap: null } and not PictureImage and not GainMapImage and not Bitmap)
        {
            throw new NotSupportedException($"A renderer without a GPU cannot read a {image.GetType().Name}, and this one has no Fallback.");
        }
    }

    private void Update(WritableBitmap bitmap)
    {
        if (!_images.TryGetValue(bitmap.Id, out var image))
        {
            _images.Add(bitmap.Id, new(bitmap, Cancellation) { LastUse = _clock.Use(default) });
        }
        else if (image.LastUse.Frame != _clock.Frame)
        {
            image.Update(bitmap, Cancellation);
            image.LastUse = _clock.Use(image.LastUse);
        }
    }

    /// <summary>Gets the total bytes in the image levels owned by this renderer.</summary>
    internal long Bytes
    {
        get
        {
            var bytes = 0L;
            foreach (var (_, image) in _images)
            {
                bytes += image.Levels.Bytes;
            }
            foreach (var (_, picture) in _pictures)
            {
                bytes += picture.Levels.Bytes;
            }
            foreach (var version in _gainMaps)
            {
                bytes += version.Value.Levels.Bytes;
            }
            return bytes;
        }
    }

    /// <summary>Keeps this frame's copies first, starting with the pictures that cost a draw.</summary>
    public void TrimTo(long bytes)
    {
        var left = Sweep(current: true, bytes);
        Sweep(current: false, left);
    }

    // Before drawing, discard old entries. After drawing, apply an explicit budget to all owned levels together.
    private long Sweep(bool? current, long bytes)
    {
        foreach (var (id, picture) in _pictures)
        {
            if (Remove(picture.LastUse, picture.Levels, MaxAgeOfPictures))
            {
                _oldImages.Add(id);
            }
        }
        foreach (var id in _oldImages.AsSpan())
        {
            RemovePicture(id);
        }
        _oldImages.Clear();
        foreach (var (id, image) in _images)
        {
            if (Remove(image.LastUse, image.Levels, MaxAge))
            {
                _oldImages.Add(id);
            }
        }
        foreach (var id in _oldImages.AsSpan())
        {
            _images.Remove(id);
        }
        RemovedCount += _oldImages.Count;
        _oldImages.Clear();
        foreach (var version in _gainMaps)
        {
            if (Remove(version.Value.LastUse, version.Value.Levels, MaxAge))
            {
                _oldGainMaps.Add(version);
            }
        }
        foreach (var version in _oldGainMaps.AsSpan())
        {
            _gainMaps.Remove(version);
        }
        RemovedCount += _oldGainMaps.Count;
        _oldGainMaps.Clear();
        return bytes;

        bool Remove(FrameUse use, ImagePyramid levels, int age)
        {
            if (current is null)
            {
                return _clock.IsOld(use, age);
            }
            if ((use.Frame == _clock.Frame) != current.Value)
            {
                return false;
            }
            var size = levels.Bytes;
            if (size > bytes || size == 0) // Without a level, it saves no work
            {
                return true;
            }
            bytes -= size;
            return false;
        }
    }

    private void RemoveOldPictures()
    {
        // What this frame needs stays.
        while (BytesOfPictures > MaxBytesOfPictures)
        {
            Cancellation?.Check();
            var (oldest, age) = (0L, 0u);
            foreach (var (id, picture) in _pictures)
            {
                if (_clock.Frame - picture.LastUse.Frame > age)
                {
                    (oldest, age) = (id, _clock.Frame - picture.LastUse.Frame);
                }
            }
            if (age == 0)
            {
                return;
            }
            RemovePicture(oldest);
        }
    }

    private void RemovePicture(long id)
    {
        BytesOfPictures -= _pictures[id].Pixels.Bytes.Length;
        _pictures.Remove(id);
        RemovedCount++;
    }

    private sealed class KeptGainMap(ImagePyramid levels)
    {
        public ImagePyramid Levels { get; } = levels;

        public FrameUse LastUse { get; set; }
    }

    private sealed class KeptPicture
    {
        public KeptPicture(PictureImage image, Func<int, byte[]> allocate)
        {
            const BitmapFormat format = BitmapFormat.RgbaF16Linear;
            var size = image.PixelSize;
            Pixels = new(allocate(size.Width * size.Height * format.BytesPerPixel), size, format, BitmapAlpha.PremultipliedLinear);
            Levels = new(Pixels, image.Picture.HasLiveImages, isBitmap: false);
        }

        public ImagePixels Pixels { get; }

        public ImagePyramid Levels { get; }

        public PictureImageState State { get; } = new(drawsFallbacks: true);

        public FrameUse LastUse { get; set; }
    }

    private sealed class LiveImage
    {
        private readonly byte[] _pixels;
        private long _revision;

        public LiveImage(WritableBitmap bitmap, FrameCancellation? cancellation)
        {
            _pixels = GC.AllocateUninitializedArray<byte>(bitmap.Height * bitmap.Stride);
            using (var reader = bitmap.LockRead())
            {
                const int chunk = 1 << 20;
                for (var offset = 0; offset < _pixels.Length;)
                {
                    cancellation?.Check();
                    var length = Math.Min(chunk, _pixels.Length - offset);
                    reader.Pixels.Slice(offset, length).CopyTo(_pixels.AsSpan(offset));
                    offset += length;
                }
                _revision = reader.Revision;
            }
            Levels = new(new(_pixels, bitmap.Size, bitmap.Format, bitmap.Alpha, bitmap.IsEncodedFloat), isLive: true);
        }

        public ImagePyramid Levels { get; }

        public FrameUse LastUse { get; set; }

        public void Update(WritableBitmap bitmap, FrameCancellation? cancellation)
        {
            // As long as the pixels are the same, nobody waits for a thread that writes the next ones.
            if (bitmap.Revision == _revision)
            {
                return;
            }
            using (var reader = bitmap.LockRead())
            {
                var changes = reader.GetChangesSince(_revision);
                var size = bitmap.Format.BytesPerPixel;
                for (var y = changes.Top; y < changes.Bottom; y++)
                {
                    if ((y & 63) == 0)
                    {
                        cancellation?.Check();
                    }
                    reader.GetRow(y).Slice(changes.Left * size, changes.Width * size).CopyTo(_pixels.AsSpan(y * bitmap.Stride + changes.Left * size));
                }
                _revision = reader.Revision;
            }
            Levels.Restart();
        }
    }
}
