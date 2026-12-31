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
/// Two kinds of numbers are reported:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <b>Frame geometry and identity</b> (<see cref="FrameNumber"/>, <see cref="Area"/>, <see cref="TargetSize"/>, <see cref="DrawnPixels"/>,
/// <see cref="TargetPixels"/>): these have a stable meaning across renderers and versions.
/// </description></item>
/// <item><description>
/// <b>Implementation-dependent diagnostic counters</b> (<see cref="DrawCalls"/>, <see cref="Layers"/>, <see cref="Clips"/>, <see cref="NewGlyphs"/>,
/// <see cref="NewShapes"/>, <see cref="ImageCache"/>, <see cref="ShapeCache"/>, <see cref="LayerCache"/>): these describe internal work of the
/// current renderer, not what is in the picture. Exact values can change between versions as culling, batching, caching and layer planning evolve,
/// and several members mean different things on <see cref="BitmapRenderer"/> (CPU) and <c>VulkanRenderer</c> (GPU). Only compare diagnostic numbers
/// from the same renderer and version.
/// </description></item>
/// </list>
/// <para>
/// What nobody sees is not counted if the renderer leaves it out, and what it draws or prepares twice counts twice: for each rectangle of a
/// <see cref="RenderOptions.Area"/>, or in each part of a frame that is too large for its memory. What is drawn first for a <see cref="PictureImage"/>
/// or a plane counts too, except for its pixels. A layer that <see cref="RenderResult"/> reports as missing can still count.
/// </para>
/// <para>
/// Future versions may add new init-only properties to this struct. Construct values with object initializers rather than assuming a fixed set of
/// fields or a fixed struct size.
/// </para>
/// </remarks>
public readonly record struct RenderStatistics
{
    /// <summary>Gets the 1-based sequence number of the frame on this renderer, including frames drawn while <c>CollectsStatistics</c> was off.</summary>
    /// <remarks>This meaning is stable across renderers and versions.</remarks>
    public long FrameNumber { get; init; }

    /// <summary>Gets an implementation-dependent count of drawing operations issued for the frame.</summary>
    /// <remarks>
    /// This number differs in meaning between renderers and can change between versions. On <c>VulkanRenderer</c> (GPU), it is the number of GPU draw
    /// calls recorded into the command buffer (many shapes share one call; copies, uploads and compute prep do not count). On <see cref="BitmapRenderer"/>
    /// (CPU), it is the number of individual visible shapes, images, glyphs, backdrops and blurred pictures drawn.
    /// </remarks>
    public int DrawCalls { get; init; }

    /// <summary>Gets an implementation-dependent count of offscreen layers and backdrops drawn for the frame.</summary>
    /// <remarks>
    /// A pass-through layer that needs no pixels of its own does not count. A blurred or filtered layer counts once regardless of step count, or twice
    /// when seamless because its content is rendered into its own layer first. Exact values can change between versions as layer planning improves.
    /// </remarks>
    public int Layers { get; init; }

    /// <summary>Gets an implementation-dependent count of active clips that can hide content during frame preparation.</summary>
    /// <remarks>
    /// A clip that encloses everything inside it does not count, and the shape of a <see cref="Backdrop"/> counts as a clip. Clips are currently prepared
    /// for the whole target, so clips outside <see cref="Area"/> can count too. Exact values can change between versions as clip culling evolves.
    /// </remarks>
    public int Clips { get; init; }

    /// <summary>Gets the pixels of the target that were drawn: <see cref="RenderOptions.Area"/> clipped to the target.</summary>
    /// <remarks>
    /// This meaning is stable across renderers and versions. The renderer has visited these pixels, though not all of them necessarily changed color.
    /// With <see cref="RenderOptions.ContinuesTarget"/> and in a <see cref="DrawingSurface"/>, this is a conservative area around the pixels the
    /// recording can change; its exact margin may tighten in later versions.
    /// </remarks>
    public PixelArea Area { get; init; }

    /// <summary>Gets the size of the target in pixels.</summary>
    /// <remarks>This meaning is stable across renderers and versions.</remarks>
    public Size32 TargetSize { get; init; }

    /// <summary>Gets how many pixels <see cref="Area"/> covers inside <see cref="TargetSize"/>.</summary>
    /// <remarks>This meaning is stable across renderers and versions.</remarks>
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

    /// <summary>Gets how many pixels the target has (<c>(long)TargetSize.Width * TargetSize.Height</c>).</summary>
    /// <remarks>This meaning is stable across renderers and versions.</remarks>
    public long TargetPixels => (long)TargetSize.Width * TargetSize.Height;

    /// <summary>Gets an implementation-dependent count of glyph images newly rasterized into the glyph cache for this frame.</summary>
    /// <remarks>
    /// Which glyph sizes are cached (currently up to 64 pixels) and when entries are evicted are implementation details that can change between versions.
    /// </remarks>
    public int NewGlyphs { get; init; }

    /// <summary>Gets an implementation-dependent count of shapes whose edges were computed during this frame.</summary>
    /// <remarks>
    /// These are paths, strokes, large glyphs and non-analytic clips; analytic shapes such as axis-aligned rectangles, rounded rectangles and ellipses
    /// usually do not count. On <c>VulkanRenderer</c> (GPU), computed edges are cached across frames so a repeated picture typically reports 0. On
    /// <see cref="BitmapRenderer"/> (CPU), edges are not cached between frames so every frame recomputes them. Exact values can change between versions.
    /// </remarks>
    public int NewShapes { get; init; }

    /// <summary>Gets the state of the renderer's image cache after the frame, bounded by <see cref="CacheBudgets.Images"/>.</summary>
    /// <remarks>
    /// On <c>VulkanRenderer</c> (GPU), this tracks GPU textures for bitmaps, live images and picture images. On <see cref="BitmapRenderer"/> (CPU),
    /// it tracks renderer-owned CPU copies of <see cref="WritableBitmap"/>s, reduced levels created for direct-read writable bitmaps, <see cref="PictureImage"/>
    /// pixels and HDR/gain-map pyramids; immutable <see cref="Bitmap"/> levels and caller-owned level-0 pixels under
    /// <see cref="BitmapRenderer.ReadsWritableBitmapsDirectly"/> are not counted here.
    /// </remarks>
    public CacheStatistics ImageCache { get; init; }

    /// <summary>Gets the state of the renderer's shape and glyph cache after the frame, bounded by <see cref="CacheBudgets.Shapes"/>.</summary>
    /// <remarks>
    /// On <c>VulkanRenderer</c> (GPU), this tracks GPU path edges, tiles, glyph atlas entries, color-glyph paintings and seamless-layer cell lists.
    /// On <see cref="BitmapRenderer"/> (CPU), this tracks CPU small-glyph images and color-glyph paintings (no path tiles are cached).
    /// </remarks>
    public CacheStatistics ShapeCache { get; init; }

    /// <summary>Gets the state of the renderer's spare layer and filter target cache after the frame, bounded by <see cref="CacheBudgets.Layers"/>.</summary>
    /// <remarks>
    /// On <c>VulkanRenderer</c> (GPU), each spare texture page or working target is an entry in GPU memory. On <see cref="BitmapRenderer"/> (CPU),
    /// spare blur and filter surfaces share one backing pool in CPU memory, reported as 0 or 1 entry.
    /// </remarks>
    public CacheStatistics LayerCache { get; init; }
}

