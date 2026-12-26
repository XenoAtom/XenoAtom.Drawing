// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Copies of the images whose pixels change, as they were when the frame began.</summary>
/// <remarks>
/// All are copied before the target is locked. So a frame has the same pixels in all its parts, an image can be drawn into itself, and two threads
/// that draw two images into each other do not wait for each other.
/// </remarks>
internal sealed class LiveImages : ILiveImageVisitor
{
    // A copy that was not used in so many frames leaves.
    private const int MaxAge = 16;

    private UnsafeDictionary<long, LiveImage> _images = new();
    private readonly LiveImageFinder _finder = new();
    private UnsafeList<long> _oldImages = new();
    private readonly FrameSlots _ownSlots = new(); // If nobody else has read the slots
    private FrameClock _clock;

    public LiveImages() => Slots = _ownSlots;

    /// <summary>Gets the number of copies.</summary>
    public int Count => _images.Count;

    /// <summary>Gets what the slots show in this frame.</summary>
    public FrameSlots Slots { get; private set; }

    /// <summary>Copies what has changed in the images of a picture. Also the ones that nobody sees are copied, such as in too many layers.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="extent">How much of its target the frame draws.</param>
    /// <param name="slots">What the slots show, as far as somebody has read them for this frame, or null.</param>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image.</exception>
    public void Update(in PictureContent content, FrameExtent extent = FrameExtent.Complete, FrameSlots? slots = null)
    {
        _ownSlots.Clear(); // An exception can have left something
        Slots = slots ?? _ownSlots;
        _clock.Begin(extent);
        _finder.Find(content, this);
        if (_images.Count > 0)
        {
            RemoveOldImages();
        }
    }

    /// <summary>Forgets what the slots showed, so that nobody keeps the images alive.</summary>
    public void EndFrame()
    {
        _ownSlots.Clear();
        Slots = _ownSlots;
    }

    /// <summary>Gets the copy of an image that <see cref="Update(in PictureContent, FrameExtent, FrameSlots?)"/> has found.</summary>
    public ImagePyramid Get(WritableBitmap image) => _images[image.Id].Levels;

    void ILiveImageVisitor.Visit(ImageSource image, bool needsAllPixels)
    {
        if (image is not ImageSlot slot)
        {
            Update(image);
        }
        else if (Slots.Get(slot) is var shown && (shown.IsWhole || !needsAllPixels))
        {
            Update(shown.Image);
        }
    }

    private void Update(ImageSource? image)
    {
        if (image is WritableBitmap bitmap)
        {
            Update(bitmap);
        }
        else if (image is { IsLive: true, FallbackBitmap: null })
        {
            throw new NotSupportedException($"A renderer without a GPU cannot read a {image.GetType().Name}, and this one has no Fallback.");
        }
    }

    private void Update(WritableBitmap bitmap)
    {
        if (!_images.TryGetValue(bitmap.Id, out var image))
        {
            _images.Add(bitmap.Id, new(bitmap) { LastUse = _clock.Use(default) });
        }
        else if (image.LastUse.Frame != _clock.Frame)
        {
            image.Update(bitmap);
            image.LastUse = _clock.Use(image.LastUse);
        }
    }

    private void RemoveOldImages()
    {
        foreach (var (id, image) in _images)
        {
            if (_clock.IsOld(image.LastUse, MaxAge))
            {
                _oldImages.Add(id);
            }
        }
        foreach (var id in _oldImages.AsSpan())
        {
            _images.Remove(id);
        }
        _oldImages.Clear();
    }

    private sealed class LiveImage
    {
        private readonly byte[] _pixels;
        private long _revision;

        public LiveImage(WritableBitmap bitmap)
        {
            _pixels = GC.AllocateUninitializedArray<byte>(bitmap.Height * bitmap.Stride);
            using (var reader = bitmap.LockRead())
            {
                reader.Pixels.CopyTo(_pixels);
                _revision = reader.Revision;
            }
            Levels = new(new(_pixels, bitmap.Size, bitmap.Format, bitmap.Alpha), isLive: true);
        }

        public ImagePyramid Levels { get; }

        public FrameUse LastUse { get; set; }

        public void Update(WritableBitmap bitmap)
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
                    reader.GetRow(y).Slice(changes.Left * size, changes.Width * size).CopyTo(_pixels.AsSpan(y * bitmap.Stride + changes.Left * size));
                }
                _revision = reader.Revision;
            }
            Levels.Restart();
        }
    }
}
