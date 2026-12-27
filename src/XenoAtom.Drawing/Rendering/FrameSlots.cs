// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>What a slot shows in a frame.</summary>
internal readonly struct SlotContent
{
    /// <summary>The largest number of numbers that <see cref="TryCreateCommand"/> gives.</summary>
    public const int MaxNumbers = 13;

    /// <summary>What the slot itself has.</summary>
    public SlotState State { get; init; }

    /// <summary>The image to draw, which is never a slot, or null if there is nothing to draw.</summary>
    public ImageSource? Image { get; init; }

    /// <summary>The pixels of <see cref="Image"/> that can be shown. It is not empty if there is an image.</summary>
    public Rect32 ValidArea { get; init; }

    /// <summary>Whether there is no image because a slot contains itself.</summary>
    public bool IsCyclic { get; init; }

    /// <summary>Whether all pixels of <see cref="Image"/> can be shown.</summary>
    public bool IsWhole => Image is not null && ValidArea.Size == Image.Size;

    /// <summary>Turns a command that draws the slot as a whole into one that draws the valid pixels of <see cref="Image"/>.</summary>
    /// <param name="content">The picture of the command.</param>
    /// <param name="command">The command. It has <see cref="PictureCommandKind.Image"/>.</param>
    /// <param name="slot">The size of the slot.</param>
    /// <param name="drawable">The image or its fallback, or null for an empty slot.</param>
    /// <param name="numbers">Gets the numbers of the new command, up to <see cref="MaxNumbers"/>.</param>
    /// <param name="result">The new command. The image is the first object of its picture, and it has no transform and no clip.</param>
    /// <returns>Whether there is something to draw.</returns>
    public bool TryCreateCommand(in PictureContent content, in PictureCommand command, Size32 slot, [NotNullWhen(true)] ImageSource? drawable, Span<double> numbers, out PictureCommand result)
    {
        result = new(PictureCommandKind.Image, command.Filter, command.HasTint, command.ReadsBesideSource, shape: 0, transform: 0, clip: 0, image: 0, command.Opacity, command.HasMaxHeadroom);
        if (Image is null || drawable is null)
        {
            return false;
        }
        content.GetNumbersOfImage(command).CopyTo(numbers);
        var (source, destination) = content.GetImageRects(command.Shape);
        var size = Image.Size;
        return TryCut(source.Left, source.Right, destination.Left, destination.Right, ValidArea.Left, ValidArea.Right, slot.Width, size.Width, drawable.Size.Width, numbers)
            && TryCut(source.Top, source.Bottom, destination.Top, destination.Bottom, ValidArea.Top, ValidArea.Bottom, slot.Height, size.Height, drawable.Size.Height, numbers[1..]);

        // The border of an image goes on outside of it, so only an edge of the valid pixels within the image cuts something. What is not cut stays exact.
        static bool TryCut(double start, double end, double newStart, double newEnd, int validStart, int validEnd, int from, int to, int drawn, Span<double> numbers)
        {
            var scale = (newEnd - newStart) / (end - start);
            // Go straight from the slot to the fallback. Rounding twice can admit a pixel beside the source.
            var (first, last) = ImagePlace.ScaleEdges(start, end, from, drawn);
            var (first2, last2) = (newStart, newEnd);
            var (left, right) = ((double)validStart * drawn / to, (double)validEnd * drawn / to);
            if (validStart > 0 && first < left)
            {
                first = left;
                first2 = newStart + ((double)validStart * from / to - start) * scale;
            }
            if (validEnd < to && last > right)
            {
                last = right;
                last2 = newStart + ((double)validEnd * from / to - start) * scale;
            }
            (numbers[0], numbers[2], numbers[4], numbers[6]) = (first2, last2, first, last);
            return first < last && first2 < last2;
        }
    }
}

/// <summary>What the slots and the picture images of a frame show. Each slot is read once, so that a frame never shows two contents of it.</summary>
/// <remarks>One thread at a time can use it. It keeps the contents until <see cref="Clear"/>, which says so to each of them.</remarks>
internal sealed class FrameSlots
{
    private UnsafeDictionary<long, SlotContent> _contents = new();
    private UnsafeList<(long Id, SlotState State)> _path = new();
    private UnsafeDictionary<long, long> _revisions = new();
    public FrameCancellation? Cancellation { get; set; }
    private PictureImageGraph? _pictures; // Most programs have no picture image

    /// <summary>Gets the image that a command draws, also in a pattern, or null if it draws none.</summary>
    /// <param name="content">The picture of the command.</param>
    /// <param name="command">The command. It has a source.</param>
    public static ImageSource? GetImage(in PictureContent content, in PictureCommand command)
        => command.IsImage ? content.GetImage(command) : (content.GetSource(command) as ImagePattern)?.Image;

