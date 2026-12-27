// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>An image with its smaller levels, for renderers without a GPU. A level is made when a frame needs it for the first time.</summary>
/// <remarks>
/// It has the same levels as the texture of the renderer for the GPU. Many threads can use it at once, except <see cref="Restart"/>.
/// </remarks>
internal sealed class ImagePyramid
{
    // The pairs of GpuImage have 16 bits for each number.
    internal const int MaxSide = ushort.MaxValue;

    private readonly Lock _lock = new();
    private readonly ImagePixels[] _levels;
    private readonly int _smallLevel;

    // A zoom can ask for the levels in any order. Publish a bit only after all the pixels are there.
    private volatile uint _ready = 1;

    /// <summary>Creates a pyramid that only has the image itself.</summary>
    /// <param name="pixels">The image.</param>
    /// <param name="isLive">Whether its pixels can change.</param>
    /// <param name="isBitmap">Whether this is a bitmap. A picture has the usual levels of a texture.</param>
    public ImagePyramid(ImagePixels pixels, bool isLive, bool isBitmap = true)
    {
        var size = pixels.Size;
        _smallLevel = isBitmap ? ImageLevels.GetSmallLevel(size, pixels.Format.NeedsFloat, isLive) : 0;
        var area = new Rect32(Point32.Zero, size);
        Size = size;
        while (Math.Max(Size.Width, Size.Height) > MaxSide)
        {
            Reduction++;
            Size = ImageReducer.GetPixels(area, Reduction).Size;
        }
        LevelCount = PartialLevels + ImageLevels.GetCount(ImageReducer.GetPixels(area, _smallLevel).Size, ImageLevels.IsShared(size, isLive));
        _levels = new ImagePixels[Reduction + LevelCount];
        _levels[0] = pixels;
    }

    /// <summary>Gets how many levels are too large for a paint.</summary>
    public int Reduction { get; }

    /// <summary>Gets how many levels after the first have squares of the original bitmap.</summary>
    public int PartialLevels => _smallLevel - Reduction;

    /// <summary>Gets the size of the largest level that can be drawn.</summary>
    public Size32 Size { get; }

    /// <summary>Gets the size of the image. It is larger than <see cref="Size"/> if a paint has no numbers for so many pixels.</summary>
    public Size32 ImageSize => _levels[0].Size;

    /// <summary>Gets the number of levels that can be drawn.</summary>
    public int LevelCount { get; }

    /// <summary>Gets a level that is there.</summary>
    /// <param name="level">The level, from 0 for the one with <see cref="Size"/>.</param>
    public ref readonly ImagePixels GetLevel(int level) => ref _levels[Reduction + level];

    /// <summary>Makes the levels that a paint reads. A preview skips the large levels before them.</summary>
    public void Prepare(int level, bool withNext, ImageReducer reducer)
    {
        level += Reduction;
        var needed = (withNext ? 3u : 1u) << level;
        if ((_ready & needed) == needed)
        {
            return;
        }
        lock (_lock)
        {
            var last = level + (withNext ? 1 : 0);
            // Levels past the small copy are ordinary halves of it.
            var end = Math.Min(last, _smallLevel);
            for (var i = Math.Min(level, end); i <= end; i++)
            {
                if (!Ready(i))
                {
                    Reduce(reducer, i, i < end && !Ready(end));
                    break;
                }
            }
            for (var i = _smallLevel + 1; i <= last; i++)
            {
                if (!Ready(i))
                {
                    ref readonly var source = ref _levels[i - 1];
                    _levels[i] = ImageShrinker.Halve(source.Bytes, source.Size, source.Format, source.Alpha, _levels[i].Bytes);
                    _ready |= 1u << i;
                }
            }
        }

        bool Ready(int i) => (_ready & (1u << i)) != 0;
    }

    private void Reduce(ImageReducer reducer, int level, bool withNext)
    {
        var source = _levels[0];
        var area = new Rect32(Point32.Zero, source.Size);
        // A gray bitmap can fit in one array when its first RGBA copy cannot.
        var keepGray = source.Format == BitmapFormat.Gray8Srgb && ImageReducer.GetLength(source.Format, area, 1, 1) > Array.MaxLength;
        var first = GetPixels(level);
        var next = withNext ? GetPixels(level + 1) : default;
        reducer.Reduce(source.Bytes, source.Size, source.Format, source.Alpha, area, level, withNext ? 2 : 1, _smallLevel + 1, first, next: next, keepGray: keepGray);
        _ready |= (withNext ? 3u : 1u) << level;

        byte[] GetPixels(int i)
        {
            if (_levels[i].Bytes is null)
            {
                var size = ImageReducer.GetPixels(area, i).Size;
                var format = ImageReducer.GetFormat(source.Format, keepGray);
                var bytes = GC.AllocateUninitializedArray<byte>(checked(size.Width * size.Height * format.BytesPerPixel));
                _levels[i] = new(bytes, size, format,
                    source.Alpha == BitmapAlpha.Opaque ? source.Alpha : BitmapAlpha.PremultipliedLinear);
            }
            return _levels[i].Bytes;
        }
    }

    /// <summary>Forgets the smaller levels, because the image has changed. They keep their memory. No other thread may use them.</summary>
    public void Restart() => _ready = 1;
}
