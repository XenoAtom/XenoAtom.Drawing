// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Records what to draw, and makes a <see cref="Picture"/> of it.</summary>
/// <remarks>
/// <para>
/// Each call says everything: the shape, its paint and its matrix. There is no current color and no current matrix. What comes later is drawn
/// over what came before.
/// </para>
/// <para>
/// Use a recorder again after <see cref="Finish"/>: it keeps its memory, so the only thing to allocate is the picture. A renderer and another
/// recorder also draw what is in a recorder without a picture, and then there is nothing to allocate. A layer that is still open is drawn as if
/// it ended there. One thread at a time can use a recorder.
/// </para>
/// <para>
/// Nothing throws because of what is drawn. A shape draws nothing if a point, its paint, its matrix or the width of its stroke has a number
/// that is infinite or <c>NaN</c>. Such a clip counts as empty: nothing can be seen through <c>Clip</c>, and <c>ClipOut</c> hides nothing.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var recorder = new PictureRecorder();
/// recorder.FillRect(new RectF64(0, 0, 800, 600), Colors.White);
/// recorder.StrokeEllipse(new RectF64(10, 10, 110, 110), new Stroke(2), Colors.Teal);
/// using (recorder.Clip(new RectF64(0, 100, 800, 600)))
/// {
///     recorder.Draw(list, Matrix3x2F64.CreateTranslation(0, -scroll));
/// }
/// Picture picture = recorder.Finish();
/// </code>
/// </example>
public sealed partial class PictureRecorder : ITextTarget
{
    private static readonly RectF64 s_everything = new(double.NegativeInfinity, double.NegativeInfinity, double.PositiveInfinity, double.PositiveInfinity);

    // What covers everything without a clip has these bounds. They are finite, so that a renderer can turn them. A window only shows their end if the
    // picture is drawn with a scale far below 1e-15.
    private static readonly RectF64 s_farthest = new(-1e20, -1e20, 1e20, 1e20);

    private UnsafeList<PictureCommand> _commands = new();
    private UnsafeList<double> _numbers = new();
    private UnsafeList<Matrix3x2F64> _transforms = new();
    private UnsafeList<PictureClip> _clips = new();
    private UnsafeList<Stroke> _strokes = new();
    private UnsafeList<object> _objects = new();
    private RectF64 _bounds;

    // Around the glyphs, with room for what a renderer changes.
    private RectF64 _glyphBounds;

    // The one of the pictures and layers in it. Its own clips come later.
    private ClipReach _clipReach;
    private int _depth;

    // What this layer does with the pixels below it.
    private PictureEffects _effects;

    // Whether there was an image, and one whose pixels can change.
    private bool _hasImages;
    private bool _hasLiveImages;

    // The innermost open clip, starting with 1, or 0 for none.
    private int _clip;

    // The index of the source that was used last, or -1.
    private int _source = -1;

    // Scopes of an earlier picture end nothing.
    private long _recording;

    /// <summary>
    /// Gets whether nothing was recorded that can be seen. A layer that is still open counts if something is in it, and if its
    /// <see cref="LayerOptions.BlendMode"/> also changes pixels where it is empty, as <see cref="BlendMode.Clear"/> does.
    /// </summary>
    public bool IsEmpty => _commands.Count == _openLayers.Count && !HasOpenLayerThatReachesOut();

    /// <summary>Gets the bytes used by the recording, including marks, open layers, copied paths and copied glyphs.</summary>
    /// <remarks>
    /// Counts only the used parts of the lists, not spare room or the objects they refer to, such as pictures, images and fonts.
    /// The count can go down when a layer ends. After <see cref="Clear"/> or <see cref="Finish"/> it is zero.
    /// </remarks>
    public long RecordedBytes => Unsafe.SizeOf<PictureCommand>() * (_commands.Count + (long)_layers.Commands.Count)
        + Unsafe.SizeOf<PictureClip>() * (_clips.Count + (long)_layers.Clips.Count + _openSpaceRunClips.Count) + (long)Unsafe.SizeOf<PictureLayer>() * _layers.Layers.Count
        + (long)Unsafe.SizeOf<PicturePlane>() * _layers.PlanesCount + (long)Unsafe.SizeOf<OpenPlane>() * _openPlanes.Count
        + (long)Unsafe.SizeOf<PictureSpace>() * _layers.SpacesCount + (long)Unsafe.SizeOf<PictureSpaceChild>() * (_layers.SpaceChildrenCount + _openSpaceChildren.Count)
        + (long)Unsafe.SizeOf<OpenSpace>() * _openSpaces.Count
        + (long)Unsafe.SizeOf<OpenLayer>() * _openLayers.Count + (long)sizeof(double) * _numbers.Count + (long)Unsafe.SizeOf<Matrix3x2F64>() * _transforms.Count
        + (long)Unsafe.SizeOf<Stroke>() * _strokes.Count + (long)IntPtr.Size * _objects.Count + CopiedPaths.RecordedBytes + CopiedRuns.RecordedBytes
        + (_marks?.RecordedBytes ?? 0);

    /// <summary>Gets a rectangle around what is drawn, as for <see cref="Picture.Bounds"/>. An erase can reach beyond it.</summary>
    public RectF64 Bounds => _openLayers.Count == 0 ? _bounds : GetBoundsWithOpenLayers();

