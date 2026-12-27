// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing;

/// <summary>A drawing that was recorded: shapes, paths, images, clips and other pictures. It never changes, and all threads can use it.</summary>
/// <remarks>
/// <para>
/// A <see cref="PictureRecorder"/> makes it. It has no size and no resolution: except for its images, it is drawn sharp at any scale.
/// </para>
/// <para>
/// But the pixels of an image in it can change, if it is a <see cref="WritableBitmap"/> or another <see cref="ImageSource"/> that is not a
/// <see cref="Bitmap"/>. They are the ones that it has when a renderer draws the picture.
/// </para>
/// <para>
/// Make one picture of what stays the same and moves together, such as the rows of a list that scrolls, and draw it into the picture of the
/// frame. Then it is recorded only once. A renderer keeps the data of paths for the next frames, and finds it again by the
/// <see cref="GeometryPath"/> object, which a picture keeps.
/// </para>
/// </remarks>
[DebuggerDisplay("{_commands.Length} commands, Bounds = {Bounds}")]
public sealed partial class Picture
{
    /// <summary>
    /// Gets how deep pictures can be in each other: a picture of shapes only has a depth of 1. Deeper ones are not drawn.
    /// </summary>
    public static int MaxDepth => 64;

    private readonly PictureCommand[] _commands;
    private readonly double[] _numbers;
    private readonly Matrix3x2F64[] _transforms;
    private readonly PictureClip[] _clips;
    private readonly Stroke[] _strokes;
    private readonly object[] _objects;
    private readonly PictureLayers? _layers;

    internal Picture(in PictureContent content, RectF64 bounds, RectF64 outerBounds, int depth, PictureMark[]? marks)
    {
        _commands = content.Commands.ToArray();
        _numbers = content.Numbers.ToArray();
        _transforms = content.Transforms.ToArray();
        _clips = content.Clips.ToArray();
        _strokes = content.Strokes.ToArray();
        _objects = content.Objects.ToArray();
        _layers = content.Layers is { Layers.Count: > 0 } layers ? layers.Copy() : null;
        if (content.Paths is { Count: > 0 } paths)
        {
            AddPaths(ref _objects, paths);
        }
        if (content.Layers?.Runs is { Count: > 0 } runs)
        {
            AddRuns(ref _objects, runs);
        }
        // Only a marked picture needs a place for the table. No command refers to it.
        if (marks is not null)
        {
            Array.Resize(ref _objects, _objects.Length + 1);
            _objects[^1] = marks;
        }
        Effects = content.Effects;
        HasImages = content.HasImages;
        HasLiveImages = content.HasLiveImages;
        Bounds = bounds;
        OuterBounds = outerBounds;
        ClipReach = content.ClipReach;
        Depth = depth;
    }

    // Makes an object of each path that the recorder has copied, so that a renderer finds its tiles in the next frame.
    private void AddPaths(ref object[] objects, PicturePaths paths)
    {
        var count = objects.Length;
        Array.Resize(ref objects, count + paths.Count);
        for (var i = 0; i < paths.Count; i++)
        {
            objects[count + i] = new GeometryPath(paths.GetVerbs(i).ToArray(), paths.GetPoints(i).ToArray());
        }
        SetPaths(_commands, _clips);
        if (_layers is not null)
        {
            SetPaths(_layers.Commands.AsSpan(), _layers.Clips.AsSpan());
        }

        void SetPaths(Span<PictureCommand> commands, Span<PictureClip> clips)
        {
            foreach (ref var command in commands)
            {
                if (command.Kind == PictureCommandKind.PathCopy)
                {
                    command = command.WithObject(count + command.Shape);
                }
            }
            foreach (ref var clip in clips)
            {
                if (clip.ShapeKind == PictureCommandKind.PathCopy)
                {
                    clip = clip.WithPath(count + clip.Shape);
                }
                else if (clip.ShapeKind == PictureCommandKind.Paths)
                {
                    foreach (ref var path in MemoryMarshal.Cast<double, (double Shape, double Kind, double FillRule, double Transform)>(_numbers.AsSpan(clip.Shape + 1, (int)_numbers[clip.Shape] * 4)))
                    {
                        path = path.Kind == (int)PictureCommandKind.PathCopy ? path with { Shape = count + path.Shape, Kind = (int)PictureCommandKind.Path } : path;
                    }
                }
            }
        }
    }

    // Makes an object of the glyphs that the recorder has copied, so that a renderer finds their images in the next frame.
    private void AddRuns(ref object[] objects, PictureRuns runs)
    {
        var count = objects.Length;
        Array.Resize(ref objects, count + runs.Count);
        for (var i = 0; i < runs.Count; i++)
        {
            var span = runs[i].Span;
            objects[count + i] = new GlyphRun(span.Source, span.Size, span.Glyphs, span.Positions, span.Rotations) { IsVertical = span.IsVertical };
        }
        SetRuns(_commands);
        SetRuns(_layers is null ? [] : _layers.Commands.AsSpan());

        void SetRuns(Span<PictureCommand> commands)
        {
            foreach (ref var command in commands)
            {
                if (command.Kind == PictureCommandKind.GlyphsCopy)
                {
                    command = command.WithObject(count + command.Shape);
                }
            }
        }
    }

    private Picture() => (_commands, _numbers, _transforms, _clips, _strokes, _objects) = ([], [], [], [], [], []);

