// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Knows which pixels of a window have changed in the last frames, so that a frame only draws these again.</summary>
/// <remarks>
/// <para>
/// A window has several images that are shown in turns, and each of them still has the frame of its last turn. So it needs what has changed since
/// then, and not only the changes of this frame. <see cref="GetArea"/> gives this for the age of an image.
/// </para>
/// <para>
/// <b>Each target needs its own history,</b> or each window with its images. For a target that keeps its pixels, such as a texture, the age is
/// always 1.
/// </para>
/// <para>
/// <b>Frames that are not shown</b> are no problem: do not call <see cref="EndFrame"/> for them, and their changes come again with the next one.
/// </para>
/// <para>One thread at a time can use a history. It keeps the picture of the last <c>Update</c> alive, or the objects that were in the recorder.</para>
/// </remarks>
/// <example>
/// A frame of a window that changes little:
/// <code>
/// history.Update(recorder, options);
/// if (history.GetArea(size, 1).IsEmpty)
/// {
///     return; // The window already shows this
/// }
/// int age = AcquireImage(); // For example Swapchain.ImageAge of XenoAtom.Graphics
/// PixelArea area = history.GetArea(size, age);
/// DrawAndPresent(recorder, options, area);
/// history.EndFrame();
/// </code>
/// </example>
public sealed class RedrawHistory
{
    /// <summary>The age of the oldest image that does not need everything. A window rarely has more than four images.</summary>
    internal const int MaxAge = 8;

    // What was drawn in the last frames, the newest at the index before _nextFrame.
    private readonly PixelArea[] _frames = new PixelArea[MaxAge - 1];
    private int _nextFrame;
    private int _frameCount;

    // What has changed since the last frame that was shown: until the last call of GetArea, and after it. Nobody has drawn the later part yet.
    private PixelArea _changes = PixelArea.Everything;
    private PixelArea _laterChanges = PixelArea.Empty;
    private Size32 _size;

    // What the last call of Update had: a picture, or a copy of a recorder.
    private readonly PictureComparer _comparer = new();
    private readonly PictureCopy _copy = new();
    private Picture? _picture;
    private RenderOptions _options;
    private bool _hasContent;

    /// <summary>Adds pixels that have changed.</summary>
    /// <remarks>
    /// Use it for what <see cref="Update(Picture, in RenderOptions)"/> cannot see, or instead of it if the program knows its changes. If a window has
    /// lost its pixels, call <see cref="Invalidate"/>.
    /// </remarks>
    /// <param name="area">The pixels, such as a <see cref="Rect32"/>.</param>
    public void Add(in PixelArea area) => _laterChanges = _laterChanges.Union(area);

    /// <summary>Makes the next frame a complete one, also if its picture is the same as before. All images are then drawn completely once.</summary>
    /// <remarks>
    /// A history does not see that a window has lost its pixels. So call this after its images were replaced, by a resize or with a new swapchain,
    /// also if they have the same size as before. And call it when the system asks for the pixels again, as Windows does with <c>WM_PAINT</c>.
    /// </remarks>
    public void Invalidate() => Add(PixelArea.Everything);

    /// <summary>Compares a picture with the one of the last call, and adds the pixels that can differ.</summary>
    /// <remarks>
    /// <para>
    /// <b>The picture must be everything that the frame shows.</b> If a frame has several pictures, draw them into one with
    /// <see cref="PictureRecorder.Draw(Picture)"/>. With a call for each of them, the second one would be compared with the first one, and pixels would
    /// be missing.
    /// </para>
    /// <para>
    /// <b>Keep the objects.</b> A <see cref="Picture"/>, a <see cref="GeometryPath"/>, a <see cref="GlyphRun"/>, an image or a gradient is only the same if
    /// it is the same object. A new one with the same content is drawn again. Two pictures at the same place are compared with each other, so only what
    /// differs in them counts.
    /// </para>
    /// <para>
    /// <b>Images.</b> Of a <see cref="WritableBitmap"/>, only the pixels that were written count. An image whose changes nobody knows, such as a texture
    /// of the application, always counts as changed.
    /// </para>
    /// <para>Everything counts as changed in the first call, and when one of the options is another one, also the matrix.</para>
    /// </remarks>
    /// <param name="picture">What the next frame shows.</param>
    /// <param name="options">The options that the renderer gets for it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture.</exception>
    public void Update(Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Compare(picture.Content, options);
        _copy.Clear();
        _picture = picture;
    }

    /// <summary>Compares what is in a recorder with the content of the last call, and adds the pixels that can differ.</summary>
    /// <inheritdoc cref="Update(Picture, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What the next frame shows. It is copied, so the recorder can be cleared and used again after this call.</param>
    /// <param name="options">The options that the renderer gets for it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the recorder.</exception>
    public void Update(PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        var content = recorder.Content;
        Compare(content, options);
        _picture = null;
        _copy.Set(content);
    }

    /// <summary>Gets the pixels that have to be drawn again in an image, so that it has the next frame.</summary>
    /// <param name="size">The size of the image. If it is another one than in the last call, everything has to be drawn.</param>
    /// <param name="age">
    /// How many frames ago the image was shown: 1 for the last frame, or 0 if nobody knows what is in it. This is <c>Swapchain.ImageAge</c> of
    /// XenoAtom.Graphics.
    /// </param>
    /// <returns>
    /// The pixels, which are all in the image. It is empty if the image already has the next frame. It is <see cref="PixelArea.Everything"/> if all pixels
    /// have to be drawn, also for an age of 0 or below, and for one that is older than this history.
    /// </returns>
    public PixelArea GetArea(Size32 size, int age)
    {
        if (size != _size)
        {
            _size = size;
            _changes = PixelArea.Everything;
        }
        _changes = _changes.Union(_laterChanges);
        _laterChanges = PixelArea.Empty;
        if (age < 1 || age > _frameCount + 1)
        {
            return PixelArea.Everything;
        }

        var area = _changes;
        for (var i = 1; i < age; i++)
        {
            area = area.Union(_frames[(_nextFrame - i + _frames.Length) % _frames.Length]);
        }
        var target = new Rect32(Point32.Zero, size);
        area = area.Intersect(target);
        return area.Count == 1 && area[0] == target ? PixelArea.Everything : area;
    }

    /// <summary>
    /// Says that the frame is shown, or that the target has it. Call it once for each frame, after the renderer has drawn the area of
    /// <see cref="GetArea"/>, and never for a frame that was not presented.
    /// </summary>
    public void EndFrame()
    {
        _frames[_nextFrame] = _changes.Union(_laterChanges);
        _nextFrame = (_nextFrame + 1) % _frames.Length;
        _frameCount = Math.Min(_frameCount + 1, _frames.Length);
        (_changes, _laterChanges) = (_laterChanges, PixelArea.Empty);
    }

    private void Compare(in PictureContent content, in RenderOptions options)
    {
        // If an exception ends the comparison, nobody knows what has changed.
        var laterChanges = _laterChanges;
        _laterChanges = PixelArea.Everything;
        var changes = _hasContent && options.HasSameLook(_options)
            ? _comparer.Compare(_picture is null ? _copy.Content : _picture.Content, content, options.Transform)
            : PixelArea.Everything;
        _laterChanges = laterChanges.Union(changes);
        (_options, _hasContent) = (options, true);
    }
}
