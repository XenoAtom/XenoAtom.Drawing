// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Copies of the images whose pixels change, as they were when the frame began.</summary>
/// <remarks>
/// All are copied before the target is locked. So a frame has the same pixels in all its parts, an image can be drawn into itself, and two threads
/// that draw two images into each other do not wait for each other.
/// </remarks>
internal sealed class LiveImages
{
    // A copy that was not used in so many frames leaves.
    private const int MaxAge = 16;

    private UnsafeDictionary<long, LiveImage> _images = new();
    private UnsafeHashSet<PictureKey> _pictures = new();
    private UnsafeList<Picture> _nextPictures = new();
    private UnsafeList<int> _nextLayers = new();
    private UnsafeList<long> _oldImages = new();
    private FrameClock _clock;

    /// <summary>Gets the number of copies.</summary>
    public int Count => _images.Count;

    /// <summary>Copies what has changed in the images of a picture. Also the ones that nobody sees are copied, such as in too many layers.</summary>
    /// <param name="content">The picture.</param>
    /// <param name="extent">How much of its target the frame draws.</param>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image.</exception>
    public void Update(in PictureContent content, FrameExtent extent = FrameExtent.Complete)
    {
        _clock.Begin(extent);
        if (content.HasLiveImages)
        {
            try
            {
                Visit(content);
                while (_nextPictures.Count > 0)
                {
                    Visit(_nextPictures.RemoveLast().Content);
                }
            }
            finally
            {
                _pictures.Clear();
                _nextPictures.Clear();
                _nextLayers.Clear();
            }
        }
        if (_images.Count > 0)
        {
            RemoveOldImages();
        }
    }

    /// <summary>Gets the copy of an image that <see cref="Update(in PictureContent, FrameExtent)"/> has found.</summary>
    public ImagePyramid Get(WritableBitmap image) => _images[image.Id].Levels;

    // A recorder can have any number of layers in each other, so the layers and the pictures wait in lists, and not on the stack.
    private void Visit(in PictureContent content)
    {
        Visit(content, content.Commands);
        while (_nextLayers.Count > 0)
        {
            Visit(content, content.GetContent(content.Layers!.Layers[_nextLayers.RemoveLast()]).Commands);
        }
    }

    private void Visit(in PictureContent content, ReadOnlySpan<PictureCommand> commands)
    {
        foreach (ref readonly var command in commands)
        {
            if (command.Kind == PictureCommandKind.Picture)
            {
                // A picture can draw another one very often, so each is visited once.
                var picture = (Picture)content.Objects[command.Shape];
                if (picture.HasLiveImages && _pictures.Add(new(picture)))
                {
                    _nextPictures.Add(picture);
                }
            }
            else if (command.Kind == PictureCommandKind.Layer)
            {
                _nextLayers.Add(command.Shape);
            }
            else if (command.HasSource && (command.IsImage ? content.GetImage(command) : (content.GetSource(command) as ImagePattern)?.Image) is { IsLive: true } image)
            {
                if (image is WritableBitmap bitmap)
                {
                    Update(bitmap);
                }
                else if (image.FallbackBitmap is null)
                {
                    throw new NotSupportedException($"A renderer without a GPU cannot read a {image.GetType().Name}, and this one has no Fallback.");
                }
            }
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

    private readonly struct PictureKey(Picture picture) : IEquatable<PictureKey>
    {
        private readonly Picture _picture = picture;

        public bool Equals(PictureKey other) => ReferenceEquals(_picture, other._picture);

        public override bool Equals(object? obj) => obj is PictureKey other && Equals(other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(_picture);
    }
}