    internal int Depth => _depth;

    /// <summary>Gets what was recorded. It is only valid until the next call.</summary>
    internal PictureContent Content => _openLayers.Count > 0 ? GetContentWithOpenLayers() : new()
    {
        Commands = _commands.AsSpan(),
        Numbers = _numbers.AsSpan(),
        Transforms = _transforms.AsSpan(),
        Clips = _clips.AsSpan(),
        Strokes = _strokes.AsSpan(),
        Objects = _objects.AsSpan(),
        Layers = _layers,
        Effects = _effects,
        ClipReach = GetClipReach(0),
        HasImages = _hasImages,
        HasLiveImages = _hasLiveImages,
    };

    // The bounds with room for what a renderer changes.
    private RectF64 OuterBounds => RectF64.Union(_bounds, _glyphBounds);

    // How far outside of these bounds pixels can change. The recorder only looks once whether there are clips, and not at the clip of each shape.
    private ClipReach GetClipReach(int firstClip) => _clips.Count > firstClip ? ClipReach.Union(_clipReach, ClipReach.OfClip) : _clipReach;

    /// <summary>Fills a rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="paint">What fills it.</param>
    public void FillRect(RectF64 rect, Paint paint) => FillRect(rect, paint, Matrix3x2F64.Identity);

    /// <summary>Fills a rectangle.</summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture.</param>
    public void FillRect(RectF64 rect, Paint paint, in Matrix3x2F64 transform)
    {
        if (!rect.IsEmpty && TryAddBounds(rect, paint, transform))
        {
            Add(PictureCommandKind.Rect, AddNumbers(rect), 0, paint, transform);
        }
    }

    /// <summary>Erases what the picture or layer has drawn in a rectangle, inside the current clip.</summary>
    /// <remarks>
    /// This records a drawing operation with <see cref="BlendMode.Clear"/>. To forget the recording, use <see cref="Clear"/>.
    /// A rectangle that is empty or not finite erases nothing.
    /// </remarks>
    /// <param name="rect">The rectangle.</param>
    public void ClearRect(RectF64 rect) => ClearRect(rect, Matrix3x2F64.Identity);

    /// <summary>Erases what the picture or layer has drawn in a transformed rectangle, inside the current clip.</summary>
    /// <inheritdoc cref="ClearRect(RectF64)" path="/remarks" />
    /// <param name="rect">The rectangle.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture.</param>
    public void ClearRect(RectF64 rect, in Matrix3x2F64 transform)
    {
        var bounds = rect.IsEmpty ? default : transform.TransformBounds(rect);
        var visible = RectF64.Intersect(bounds, GetClipBounds());
        if (!bounds.IsFinite || visible.IsEmpty)
        {
            return;
        }
        using var clip = AddClip(PictureClipKind.Inside, PictureCommandKind.Rect, AddNumbers(rect), FillRule.NonZero, AddTransform(transform), visible);
        Layer(new LayerOptions { BlendMode = BlendMode.Clear }).Dispose();
    }

    /// <summary>Fills a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners.</param>
    /// <param name="paint">What fills it.</param>
    public void FillRoundedRect(in RoundedRectF64 rect, Paint paint) => FillRoundedRect(rect, paint, Matrix3x2F64.Identity);

    /// <summary>Fills a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture.</param>
    public void FillRoundedRect(in RoundedRectF64 rect, Paint paint, in Matrix3x2F64 transform)
    {
        if (!rect.IsEmpty && TryAddBounds(rect.Rect, paint, transform))
        {
            Add(AddRoundedRect(rect, out var shape), shape, 0, paint, transform);
        }
    }

    /// <summary>Fills an ellipse or a circle.</summary>
    /// <param name="bounds">The rectangle around the ellipse.</param>
    /// <param name="paint">What fills it.</param>
    public void FillEllipse(RectF64 bounds, Paint paint) => FillEllipse(bounds, paint, Matrix3x2F64.Identity);

    /// <summary>Fills an ellipse or a circle.</summary>
    /// <param name="bounds">The rectangle around the ellipse.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the ellipse to the one of the picture.</param>
    public void FillEllipse(RectF64 bounds, Paint paint, in Matrix3x2F64 transform)
    {
        if (!bounds.IsEmpty && TryAddBounds(bounds, paint, transform))
        {
            Add(PictureCommandKind.Ellipse, AddNumbers(bounds), 0, paint, transform);
        }
    }

    /// <summary>Fills a path with the rule <see cref="FillRule.NonZero"/>.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="paint">What fills it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Fill(GeometryPath path, Paint paint) => Fill(path, FillRule.NonZero, paint, Matrix3x2F64.Identity);

    /// <summary>Fills a path with the rule <see cref="FillRule.NonZero"/>.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Fill(GeometryPath path, Paint paint, in Matrix3x2F64 transform) => Fill(path, FillRule.NonZero, paint, transform);

    /// <summary>Fills a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <param name="paint">What fills it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Fill(GeometryPath path, FillRule fillRule, Paint paint) => Fill(path, fillRule, paint, Matrix3x2F64.Identity);

    /// <summary>Fills a path.</summary>
    /// <param name="path">The path. Every contour counts as closed.</param>
    /// <param name="fillRule">What is inside where contours overlap.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Fill(GeometryPath path, FillRule fillRule, Paint paint, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);

