// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>What a renderer did for one frame: a single call that draws a picture.</summary>
/// <remarks>
/// <para>
/// A renderer only counts when its <c>CollectsStatistics</c> is set. Then its <c>LastStatistics</c> has the numbers of its last frame.
/// </para>
/// <para>
/// The numbers say how much work a frame was, and not what is in its picture. What nobody sees is not counted if the renderer leaves it out, and what it draws
/// or prepares twice counts twice: for each rectangle of a <see cref="RenderOptions.Area"/>, or in each part of a frame that is too large for its memory. What is drawn first
/// for a <see cref="PictureImage"/> or a plane counts too, except for its pixels. A layer that the <see cref="RenderResult"/> reports as missing can still count.
/// </para>
/// <para>
/// The renderer without a GPU gives the same numbers on each computer. With several threads, it needs more memory for a large frame, so it can clear its caches at
/// another time, and then make other glyphs again. All other numbers are the same with any number of threads. Another version of this library can give others.
/// The two renderers work in different ways, so only compare the numbers of the same one.
/// </para>
/// </remarks>
public readonly record struct RenderStatistics
{
    /// <summary>Gets the number of the frame. The first one of a renderer is 1, and it also counts the frames without statistics.</summary>
    public long FrameNumber { get; init; }

    /// <summary>Gets how many draw calls the GPU got. Without a GPU, this is how many shapes, images, glyphs, backdrops and blurred pictures were drawn.</summary>
    /// <remarks>Copies of pixels do not count, and neither does what prepares images, glyphs and the tiles of shapes on the GPU.</remarks>
    public int DrawCalls { get; init; }

    /// <summary>Gets how many layers and backdrops were drawn. A layer that only moves what is in it does not count, because it needs no pixels of its own.</summary>
    /// <remarks>One with a blur or a filter counts once, however many steps this takes. If it is seamless too, it counts twice, because its content is a layer of its own.</remarks>
    public int Layers { get; init; }

    /// <summary>Gets how many clips can hide something. A rectangle, a rounded one or an ellipse that contains everything around it does not count. The shape of a <see cref="Backdrop"/> is a clip too.</summary>
    /// <remarks>They are prepared for the whole target, so the ones outside of <see cref="Area"/> count too.</remarks>
    public int Clips { get; init; }

    /// <summary>Gets the pixels of the target that were drawn: the <see cref="RenderOptions.Area"/> without what is outside of the target.</summary>
    /// <remarks>
    /// The renderer has looked at these pixels, but not all of them need another color. With <see cref="RenderOptions.ContinuesTarget"/> and in a
    /// <see cref="DrawingSurface"/>, these are the pixels that the recording can change, with a small margin.
    /// </remarks>
    public PixelArea Area { get; init; }

    /// <summary>Gets the size of the target.</summary>
    public Size32 TargetSize { get; init; }

    /// <summary>Gets how many pixels the <see cref="Area"/> has in the target.</summary>
    public long DrawnPixels
    {
        get
        {
            var (count, target) = (0L, new Rect32(Point32.Zero, TargetSize));
            for (var i = 0; i < Area.Count; i++)
            {
                var part = Rect32.Intersect(Area[i], target);
                count += part.IsEmpty ? 0 : (long)part.Width * part.Height;
            }
            return count;
        }
    }

    /// <summary>Gets how many pixels the target has.</summary>
    public long TargetPixels => (long)TargetSize.Width * TargetSize.Height;

    /// <summary>Gets how many images of small glyphs were made for this frame, because the renderer did not have them.</summary>
    public int NewGlyphs { get; init; }

    /// <summary>Gets how many small glyphs were drawn with an image that the renderer already had. Each glyph of a text counts, also if it is the same letter.</summary>
    /// <remarks>This is the number of all small glyphs that were drawn, without <see cref="NewGlyphs"/>. So it is too low by the new ones that another shape hides.</remarks>
    public int ReusedGlyphs { get; init; }

    /// <summary>Gets for how many shapes the renderer has computed the edges.</summary>
    /// <remarks>
    /// These are paths, strokes, glyphs above 64 pixels, and shapes and clips without a formula. Rectangles, rounded rectangles and ellipses nearly always have one, and
    /// do not count.
    /// </remarks>
    public int NewShapes { get; init; }

    /// <summary>Gets how many such shapes were drawn with the edges of an earlier one. Without a GPU, this is always 0, because the renderer keeps no edges.</summary>
    public int ReusedShapes { get; init; }

    /// <summary>Gets the copies of images, with <see cref="CacheBudgets.Images"/> as their budget.</summary>
    public CacheStatistics ImageCache { get; init; }

    /// <summary>Gets the tiles, glyphs and lists of cells, with <see cref="CacheBudgets.Shapes"/> as their budget. The lists only count as bytes.</summary>
    /// <remarks>A glyph without a picture, such as a space, is an entry too. A color glyph is two: what the renderer knows about it, and its picture.</remarks>
    public CacheStatistics ShapeCache { get; init; }

    /// <summary>Gets the spare targets of layers, filters, planes and conversions, with <see cref="CacheBudgets.Layers"/> as their budget.</summary>
    /// <remarks>Without a GPU, all of them are in one array, which is a single entry.</remarks>
    public CacheStatistics LayerCache { get; init; }
}

