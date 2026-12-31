// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Copies or direct read locks of the images whose pixels change, as they were when the frame began, and the pixels of picture images.</summary>
/// <remarks>
/// By default, all <see cref="WritableBitmap"/>s are copied before the target is locked, so a frame has the same pixels of an image in all its parts,
/// an image can be drawn into itself, and two threads that draw two images into each other do not wait for each other.
/// When <see cref="ReadsDirectly"/> is set, referenced <see cref="WritableBitmap"/>s (other than the target itself, which is still copied) and the
/// <see cref="WritableBitmap"/> target are locked in ascending <see cref="ImageSource.Id"/> order for the duration of the frame, avoiding level-0 copies
/// without deadlocking.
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
    private UnsafeList<WritableBitmap> _directBitmaps = new();
    private int _lockedCount;
    private WritableBitmap? _lockedTarget;
    private Rect32 _lockedTargetChanges;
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

    /// <summary>Gets or sets whether <see cref="WritableBitmap"/>s are read directly under their read locks instead of copied.</summary>
    public bool ReadsDirectly { get; set; }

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

    /// <summary>Gets the number of tracked live images.</summary>
    public int Count => _images.Count;

    /// <summary>Gets the number of cached copies, reduced direct pyramids, picture images and images with their light changed for the display.</summary>
    public int EntryCount
    {
        get
        {
            var count = _pictures.Count;
            foreach (var (_, image) in _images)
            {
                if (image.HasCachedPixels)
                {
                    count++;
                }
            }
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

    /// <summary>Gets the target span if the target <see cref="WritableBitmap"/> was already locked in ascending <see cref="ImageSource.Id"/> order.</summary>
    public bool TryGetLockedTarget(out BitmapSpan target)
    {
        if (_lockedTarget is { } locked)
        {
            target = new(locked.Size, locked.Format, locked.Alpha, locked.LockedPixels, locked.Stride);
            return true;
        }
        target = default;
        return false;
    }

    /// <summary>Records the area of the locked target that is about to be modified, so <see cref="EndFrame"/> reports it even on cancellation.</summary>
    public void MarkTargetChanges(Rect32 changes) => _lockedTargetChanges = changes;

    /// <summary>
    /// Copies or locks the live images of a picture, and finds its <see cref="Steps"/>. Also the images that nobody sees are prepared, such as in too many
    /// layers. In a picture image, this is only done for one that has to be drawn.
    /// </summary>
    /// <param name="content">The picture.</param>
    /// <param name="view">The full target rectangle for plane page planning.</param>
    /// <param name="area">The pixels that the frame draws.</param>
    /// <param name="options">Its options.</param>
    /// <param name="extent">How much of its target the frame draws.</param>
    /// <param name="slots">What the slots show, as far as somebody has read them for this frame, or null.</param>
    /// <param name="headroom">The display headroom of the target, or null when unset.</param>
    /// <param name="target">The <see cref="WritableBitmap"/> target of this frame, or null when drawing into a <see cref="BitmapSpan"/>.</param>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image or the target.</exception>
    public void Update(in PictureContent content, Rect32 view, in PixelArea area, in RenderOptions options, FrameExtent extent = FrameExtent.Complete, FrameSlots? slots = null, double? headroom = null, WritableBitmap? target = null)
    {
        EndFrame(); // An exception can have left something
        Slots = slots ?? _ownSlots;
        Slots.Cancellation = Cancellation;
        _clock.Begin(extent);
        _headroom = headroom;
        if (content.HasLiveImages)
        {
            // This compares the images with the kept pixels, so it comes before the copies or locks: what another thread draws in between is then only drawn
            // again in the next frame. The other way round, nobody would see that the pixels are old.
            _options = options;
            _plan.Find(content, options.Transform, view, area, Slots, this);
            foreach (ref readonly var step in _plan.Steps)
            {
                _finder.Find(step.Picture.Content, this);
            }
            _finder.Find(content, this);
            if (_directBitmaps.Count > 0)
            {
                AcquireDirectBitmaps(target);
            }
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

    /// <summary>Unbinds borrowed pixels, releases all direct locks, and forgets what the slots showed so nobody keeps the images alive.</summary>
    public void EndFrame()
    {
        for (var i = 0; i < _lockedCount; i++)
        {
            if (_images.TryGetValue(_directBitmaps[i].Id, out var image) && image.IsDirect)
            {
                image.UnbindDirect();
            }
        }
        var lockedTarget = _lockedTarget;
        var lockedTargetChanges = _lockedTargetChanges;
        (_lockedTarget, _lockedTargetChanges) = (null, default);
        lockedTarget?.ExitDirectWrite(lockedTargetChanges);

        var lockedCount = _lockedCount;
        _lockedCount = 0;
        for (var i = lockedCount - 1; i >= 0; i--)
        {
            _directBitmaps[i].ExitDirectRead();
        }
        if (_directBitmaps.Count > 0)
        {
            _directBitmaps.AsSpan().Clear();
            _directBitmaps.Clear();
        }

        Slots.Cancellation = null;
        _ownSlots.Clear();
        Slots = _ownSlots;
        _plan.Clear();
        _options = default;
        _headroom = null;
    }

    /// <summary>Gets the pixels of an image that <see cref="Update(in PictureContent, Rect32, in PixelArea, in RenderOptions, FrameExtent, FrameSlots?, double?, WritableBitmap?)"/> has prepared.</summary>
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
            if (ReadsDirectly)
            {
                _directBitmaps.Add(bitmap);
            }
            else
            {
                UpdateCopied(bitmap);
            }
        }
        else if (image is { IsLive: true, FallbackBitmap: null } and not PictureImage and not GainMapImage and not Bitmap)
        {
            throw new NotSupportedException($"A renderer without a GPU cannot read a {image.GetType().Name}, and this one has no Fallback.");
        }
    }

    private void UpdateCopied(WritableBitmap bitmap)
    {
        if (!_images.TryGetValue(bitmap.Id, out var image))
        {
            _images.Add(bitmap.Id, new(bitmap, Cancellation) { LastUse = _clock.Use(default) });
        }
        else if (image.IsDirect)
        {
            var replacement = new LiveImage(bitmap, Cancellation) { LastUse = _clock.Use(image.LastUse) };
            if (image.HasCachedPixels)
            {
                RemovedCount++;
            }
            _images[bitmap.Id] = replacement;
        }
        else if (image.LastUse.Frame != _clock.Frame)
        {
            image.Update(bitmap, Cancellation);
            image.LastUse = _clock.Use(image.LastUse);
        }
    }

    private void AcquireDirectBitmaps(WritableBitmap? target)
    {
        // Sort by global Id and deduplicate so concurrent renderers acquire locks in one global order and never deadlock.
        if (_directBitmaps.Count > 1)
        {
            var order = new BitmapIdOrder();
            _directBitmaps.AsSpan().SortByRef(in order);
        }

        var count = 0;
        var copiesTarget = false;
        for (var i = 0; i < _directBitmaps.Count; i++)
        {
            var bitmap = _directBitmaps[i];
            if (target is not null && bitmap.Id == target.Id)
            {
                copiesTarget = true;
                continue;
            }
            if (count == 0 || _directBitmaps[count - 1].Id != bitmap.Id)
            {
                _directBitmaps[count++] = bitmap;
            }
        }
        if (count < _directBitmaps.Count)
        {
            _directBitmaps.AsSpan()[count..].Clear();
            _directBitmaps.UnsafeSetCount(count);
        }

        // A target bitmap that the picture also draws cannot be read directly while written, so fall back to copying it before locking anything else.
        if (copiesTarget)
        {
            UpdateCopied(target!);
        }

        if (count == 0)
        {
            return;
        }

        // Lock sources and (when present) the WritableBitmap target in strictly ascending Id order.
        for (var i = 0; i < count; i++)
        {
            var bitmap = _directBitmaps[i];
            if (target is not null && _lockedTarget is null && target.Id < bitmap.Id)
            {
                Cancellation?.Check();
                target.EnterDirectWrite();
                _lockedTarget = target;
            }

            Cancellation?.Check();
            var revision = bitmap.EnterDirectRead();
            _lockedCount = i + 1;

            if (!_images.TryGetValue(bitmap.Id, out var image))
            {
                image = LiveImage.CreateDirect(bitmap);
                _images.Add(bitmap.Id, image);
            }
            else if (!image.IsDirect)
            {
                var replacement = LiveImage.CreateDirect(bitmap);
                RemovedCount++;
                image = replacement;
                _images[bitmap.Id] = image;
            }
            image.BindDirect(bitmap, revision);
            image.LastUse = _clock.Use(image.LastUse);
        }

        if (target is not null && _lockedTarget is null)
        {
            Cancellation?.Check();
            target.EnterDirectWrite();
            _lockedTarget = target;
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
            if (current is null)
            {
                if (_clock.IsOld(image.LastUse, MaxAge))
                {
                    if (image.HasCachedPixels)
                    {
                        RemovedCount++;
                    }
                    _oldImages.Add(id);
                }
            }
            else if (image.IsDirect)
            {
                if ((image.LastUse.Frame == _clock.Frame) != current.Value)
                {
                    continue;
                }
                var size = image.Levels.Bytes;
                if (size == 0)
                {
                    continue; // Keep lightweight direct metadata so steady-state 1:1 frames allocate nothing even with a zero budget.
                }
                if (size > bytes)
                {
                    image.Levels.ReleaseReducedLevels();
                    RemovedCount++;
                }
                else
                {
                    bytes -= size;
                }
            }
            else if (Remove(image.LastUse, image.Levels, MaxAge))
            {
                RemovedCount++;
                _oldImages.Add(id);
            }
        }
        foreach (var id in _oldImages.AsSpan())
        {
            _images.Remove(id);
        }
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

    private readonly struct BitmapIdOrder : IComparerByRef<WritableBitmap>
    {
        public bool LessThan(in WritableBitmap left, in WritableBitmap right) => left.Id < right.Id;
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
        private readonly byte[]? _pixels;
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

        private LiveImage(ImagePyramid levels) => Levels = levels;

        public static LiveImage CreateDirect(WritableBitmap bitmap)
            => new(new ImagePyramid(new ImagePixels([], bitmap.Size, bitmap.Format, bitmap.Alpha, bitmap.IsEncodedFloat), isLive: true, ownsBase: false));

        public bool IsDirect => _pixels is null;

        public bool HasCachedPixels => _pixels is not null || Levels.Bytes > 0;

        public ImagePyramid Levels { get; }

        public FrameUse LastUse { get; set; }

        public void BindDirect(WritableBitmap bitmap, long revision)
        {
            Levels.BindBase(new(bitmap.LockedPixels, bitmap.Size, bitmap.Format, bitmap.Alpha, bitmap.IsEncodedFloat));
            if (_revision != revision)
            {
                _revision = revision;
                Levels.Restart();
            }
        }

        public void UnbindDirect() => Levels.UnbindBase();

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