        // A simple shape is one contour, so the rule does not matter.
        if (path.TryGetRect(out var rect))
        {
            FillRect(rect, paint, transform);
        }
        else if (path.TryGetEllipse(out rect))
        {
            FillEllipse(rect, paint, transform);
        }
        else if (path.TryGetRoundedRect(out var roundedRect))
        {
            FillRoundedRect(roundedRect, paint, transform);
        }
        else if (!path.Bounds.IsEmpty && TryAddBounds(path.Bounds, paint, transform))
        {
            Add(PictureCommandKind.Path, AddObject(path), 0, paint, transform, fillRule);
        }
    }

    /// <summary>Draws a straight line.</summary>
    /// <param name="from">Its first end, where the dashes start.</param>
    /// <param name="to">Its second end.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <param name="paint">What fills it.</param>
    public void StrokeLine(PointF64 from, PointF64 to, in Stroke stroke, Paint paint) => StrokeLine(from, to, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws a straight line.</summary>
    /// <param name="from">Its first end, where the dashes start.</param>
    /// <param name="to">Its second end.</param>
    /// <param name="stroke">What the line looks like. Its width is in the space of the points.</param>
    /// <param name="paint">What fills it.</param>
    /// <param name="transform">The matrix from the space of the points to the one of the picture.</param>
    public void StrokeLine(PointF64 from, PointF64 to, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        if (TryAddStrokeBounds(RectF64.FromPoints(from, to), stroke.GetReach(hasCorners: false), stroke, paint, transform))
        {
            Add(PictureCommandKind.Line, AddNumbers([from.X, from.Y, to.X, to.Y]), AddStroke(stroke), paint, transform);
        }
    }

    /// <summary>Draws the outline of a rectangle.</summary>
    /// <param name="rect">The rectangle. Half of the line is outside of it.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <param name="paint">What fills the line.</param>
    public void StrokeRect(RectF64 rect, in Stroke stroke, Paint paint) => StrokeRect(rect, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of a rectangle.</summary>
    /// <param name="rect">The rectangle. Half of the line is outside of it. Without a width or a height, it is a line.</param>
    /// <param name="stroke">What the line looks like. Its width is in the space of the rectangle.</param>
    /// <param name="paint">What fills the line.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture.</param>
    public void StrokeRect(RectF64 rect, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        // The corners of a miter are not farther from a side than the side itself.
        if (TryAddStrokeBounds(rect, stroke.GetShapeReach(), stroke, paint, transform))
        {
            Add(PictureCommandKind.Rect, AddNumbers(rect), AddStroke(stroke), paint, transform);
        }
    }

    /// <summary>Draws the outline of a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners. Half of the line is outside of it.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <param name="paint">What fills the line.</param>
    public void StrokeRoundedRect(in RoundedRectF64 rect, in Stroke stroke, Paint paint) => StrokeRoundedRect(rect, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of a rectangle with round corners.</summary>
    /// <param name="rect">The rectangle and its corners. Half of the line is outside of it.</param>
    /// <param name="stroke">What the line looks like. Its width is in the space of the rectangle.</param>
    /// <param name="paint">What fills the line.</param>
    /// <param name="transform">The matrix from the space of the rectangle to the one of the picture.</param>
    public void StrokeRoundedRect(in RoundedRectF64 rect, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        if (TryAddStrokeBounds(rect.Rect, stroke.GetShapeReach(), stroke, paint, transform))
        {
            Add(AddRoundedRect(rect, out var shape), shape, AddStroke(stroke), paint, transform);
        }
    }

    /// <summary>Draws the outline of an ellipse or a circle.</summary>
    /// <param name="bounds">The rectangle around the ellipse. Half of the line is outside of it.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <param name="paint">What fills the line.</param>
    public void StrokeEllipse(RectF64 bounds, in Stroke stroke, Paint paint) => StrokeEllipse(bounds, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of an ellipse or a circle.</summary>
    /// <param name="bounds">The rectangle around the ellipse. Half of the line is outside of it.</param>
    /// <param name="stroke">What the line looks like. Its width is in the space of the ellipse.</param>
    /// <param name="paint">What fills the line.</param>
    /// <param name="transform">The matrix from the space of the ellipse to the one of the picture.</param>
    public void StrokeEllipse(RectF64 bounds, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        if (TryAddStrokeBounds(bounds, stroke.GetShapeReach(), stroke, paint, transform))
        {
            Add(PictureCommandKind.Ellipse, AddNumbers(bounds), AddStroke(stroke), paint, transform);
        }
    }

    /// <summary>Draws the outline of a path.</summary>
    /// <param name="path">The path. The ends of contours that are not closed have caps.</param>
    /// <param name="stroke">What the line looks like.</param>
    /// <param name="paint">What fills the line.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Stroke(GeometryPath path, in Stroke stroke, Paint paint) => Stroke(path, stroke, paint, Matrix3x2F64.Identity);

    /// <summary>Draws the outline of a path.</summary>
    /// <param name="path">The path. The ends of contours that are not closed have caps.</param>
    /// <param name="stroke">What the line looks like. Its width is in the space of the path.</param>
    /// <param name="paint">What fills the line.</param>
    /// <param name="transform">The matrix from the space of the path to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    public void Stroke(GeometryPath path, in Stroke stroke, Paint paint, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (path.TryGetLine(out var from, out var to))
        {
            StrokeLine(from, to, stroke, paint, transform);
        }
        else if (stroke.Dashes.IsEmpty && path.TryGetRect(out var rect))
        {
            // With dashes, it matters at which corner the path starts, and in which direction it goes.
            StrokeRect(rect, stroke, paint, transform);
        }
        else if (stroke.Dashes.IsEmpty && path.TryGetEllipse(out rect))
        {
            StrokeEllipse(rect, stroke, paint, transform);
        }
        else if (stroke.Dashes.IsEmpty && path.TryGetRoundedRect(out var roundedRect))
        {
            StrokeRoundedRect(roundedRect, stroke, paint, transform);
        }
        else if (!path.IsEmpty && path.IsFinite && TryAddStrokeBounds(path.Bounds, stroke.GetReach(hasCorners: true), stroke, paint, transform))
        {
            Add(PictureCommandKind.Path, AddObject(path), AddStroke(stroke), paint, transform);
        }
    }

    /// <summary>Draws glyphs, such as those of a text.</summary>
    /// <param name="glyphs">The glyphs with their places.</param>
    /// <param name="paint">What fills them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="glyphs"/> is null.</exception>
    [OverloadResolutionPriority(1)] // So DrawGlyphs(new(…), paint) makes a run
    public void DrawGlyphs(GlyphRun glyphs, Paint paint) => DrawGlyphs(glyphs, paint, Matrix3x2F64.Identity);

    /// <summary>Draws glyphs, such as those of a text.</summary>
    /// <param name="glyphs">
    /// The glyphs with their places. They are drawn one after the other, so where two of them overlap, a transparent paint is there twice.
    /// </param>
    /// <param name="paint">What fills them. A gradient goes over all glyphs: its points are in the space of their places.</param>
    /// <param name="transform">The matrix from the space of the places to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="glyphs"/> is null.</exception>
    [OverloadResolutionPriority(1)]
    public void DrawGlyphs(GlyphRun glyphs, Paint paint, in Matrix3x2F64 transform) => DrawGlyphs(glyphs, paint, default, transform);

    /// <summary>Draws glyphs, such as those of a text, and says how.</summary>
    /// <param name="glyphs">
    /// The glyphs with their places. They are drawn one after the other, so where two of them overlap, a transparent paint is there twice.
    /// </param>
    /// <param name="paint">What fills them. A gradient goes over all glyphs: its points are in the space of their places.</param>
    /// <param name="options">What this text does not take from the frame, such as the <see cref="RenderOptions.SubpixelOrder"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="glyphs"/> is null.</exception>
    [OverloadResolutionPriority(2)] // So that new() { IsGray = true } or default means these options, and new(…) makes a run.
    public void DrawGlyphs(GlyphRun glyphs, Paint paint, in GlyphOptions options) => DrawGlyphs(glyphs, paint, options, Matrix3x2F64.Identity);

    /// <summary>Draws glyphs, such as those of a text, and says how.</summary>
    /// <param name="glyphs">
    /// The glyphs with their places. They are drawn one after the other, so where two of them overlap, a transparent paint is there twice.
    /// </param>
    /// <param name="paint">What fills them. A gradient goes over all glyphs: its points are in the space of their places.</param>
    /// <param name="options">What this text does not take from the frame, such as the <see cref="RenderOptions.SubpixelOrder"/>.</param>
    /// <param name="transform">The matrix from the space of the places to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="glyphs"/> is null.</exception>
    [OverloadResolutionPriority(1)]
    public void DrawGlyphs(GlyphRun glyphs, Paint paint, in GlyphOptions options, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        if (paint.IsVisible && TryAddGlyphBounds(glyphs.Bounds, glyphs.Size, transform))
        {
            AddGlyphs(PictureCommandKind.Glyphs, AddObject(glyphs), paint, options, transform);
        }
    }

    /// <summary>Draws glyphs that are new in each frame, such as those of a counter.</summary>
    /// <param name="glyphs">The glyphs with their places. The recorder copies them, into memory that it uses again after <see cref="Clear"/>.</param>
    /// <param name="paint">What fills them.</param>
    public void DrawGlyphs(GlyphSpan glyphs, Paint paint) => DrawGlyphs(glyphs, paint, Matrix3x2F64.Identity);

    /// <summary>Draws glyphs that are new in each frame, such as those of a counter.</summary>
    /// <param name="glyphs">
    /// The glyphs with their places. The recorder copies them, into memory that it uses again after <see cref="Clear"/>. They are drawn one after the other, so
    /// where two of them overlap, a transparent paint is there twice.
    /// </param>
    /// <param name="paint">What fills them. A gradient goes over all glyphs: its points are in the space of their places.</param>
    /// <param name="transform">The matrix from the space of the places to the one of the picture.</param>
    public void DrawGlyphs(GlyphSpan glyphs, Paint paint, in Matrix3x2F64 transform) => DrawGlyphs(glyphs, paint, default, transform);

    /// <summary>Draws glyphs that are new in each frame, such as those of a counter, and says how.</summary>
    /// <param name="glyphs">
    /// The glyphs with their places. The recorder copies them, into memory that it uses again after <see cref="Clear"/>. They are drawn one after the other, so
    /// where two of them overlap, a transparent paint is there twice.
    /// </param>
    /// <param name="paint">What fills them. A gradient goes over all glyphs: its points are in the space of their places.</param>
    /// <param name="options">What this text does not take from the frame, such as the <see cref="RenderOptions.SubpixelOrder"/>.</param>
    [OverloadResolutionPriority(1)] // So that new() { IsGray = true } or default means these options, and not a matrix.
    public void DrawGlyphs(GlyphSpan glyphs, Paint paint, in GlyphOptions options) => DrawGlyphs(glyphs, paint, options, Matrix3x2F64.Identity);

    /// <summary>Draws glyphs that are new in each frame, such as those of a counter, and says how.</summary>
    /// <param name="glyphs">
    /// The glyphs with their places. The recorder copies them, into memory that it uses again after <see cref="Clear"/>. They are drawn one after the other, so
    /// where two of them overlap, a transparent paint is there twice.
    /// </param>
    /// <param name="paint">What fills them. A gradient goes over all glyphs: its points are in the space of their places.</param>
    /// <param name="options">What this text does not take from the frame, such as the <see cref="RenderOptions.SubpixelOrder"/>.</param>
    /// <param name="transform">The matrix from the space of the places to the one of the picture.</param>
    public void DrawGlyphs(GlyphSpan glyphs, Paint paint, in GlyphOptions options, in Matrix3x2F64 transform)
    {
        if (paint.IsVisible)
        {
            var run = new PictureRun(glyphs);
            if (TryAddGlyphBounds(run.Bounds, glyphs.Size, transform))
            {
                AddGlyphs(PictureCommandKind.GlyphsCopy, CopiedRuns.Add(run), paint, options, transform);
            }
        }
    }

    /// <summary>
    /// Creates a target that draws a whole text with one paint, such as a gradient over all of its lines: <c>layout.Draw(target, position)</c>.
    /// </summary>
    /// <param name="paint">
    /// What fills the glyphs and the lines below and through them. The colors of the text do not count, except those of an emoji. The points of a gradient are in
    /// the space of the text, so (0, 0) is its upper left corner.
    /// </param>
    /// <returns>
    /// A small object that draws to this recorder. It stays valid after <see cref="Finish"/> and <see cref="Clear"/>, so a program that draws in each frame can
    /// keep it.
    /// </returns>
    public ITextTarget CreateTextTarget(Paint paint) => new PaintTarget(this, paint);

    /// <summary>Draws an image into a rectangle.</summary>
    /// <param name="image">The image, such as a <see cref="Bitmap"/>.</param>
    /// <param name="destination">Where it goes. The image is stretched to this size, so give both the same proportions.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    public void DrawImage(ImageSource image, RectF64 destination) => DrawImage(image, destination, default, Matrix3x2F64.Identity);

    /// <summary>Draws an image into a rectangle.</summary>
    /// <param name="image">The image, such as a <see cref="Bitmap"/>.</param>
    /// <param name="destination">Where it goes. The image is stretched to this size, so give both the same proportions.</param>
    /// <param name="transform">The matrix from the space of the destination to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    public void DrawImage(ImageSource image, RectF64 destination, in Matrix3x2F64 transform) => DrawImage(image, destination, default, transform);

    /// <summary>Draws an image, or a part of it, into a rectangle.</summary>
    /// <param name="image">The image, such as a <see cref="Bitmap"/>.</param>
    /// <param name="destination">Where it goes.</param>
    /// <param name="options">Which part of the image, its filter, its opacity, and whether it is split in nine parts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    [OverloadResolutionPriority(1)] // So that new() { Opacity = 0.5 } means these options, and not a matrix.
    public void DrawImage(ImageSource image, RectF64 destination, in ImageOptions options) => DrawImage(image, destination, options, Matrix3x2F64.Identity);

    /// <summary>Draws an image, or a part of it, into a rectangle.</summary>
    /// <param name="image">
    /// The image, such as a <see cref="Bitmap"/>. The pixels of a <see cref="WritableBitmap"/> are the ones that it has when a renderer draws the
    /// picture.
    /// </param>
    /// <param name="destination">Where it goes. Edges between two pixels of the target are smooth.</param>
    /// <param name="options">Which part of the image, its filter, its opacity, and whether it is split in nine parts.</param>
    /// <param name="transform">The matrix from the space of the destination to the one of the picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is null.</exception>
    public void DrawImage(ImageSource image, RectF64 destination, in ImageOptions options, in Matrix3x2F64 transform)
    {
        ArgumentNullException.ThrowIfNull(image);
        var source = options.Source ?? new RectF64(PointF64.Zero, image.Size);
        var center = options.NineSliceCenter ?? source;
        var pixelsPerUnit = options.NineSliceCenter is null ? 1 : options.NineSlicePixelsPerUnit;
        var opacity = (float)Math.Min(options.Opacity, 1);
        var tint = options.TintColor ?? Colors.White;
        if (destination.IsEmpty || !ImageOptions.IsUsable(source) || !ImageOptions.IsUsable(center) || !source.IntersectsWith(center) || !(pixelsPerUnit > 0 && double.IsFinite(pixelsPerUnit))
            || !double.IsFinite(options.Opacity) || !(tint.IsFinite && tint.A >= Paint.MinAlpha) || !TryAddBounds(destination, Color.FromLinear(1, 1, 1, opacity), transform))
        {
            return;
        }

        var shape = AddNumbers(destination);
        AddNumbers(source);
        var kind = PictureCommandKind.Image;
        if (options.NineSliceCenter is not null)
        {
            AddNumbers(RectF64.Intersect(source, center));
            AddNumbers([pixelsPerUnit]);
            kind = PictureCommandKind.ImageInParts;
        }
        if (options.TintColor is not null)
        {
            var values = tint.ToLinear();
            AddNumbers([values.X, values.Y, values.Z, Math.Min(values.W, 1)]);
        }
        if (options.MaxHeadroom is { } maxHeadroom)
        {
            AddNumbers([maxHeadroom]);
        }
        _depth = Math.Max(_depth, 1);
        _hasImages = true;
        _hasLiveImages |= image.IsLive;
        _commands.Add(new(kind, options.Filter, options.TintColor is not null, options.ReadsBesideSource, shape, AddTransform(transform), _clip, AddObject(image), opacity, options.MaxHeadroom is not null));
    }

    void ITextTarget.DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform) => DrawGlyphs(glyphs, color, transform);

    void ITextTarget.DrawGlyphs(GlyphSpan glyphs, Color color, in Matrix3x2F64 transform) => DrawGlyphs(glyphs, color, transform);

    void ITextTarget.FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform) => FillRect(rect, color, transform);

    private sealed class PaintTarget(PictureRecorder recorder, Paint paint) : ITextTarget
    {
        public void DrawGlyphs(GlyphRun glyphs, Color color, in Matrix3x2F64 transform) => recorder.DrawGlyphs(glyphs, paint, transform);

        public void DrawGlyphs(GlyphSpan glyphs, Color color, in Matrix3x2F64 transform) => recorder.DrawGlyphs(glyphs, paint, transform);

        public void FillRect(RectF64 rect, Color color, in Matrix3x2F64 transform) => recorder.FillRect(rect, paint, transform);
    }

    /// <summary>Draws another picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    public void Draw(Picture picture) => Draw(picture, Matrix3x2F64.Identity);

    /// <summary>Draws another picture.</summary>
    /// <param name="picture">
    /// The picture. Pictures can be <see cref="Picture.MaxDepth"/> deep in each other. One that would be deeper is not drawn, <see cref="Picture.IsComplete"/>
    /// becomes <see langword="false"/>, and the <see cref="RenderResult"/> of each frame with this picture says so.
    /// </param>
    /// <param name="transform">
    /// The matrix from the space of that picture to the one of this picture. A renderer reuses the most when it moves the picture by whole
    /// pixels.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    [OverloadResolutionPriority(1)] // So that new(…) means a matrix, and not a long.
    public void Draw(Picture picture, in Matrix3x2F64 transform) => DrawPicture(picture, transform, 0);

    /// <summary>Draws a picture that you do not trust, such as a page of the web, with a limit for the work of a frame.</summary>
    /// <param name="picture">The picture, as for <see cref="Draw(Picture, in Matrix3x2F64)"/>.</param>
    /// <param name="maxWork">
    /// How much work a frame may do for this picture, at least 1. The unit is a pixel that is filled once with one color. So <c>4000L * width * height</c>, with the
    /// size of the target in pixels, is as much as if everything was filled 4,000 times, and more than normal pages need.
    /// </param>
    /// <inheritdoc cref="Draw(Picture, long, in Matrix3x2F64)" path="/remarks" />
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxWork"/> is less than 1.</exception>
    public void Draw(Picture picture, long maxWork) => Draw(picture, maxWork, Matrix3x2F64.Identity);

    /// <summary>Draws a picture that you do not trust, such as a page of the web, with a limit for the work of a frame.</summary>
    /// <param name="picture">The picture, as for <see cref="Draw(Picture, in Matrix3x2F64)"/>.</param>
    /// <param name="maxWork">
    /// How much work a frame may do for this picture, at least 1. The unit is a pixel that is filled once with one color. So <c>4000L * width * height</c>, with the
    /// size of the target in pixels, is as much as if everything was filled 4,000 times, and more than normal pages need.
    /// </param>
    /// <param name="transform">The matrix from the space of that picture to the one of this picture.</param>
    /// <remarks>
    /// <para>
    /// Everything has a price in this unit, whatever a renderer still has from the last frame: a command or a glyph costs about 8,000, and a pixel of a gradient 16. The
    /// first command that does not fit and all after it are omitted, also in layers and in other pictures. A picture that is used as an image or in a filter is
    /// complete or missing, and so is a layer whose <see cref="LayerOptions.BlendMode"/> changes what is around it. Then <see cref="RenderResult.OmittedBy"/> has
    /// <see cref="RenderLimitKinds.Work"/>.
    /// </para>
    /// <para>
    /// The limit is only for this picture: what is drawn after it is always there. If the picture draws others with a limit, each of them gets the smaller one of
    /// its limit and of what is left of this one. With a GPU, without one and for each <see cref="RenderOptions.Area"/>, the same commands are missing.
    /// </para>
    /// <para>
    /// A <see cref="Backdrop"/> of the picture also pays for what pictures with a limit have drawn below it, because a renderer can paint it again. What the program
    /// itself draws there is not counted. In a layer of its own, the backdrops of the picture only see the picture, as those of a frame of another site must.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxWork"/> is less than 1.</exception>
    public void Draw(Picture picture, long maxWork, in Matrix3x2F64 transform)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWork, 1);
        DrawPicture(picture, transform, maxWork);
    }

    private void DrawPicture(Picture picture, in Matrix3x2F64 transform, long maxWork)
    {
        ArgumentNullException.ThrowIfNull(picture);
        _effects |= picture.Depth < Picture.MaxDepth ? picture.Effects & PictureEffects.LacksPicture : PictureEffects.LacksPicture;
        if (picture.Depth > 0 && picture.Depth < Picture.MaxDepth
            && (TryAddGlyphBounds(transform.TransformBounds(picture.Bounds), transform.TransformBounds(picture.OuterBounds)) || CanReachOut(picture.Effects, transform)))
        {
            _commands.Add(new(AddObject(picture), maxWork, AddTransform(transform), _clip));
            _depth = Math.Max(_depth, picture.Depth + 1);
            _effects |= picture.Effects;
            if (maxWork > 0)
            {
                _effects |= PictureEffects.HasLimits | ((picture.Effects & PictureEffects.HasBackdrop) != 0 ? PictureEffects.HasLimitedBackdrop : PictureEffects.None);
            }
            _clipReach = ClipReach.Union(_clipReach, picture.ClipReach.Transform(transform));
            _hasImages |= picture.HasImages;
            _hasLiveImages |= picture.HasLiveImages;
        }
    }

    /// <summary>Makes a picture of everything recorded, and starts again with nothing.</summary>
    /// <returns>The picture. All open scopes end with it.</returns>
    public Picture Finish()
    {
        EndLayers(0);
        var isEmpty = IsEmpty;
        var picture = isEmpty && (_effects & PictureEffects.LacksPicture) == 0 ? Picture.Empty
            : new Picture(Content, _bounds, OuterBounds, isEmpty ? 0 : Math.Max(_depth, 1), _marks?.Finish(_commands.AsSpan()));
        Clear();
        return picture;
    }

    /// <summary>Draws what was recorded into a new bitmap, without a GPU. A unit is a pixel. The recorder keeps its content.</summary>
    /// <inheritdoc cref="Picture.ToBitmap(Size32, in RenderOptions)" path="/remarks" />
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the recorder.</exception>
    /// <exception cref="NotSupportedException">The recorder has an image that only a GPU can read, without a fallback.</exception>
    public Bitmap ToBitmap(Size32 size) => ToBitmap(size, default);

    /// <summary>Draws what was recorded into a new bitmap, without a GPU. The recorder keeps its content.</summary>
    /// <inheritdoc cref="Picture.ToBitmap(Size32, in RenderOptions)" path="/remarks" />
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the recorder.</exception>
    /// <exception cref="NotSupportedException">The recorder has an image that only a GPU can read, without a fallback.</exception>
    public Bitmap ToBitmap(Size32 size, in RenderOptions options) => ToBitmap(size, options, out _);

    /// <summary>Draws what was recorded into a new bitmap, without a GPU, and says whether everything is in it. The recorder keeps its content.</summary>
    /// <inheritdoc cref="Picture.ToBitmap(Size32, in RenderOptions)" path="/remarks" />
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale.</param>
    /// <param name="result">Gets whether everything was drawn, and with full quality, or which limits were reached.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the recorder.</exception>
    /// <exception cref="NotSupportedException">The recorder has an image that only a GPU can read, without a fallback.</exception>
    public Bitmap ToBitmap(Size32 size, in RenderOptions options, out RenderResult result) => BitmapRenderer.Draw(Content, size, options, options.GetSlots(this), out result);

    /// <summary>Forgets everything recorded, and starts again with nothing. The memory stays for the next picture.</summary>
    public void Clear()
    {
        _commands.Clear();
        _marks?.Clear();
        _numbers.Clear();
        _transforms.Clear();
        _clips.Clear();
        _strokes.Clear();
        _objects.Clear();
        CopiedPaths.RemoveFrom(0);
        CopiedRuns.RemoveFrom(0);
        _bounds = default;
        _glyphBounds = default;
        _clipReach = default;
        _depth = 0;
        _effects = PictureEffects.None;
        _hasImages = false;
        _hasLiveImages = false;
        _clip = 0;
        _source = -1;
        _layers.RemoveFrom(0);
        _openLayers.Clear();
        _openPlanes.Clear();
        _openSpaces.Clear();
        _openSpaceChildren.Clear();
        _openSpaceRunClips.Clear();
        _spaceClipIds.Clear();
        _spaceClipMap.Clear();
        (_layer, _lastLayer, _firstClip) = (0, 0, 0);
        _ended?.Clear();
        _recording++;
    }

    private bool TryAddStrokeBounds(RectF64 shape, double reach, in Stroke stroke, in Paint paint, in Matrix3x2F64 transform)
        => stroke.Width > 0 && shape.Left <= shape.Right && shape.Top <= shape.Bottom && TryAddBounds(shape.Inflate(reach), paint, transform);

    private bool TryAddBounds(RectF64 shape, in Paint paint, in Matrix3x2F64 transform) => paint.IsVisible && TryAddBounds(transform.TransformBounds(shape));

    // Returns whether something of the shape can be seen.
    private bool TryAddBounds(RectF64 bounds)
    {
        if (!bounds.IsFinite)
        {
            return false;
        }
        bounds = RectF64.Intersect(bounds, GetClipBounds());
        if (bounds.IsEmpty)
        {
            return false;
        }
        _bounds = RectF64.Union(_bounds, bounds);
        return true;
    }

    // Draws something transparent in an area, for a matrix that also gives a color to pixels that have none. So the bounds of the picture, the comparison of
    // two frames and the renderers need no rule for it: the matrix only changes what is drawn.
    private void AddTransparent(RectF64 area)
    {
        area = RectF64.Intersect(area, s_farthest);
        if (TryAddBounds(area))
        {
            Add(PictureCommandKind.Rect, AddNumbers(area), 0, default(Color), Matrix3x2F64.Identity);
        }
    }

    // The same for something with glyphs, which can also be seen a little outside of its bounds.
    private bool TryAddGlyphBounds(RectF64 bounds, RectF64 outerBounds)
    {
        if (!outerBounds.IsFinite)
        {
            return false;
        }
        var clip = GetClipBounds();
        outerBounds = RectF64.Intersect(outerBounds, clip);
        if (outerBounds.IsEmpty)
        {
            return false;
        }
        _bounds = RectF64.Union(_bounds, RectF64.Intersect(bounds, clip));
        _glyphBounds = RectF64.Union(_glyphBounds, outerBounds);
        return true;
    }

    private bool TryAddGlyphBounds(RectF64 bounds, double size, in Matrix3x2F64 transform)
    {
        // Nobody knows the size of a pixel here. But a renderer changes less than two pixels, and text that can be read is larger than that.
        // The size of the run says nothing about a source with another square, such as icons of 24 units. There, the bounds do.
        var room = Math.Max(size, Math.Min(bounds.Width, bounds.Height));
        return !bounds.IsEmpty && TryAddGlyphBounds(transform.TransformBounds(bounds), transform.TransformBounds(bounds.Inflate(room)));
    }

    private void AddGlyphs(PictureCommandKind kind, int shape, in Paint paint, in GlyphOptions options, in Matrix3x2F64 transform)
    {
        Add(kind, shape, 0, paint, transform);
        if (options != default)
        {
            ref var command = ref _commands.UnsafeGetRefAt(_commands.Count - 1);
            command = command.WithGlyphOptions(options);
        }
    }

    private void Add(PictureCommandKind kind, int shape, int stroke, in Paint paint, in Matrix3x2F64 transform, FillRule fillRule = FillRule.NonZero)
    {
        _depth = Math.Max(_depth, 1);
        var matrix = AddTransform(transform);
        if (paint.Source is null)
        {
            _commands.Add(new(kind, fillRule, shape, stroke, matrix, _clip, paint.Color));
        }
        else
        {
            _commands.Add(new(kind, fillRule, shape, stroke, matrix, _clip, AddSource(paint.Source), paint.Color.A));
            _effects |= paint.Source is Gradient ? PictureEffects.HasSlowChanges : PictureEffects.None;
        }
    }

    private PictureCommandKind AddRoundedRect(in RoundedRectF64 rect, out int shape)
    {
        if (rect.IsRect)
        {
            shape = AddNumbers(rect.Rect);
            return PictureCommandKind.Rect;
        }

        shape = AddNumbers(rect.Rect);
        AddSize(rect.TopLeftRadius);
        if (rect.HasUniformRadius)
        {
            return PictureCommandKind.UniformRoundedRect;
        }
        AddSize(rect.TopRightRadius);
        AddSize(rect.BottomRightRadius);
        AddSize(rect.BottomLeftRadius);
        return PictureCommandKind.RoundedRect;
    }

    private void AddSize(SizeF64 size) => AddNumbers([size.Width, size.Height]);

    private int AddNumbers(RectF64 rect) => AddNumbers([rect.Left, rect.Top, rect.Right, rect.Bottom]);

    private int AddNumbers(ReadOnlySpan<double> numbers)
    {
        var index = _numbers.Count;
        _numbers.UnsafeSetCount(index + numbers.Length);
        numbers.CopyTo(_numbers.AsSpan()[index..]);
        return index;
    }

    // Shapes that follow each other often share their matrix, their stroke or their path.
    private int AddTransform(in Matrix3x2F64 transform)
    {
        if (transform.IsIdentity)
        {
            return 0;
        }
        var count = _transforms.Count;
        if (count == 0 || _transforms[count - 1] != transform)
        {
            _transforms.AddByRef(transform);
        }
        return _transforms.Count;
    }

    private int AddStroke(in Stroke stroke)
    {
        var count = _strokes.Count;
        if (count == 0 || _strokes[count - 1] != stroke)
        {
            _strokes.AddByRef(stroke);
        }
        return _strokes.Count;
    }

    // Paths can be between the sources.
    private int AddSource(PaintSource source)
    {
        if (_source < 0 || !ReferenceEquals(_objects[_source], source))
        {
            _source = AddObject(source);
            if (source is ImagePattern pattern)
            {
                _hasImages = true;
                _hasLiveImages |= pattern.Image.IsLive;
            }
        }
        return _source;
    }

    private int AddObject(object value)
    {
        var count = _objects.Count;
        if (count == 0 || !ReferenceEquals(_objects[count - 1], value))
        {
            _objects.Add(value);
        }
        return _objects.Count - 1;
    }
}