/// <summary>Diagnostic snapshot of one cache of a renderer after a frame.</summary>
/// <remarks>
/// <para>
/// <see cref="Bytes"/> reports memory retained by the renderer and counted against the matching budget in <see cref="CacheBudgets"/>; on
/// <c>VulkanRenderer</c> this is GPU memory, while on <see cref="BitmapRenderer"/> it is CPU memory. <see cref="Entries"/> and <see cref="Evicted"/>
/// are implementation-dependent counts whose granularity differs between CPU and GPU and can change between versions.
/// </para>
/// <para>
/// Future versions may add new init-only properties to this struct. Construct values with object initializers rather than assuming a fixed set of
/// fields or a fixed struct size.
/// </para>
/// </remarks>
public readonly record struct CacheStatistics
{
    /// <summary>Gets how many bytes the renderer retains in this cache after the frame, counted the same way as <see cref="CacheBudgets"/>.</summary>
    /// <remarks>GPU memory on <c>VulkanRenderer</c>; CPU memory owned by the renderer on <see cref="BitmapRenderer"/>. Exact totals can change between versions.</remarks>
    public long Bytes { get; init; }

    /// <summary>Gets an implementation-dependent count of retained entries in this cache.</summary>
    /// <remarks>Entry granularity differs between CPU and GPU renderers and can change between versions.</remarks>
    public int Entries { get; init; }

    /// <summary>Gets an implementation-dependent count of entries evicted or trimmed from this cache since the previous statistics snapshot.</summary>
    /// <remarks>
    /// Includes entries dropped by <c>Trim</c> between the two frames. In the first snapshot after <c>CollectsStatistics</c> is enabled, this counts from
    /// the moment collection was turned on. Granularity and eviction policy can change between versions.
    /// </remarks>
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
    public int NewShapes;

    public FrameCounts(CacheRemovals removals) => _removals = removals;

    /// <summary>Forgets the counts of the last frame.</summary>
    public void Begin(long frameNumber, in PixelArea area, Size32 targetSize)
    {
        (_frameNumber, _area, _targetSize) = (frameNumber, area, targetSize);
        (DrawCalls, Layers, Clips, NewShapes) = (0, 0, 0, 0);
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
            NewShapes = NewShapes,
            ImageCache = images with { Evicted = (int)(removals.Images - last.Images) },
            ShapeCache = shapes with { Evicted = (int)(removals.Shapes - last.Shapes) },
            LayerCache = layers with { Evicted = (int)(removals.Layers - last.Layers) },
        };
    }
}
