// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>A picture image to draw before the frame that shows it.</summary>
/// <param name="Image">The image.</param>
/// <param name="Picture">What to draw: its picture, or what a limit has left of it.</param>
/// <param name="HasTexture">Whether its pixels cannot be kept for another frame, see <see cref="PictureImageInfo"/>.</param>
/// <param name="Level">1 if nothing in it has to be drawn before, or one more than the highest level in it.</param>
/// <param name="Order">When it was found.</param>
internal readonly record struct PictureImageStep(PictureImage Image, Picture Picture, bool HasTexture, int Level, int Order);

/// <summary>The pixels of picture images that a renderer keeps.</summary>
internal interface IPictureImagePixels
{
    /// <summary>Gets the size with which the renderer draws an image. What is visible in it depends on its pixels.</summary>
    Size32 GetSize(PictureImage image);

    /// <summary>Says that the frame needs an image, once for each of them. Gets whether its pixels are there, and are still the right ones.</summary>
    /// <param name="image">The image.</param>
    /// <param name="info">What the frame knows of it.</param>
    /// <param name="turn">A number that the frames have in common which one thread draws in a row.</param>
    bool HasPixels(PictureImage image, PictureImageInfo info, long turn);

    /// <summary>Says that an image is not drawn, although the frame needs it.</summary>
    void LeaveOut(PictureImage image, RenderLimitKinds reason);
}

/// <summary>Finds the picture images that a frame shows and whose pixels are missing or old, and the order in which to draw them.</summary>
/// <remarks>
/// Only what can be visible counts. What is inside of an image is only needed if this one is drawn, and if its area shows it. The images of one level do not
/// need each other, so a renderer can draw them together. Those whose pixels can be kept come first, because nothing in them needs another one.
/// </remarks>
/// <param name="limiter">What cuts the pictures of the images that have a limit in them. Who draws the steps clears it after the frame.</param>
internal sealed class PictureImagePlan(WorkLimiter limiter) : ILiveImageVisitor, IVisibleImageVisitor
{
    private static readonly Comparison<PictureImageStep> s_comparison = static (left, right)
        => left.HasTexture != right.HasTexture ? left.HasTexture.CompareTo(right.HasTexture) : left.Level != right.Level ? left.Level.CompareTo(right.Level) : left.Order.CompareTo(right.Order);

    private static long s_lastTurn;

    private readonly WorkLimiter _limiter = limiter;
    private readonly LiveImageFinder _finder = new();
    private Thread? _thread; // Not its number, which a new thread can get when this one is gone
    private long _turn;

    // The level of each image that the frame needs, or 0 if there is nothing to draw.
    private UnsafeDictionary<long, int> _levels = new();
    private UnsafeList<PictureImageStep> _steps = new();
    private UnsafeList<PictureImage> _found = new();
    private FrameSlots? _slots;
    private IPictureImagePixels? _pixels;
    private int _visitsLeft;
    private int _highestLevel; // Of what the current search has found

    /// <summary>Gets what to draw, from the first one to the last one.</summary>
    public ReadOnlySpan<PictureImageStep> Steps => _steps.AsSpan();

    /// <summary>Finds the images of a frame.</summary>
    /// <param name="content">What is drawn.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="view">The full target rectangle for plane page planning.</param>
    /// <param name="area">The pixels that are drawn.</param>
    /// <param name="slots">The table of the frame.</param>
    /// <param name="pixels">What the renderer keeps.</param>
    public void Find(in PictureContent content, in Matrix3x2F64 matrix, Rect32 view, in PixelArea area, FrameSlots slots, IPictureImagePixels pixels)
    {
        (_slots, _pixels, _visitsLeft, _highestLevel) = (slots, pixels, VisibleImageFinder.MaxVisits, 0);
        if (_thread != Thread.CurrentThread)
        {
            (_thread, _turn) = (Thread.CurrentThread, Interlocked.Increment(ref s_lastTurn));
        }
        var target = (RectF64)view;
        for (var i = 0; i < area.Count; i++)
        {
            Search(content, matrix, area[i], target); // Not the rectangle around all of them, because between two there can be other images
        }
        if (_steps.Count > 1)
        {
            _steps.AsSpan().Sort(s_comparison);
        }
    }

    /// <summary>Forgets the images. The memory stays for the next frame.</summary>
    public void Clear()
    {
        _levels.Clear();
        _steps.Clear();
        _found.Clear();
        (_slots, _pixels) = (null, null);
    }

    void ILiveImageVisitor.Visit(ImageSource image, bool needsAllPixels)
    {
        if (_slots!.GetDrawn(image, needsAllPixels) is PictureImage inner)
        {
            _found.Add(inner);
        }
    }

    void IVisibleImageVisitor.Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
    {
        if (_slots!.GetDrawn(image, needsAllPixels: command.Kind != PictureCommandKind.Image) is PictureImage picture)
        {
            Need(picture);
        }
    }

    private void Search(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, RectF64 target)
    {
        if (VisibleImageFinder.TryFind(content, matrix, visible, target, this, findsAll: false, ref _visitsLeft))
        {
            return;
        }

        // It takes too long to find out what is visible, so all of them count.
        var first = _found.Count;
        _finder.Find(content, this);
        for (var i = first; i < _found.Count; i++)
        {
            Need(_found[i]);
        }
        _found.AsSpan()[first..].Clear(); // Or the list would keep them alive
        _found.UnsafeSetCount(first);
    }

    private void Need(PictureImage image)
    {
        if (!_levels.TryGetValue(image.Id, out var level))
        {
            level = AddStep(image);
        }
        _highestLevel = Math.Max(_highestLevel, level);
    }

    // Returns its level.
    private int AddStep(PictureImage image)
    {
        _levels.Add(image.Id, 0);
        var info = _slots!.GetInfo(image);
        if (info.IsCyclic || _pixels!.HasPixels(image, info, _turn))
        {
            return 0;
        }
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            _pixels.LeaveOut(image, RenderLimitKinds.Nesting);
            return 0;
        }

        var (before, size) = (_highestLevel, _pixels.GetSize(image));
        _highestLevel = 0;
        var imageRect = new RectF64(0, 0, size.Width, size.Height);
        var picture = _limiter.Limit(image, size, _slots);
        Search(picture.Content, image.GetMatrix(size), imageRect, imageRect);
        var level = _highestLevel + 1;
        _highestLevel = before;
        _levels[image.Id] = level;
        _steps.Add(new(image, picture, info.HasTexture, level, _steps.Count));
        return level;
    }
}