    /// <summary>Gets a picture that draws nothing.</summary>
    public static Picture Empty { get; } = new();

    /// <summary>Reads what the picture draws, in drawing order, without allocating.</summary>
    /// <returns>A reader before its first item. Call <see cref="PictureReader.MoveNext"/> to begin.</returns>
    public PictureReader Read() => new(this);

    internal ReadOnlySpan<PictureMark> Marks => _objects is [.., PictureMark[] marks] ? marks : [];

    /// <summary>
    /// Gets a rectangle that contains everything that is drawn. It can be larger than needed, for example for a stroke. Small text can go
    /// beyond it by about a pixel, because a renderer moves it to whole pixels. A layer can also hide what is below the picture and outside of this
    /// rectangle: see <see cref="LayerOptions.BlendMode"/>. A <see cref="ColorMatrix"/> that fills what is empty reaches to the end of its clip, and
    /// without a clip, the rectangle is huge.
    /// </summary>
    public RectF64 Bounds { get; private set; }

    /// <summary>
    /// Gets the bounds with room around the glyphs for what a renderer changes: their places, their heights, and the colors of a pixel, which
    /// lie side by side.
    /// </summary>
    internal RectF64 OuterBounds { get; private set; }

    /// <summary>Gets how far outside of <see cref="OuterBounds"/> pixels can change.</summary>
    internal ClipReach ClipReach { get; private set; }

    /// <summary>Gets a rectangle around all pixels that change, unless it <see cref="PictureEffects.ReachesOut"/>.</summary>
    /// <param name="matrix">Moves the picture to pixels.</param>
    internal RectF64 GetBoundsInPixels(in Matrix3x2F64 matrix) => Effects.GetPixels(ClipReach.GetPixels(OuterBounds, matrix));

    /// <summary>Gets whether nothing is drawn.</summary>
    public bool IsEmpty => _commands.Length == 0;

    /// <summary>
    /// Gets whether all nested pictures were kept while it was recorded. It is <see langword="false"/> if a picture was left out, here or in a nested picture,
    /// because it would be deeper than <see cref="MaxDepth"/>. A filter whose steps draw pictures counts as well.
    /// </summary>
    public bool IsComplete => (Effects & PictureEffects.LacksPicture) == 0;

    /// <summary>Gets how deep pictures are in each other, from 1 for one without others, or 0 if it is empty.</summary>
    internal int Depth { get; private set; }

    /// <summary>Gets what is in it, and what it does with the pixels below it.</summary>
    internal PictureEffects Effects { get; private set; }

    /// <summary>Gets whether it can have an image, also in a pattern or in another picture.</summary>
    internal bool HasImages { get; private set; }

    /// <summary>Gets whether it can have an image whose pixels change.</summary>
    internal bool HasLiveImages { get; private set; }

    /// <summary>Draws the picture into a new bitmap, without a GPU. A unit of the picture is a pixel.</summary>
    /// <inheritdoc cref="ToBitmap(Size32, in RenderOptions)" path="/remarks" />
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    public Bitmap ToBitmap(Size32 size) => ToBitmap(size, default);

    /// <summary>Draws the picture into a new bitmap, without a GPU.</summary>
    /// <remarks>
    /// The format is <see cref="BitmapFormat.Rgba8Srgb"/>. Where the picture draws nothing, the bitmap is transparent, and its alpha is
    /// <see cref="BitmapAlpha.Straight"/>, as a PNG has it. If all pixels are opaque, it is <see cref="BitmapAlpha.Opaque"/>. For another format,
    /// or for many frames, use a <see cref="BitmapRenderer"/>. A new bitmap is transparent outside of the <see cref="RenderOptions.Area"/>, and needs no
    /// <see cref="RenderOptions.Background"/> for it.
    /// </remarks>
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    public Bitmap ToBitmap(Size32 size, in RenderOptions options) => ToBitmap(size, options, out _);

    /// <summary>Draws the picture into a new bitmap, without a GPU, and says whether everything is in it.</summary>
    /// <inheritdoc cref="ToBitmap(Size32, in RenderOptions)" path="/remarks" />
    /// <param name="size">The size in pixels. Both sides must be at least 1.</param>
    /// <param name="options">How to draw it, such as its scale.</param>
    /// <param name="result">Gets whether everything was drawn, and with full quality, or which limits were reached.</param>
    /// <returns>The pixels from (0, 0) on. What is outside of them is cut off.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive in both directions.</exception>
    /// <exception cref="ArgumentException">One bitmap cannot have so many pixels or <see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes an image of the picture.</exception>
    /// <exception cref="NotSupportedException">The picture has an image that only a GPU can read, without a fallback.</exception>
    public Bitmap ToBitmap(Size32 size, in RenderOptions options, out RenderResult result) => BitmapRenderer.Draw(Content, size, options, options.GetSlots(this), out result);

    internal PictureContent Content
    {
        get
        {
            // Two returns, because one with a condition copies the whole content
            if (_cutOrWork is PictureCut cut)
            {
                return cut.GetContent(this);
            }
            return new()
            {
                Owner = this,
                Commands = _commands,
                Numbers = _numbers,
                Transforms = _transforms,
                Clips = _clips,
                Strokes = _strokes,
                Objects = _objects,
                Layers = _layers,
                Effects = Effects,
                ClipReach = ClipReach,
                HasImages = HasImages,
                HasLiveImages = HasLiveImages,
            };
        }
    }
}