    /// <summary>Gets the number of slots that were read.</summary>
    public int Count => _contents.Count;

    /// <summary>Forgets all slots. The memory stays for the next frame.</summary>
    public void Clear()
    {
        if (_contents.Count > 0)
        {
            foreach (var (_, shown) in _contents)
            {
                shown.State.Content?.EndRead();
            }
            _contents.Clear();
        }
        _revisions.Clear();
        _pictures?.Clear();
    }

    /// <summary>
    /// Gets the revision of the pixels of an image that a comparison may remember. This is the lowest one that the frame has seen, because another thread can
    /// change the image while several comparisons look at it. One of them can then keep what the next one finds changed, and draws. If this one remembered
    /// the new revision, nobody would see that it shows old pixels.
    /// </summary>
    /// <param name="image">The image, which is not a slot.</param>
    /// <param name="revision">What <see cref="ImageSource.GetChangesSince"/> has just given.</param>
    public long GetFirstRevision(ImageSource image, long revision)
    {
        ref var first = ref _revisions.GetValueRefOrAddDefault(image.Id, out var exists);
        first = exists ? Math.Min(first, revision) : revision;
        return first;
    }

    /// <summary>Gets what a command draws of an image, which is never a slot, or null if it draws nothing.</summary>
    /// <param name="image">The image. It can be a slot.</param>
    /// <param name="needsAllPixels">Whether the command draws nothing as long as a slot only shows a part of its content, as in a pattern.</param>
    public ImageSource? GetDrawn(ImageSource image, bool needsAllPixels)
        => !image.IsSlot ? image : Get(image) is var shown && (shown.IsWhole || !needsAllPixels) ? shown.Image : null;

    /// <summary>Gets what is known of a picture image.</summary>
    public PictureImageInfo GetInfo(PictureImage image) => (_pictures ??= new(this)).Get(image);

    /// <summary>Gets what a slot shows. It is read at the first call, together with the slots in it.</summary>
    /// <param name="slot">The slot: an image with <see cref="ImageSource.IsSlot"/>.</param>
    public SlotContent Get(ImageSource slot)
    {
        if (_contents.TryGetValue(slot.Id, out var result))
        {
            return result;
        }

        // Each slot has one content, so this is a chain without branches, of any length. Its slots are marked while its end is not known. Whoever comes to
        // a mark has found a cycle, and none of the slots that lead to it has an image.
        try
        {
            for (ImageSource? content = slot; ;)
            {
                if (content is not { IsSlot: true } next)
                {
                    result = new() { Image = content, ValidArea = content is null ? Rect32.Empty : new(Point32.Zero, content.Size) };
                    break;
                }
                if (_contents.TryGetValue(next.Id, out result))
                {
                    break;
                }
                if ((_path.Count & (FrameCancellation.Interval - 1)) == 0)
                {
                    Cancellation?.Check();
                }
                _path.Add((next.Id, default)); // Both lists have a place before the slot is read, so nobody can lose what it gives
                _contents.Add(next.Id, new() { IsCyclic = true });
                var state = next.ReadSlot();
                _path.UnsafeGetRefAt(_path.Count - 1).State = state;
                content = state.Content;
            }
            while (_path.Count > 0)
            {
                if ((_path.Count & (FrameCancellation.Interval - 1)) == 0)
                {
                    Cancellation?.Check();
                }
                var (id, state) = _path.RemoveLast();
                result = Combine(state, result);
                _contents[id] = result;
            }
            return result;
        }
        catch
        {
            // A slot that cannot be read ends the frame. The ones before it are free again, and the next call reads them anew.
            while (_path.Count > 0)
            {
                var (id, state) = _path.RemoveLast();
                _contents.Remove(id);
                state.Content?.EndRead();
            }
            throw;
        }
    }

    // What a slot shows of its content, which can be a slot itself.
    private static SlotContent Combine(in SlotState state, in SlotContent content)
    {
        var area = Rect32.Empty;
        if (content.Image is { } image)
        {
            var size = state.Content!.Size;
            area = Rect32.Intersect(content.ValidArea, new(Ceiling(state.ValidArea.Left, size.Width, image.Size.Width), Ceiling(state.ValidArea.Top, size.Height, image.Size.Height),
                Floor(state.ValidArea.Right, size.Width, image.Size.Width), Floor(state.ValidArea.Bottom, size.Height, image.Size.Height)));
        }
        return new() { State = state, Image = area.IsEmpty ? null : content.Image, ValidArea = area, IsCyclic = content.IsCyclic };

        // Only pixels that are completely in the area
        static int Floor(int value, int from, int to) => (int)((long)value * to / from);

        static int Ceiling(int value, int from, int to) => (int)(((long)value * to + from - 1) / from);
    }
}