/// <summary>What a cache of a renderer has after a frame.</summary>
public readonly record struct CacheStatistics
{
    /// <summary>Gets how many bytes it has, as its budget in <see cref="CacheBudgets"/> counts them.</summary>
    public long Bytes { get; init; }

    /// <summary>Gets how many things it has.</summary>
    public int Entries { get; init; }

    /// <summary>Gets how many things it has thrown out since the statistics before these, also in a <c>Trim</c> between the two frames.</summary>
    /// <remarks>In the first statistics, it counts from the moment when <c>CollectsStatistics</c> was set.</remarks>
    public int Evicted { get; init; }
}

/// <summary>How many things the caches of a renderer have thrown out since it was created.</summary>
internal readonly record struct CacheRemovals(long Images, long Shapes, long Layers)
{
    public static CacheRemovals operator +(CacheRemovals left, CacheRemovals right) => new(left.Images + right.Images, left.Shapes + right.Shapes, left.Layers + right.Layers);
}

/// <summary>Counts what a frame does, for a renderer that is asked to.</summary>
/// <remarks>
/// Only the setter of a renderer creates an object that has one. So in a native program that never sets it, nothing of what fills it is left.
/// </remarks>
internal struct FrameCounts
{
    private long _frameNumber;
    private PixelArea _area;
    private Size32 _targetSize;
    private CacheRemovals _removals;

    public int DrawCalls;
    public int Layers;
    public int Clips;

    /// <summary>All small glyphs that were drawn.</summary>
    public int Glyphs;

    public int NewShapes;
    public int ReusedShapes;

    public FrameCounts(CacheRemovals removals) => _removals = removals;

    /// <summary>Forgets the counts of the last frame.</summary>
    public void Begin(long frameNumber, in PixelArea area, Size32 targetSize)
    {
        (_frameNumber, _area, _targetSize) = (frameNumber, area, targetSize);
        (DrawCalls, Layers, Clips, Glyphs, NewShapes, ReusedShapes) = (0, 0, 0, 0, 0, 0);
    }

    /// <summary>Gets the statistics of the frame, after the caches have thrown out what they do not keep.</summary>
    /// <param name="newGlyphs">How many images of glyphs were made.</param>
    /// <param name="removals">How many things the caches have thrown out until now.</param>
    /// <param name="images">The bytes and the entries of the images.</param>
    /// <param name="shapes">The ones of the shapes and glyphs.</param>
    /// <param name="layers">The ones of the layers.</param>
    public RenderStatistics End(long newGlyphs, CacheRemovals removals, CacheStatistics images, CacheStatistics shapes, CacheStatistics layers)
    {
        var last = _removals;
        _removals = removals;
        return new()
        {
            FrameNumber = _frameNumber,
            DrawCalls = DrawCalls,
            Layers = Layers,
            Clips = Clips,
            Area = _area,
            TargetSize = _targetSize,
            NewGlyphs = (int)newGlyphs,
            // An image can be made for a glyph that a later shape hides
            ReusedGlyphs = (int)Math.Max(0, Glyphs - newGlyphs),
            NewShapes = NewShapes,
            ReusedShapes = ReusedShapes,
            ImageCache = images with { Evicted = (int)(removals.Images - last.Images) },
            ShapeCache = shapes with { Evicted = (int)(removals.Shapes - last.Shapes) },
            LayerCache = layers with { Evicted = (int)(removals.Layers - last.Layers) },
        };
    }
}
