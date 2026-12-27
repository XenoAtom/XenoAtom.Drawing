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
/// <b>Frames that are not shown</b> are no problem: do not call <see cref="EndFrame()"/> for them, and their changes come again with the next one.
/// </para>
/// <para>
/// One thread at a time can use a history. It keeps the picture of the last <c>Update</c> alive, or the recorder with the objects that were in it, and what
/// each <see cref="ImageSlot"/> showed.
/// </para>
/// </remarks>
/// <example>
/// A frame of a window that changes little:
/// <code>
/// history.Update(recorder, options);
/// if (!history.HasChanges(size))
/// {
///     return; // The window already shows this
/// }
/// int age = AcquireImage(); // For example Swapchain.ImageAge of XenoAtom.Graphics
/// PixelArea area = history.GetArea(size, age);
/// RenderResult result = DrawAndPresent(recorder, options, area);
/// history.EndFrame(result);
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
    private bool _hasGivenArea; // Whether GetArea was called for the frame that has not ended yet
    private bool _lacksSomething; // Whether something is missing in a frame since the last one that was drawn completely

    // What the last call of Update had: a picture, or a copy of a recorder.
    private readonly PictureComparer _comparer = new();
    private readonly PictureCopy _copy = new();
    private Picture? _picture;
    private PictureRecorder? _recorder;
    private RenderOptions _options;
    private bool _hasContent;
    private bool _isCut; // Whether the last frame lacks something because of a limit for the work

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
    /// <b>Keep the objects.</b> A <see cref="GlyphRun"/>, an image or a gradient is only the same if it is the same object. A new one with the same content is
    /// drawn again. Paths are compared by their points, unless they are the same object, for up to a million points in a frame: the paths after them count as
    /// changed. Two pictures at the same place are compared with each other, so only what differs in them counts.
    /// </para>
    /// <para>
    /// <b>Images.</b> Of a <see cref="WritableBitmap"/>, only the pixels that were written count. Of an <see cref="ImageSlot"/>, these are what its content
    /// had and what it has now. An image whose changes nobody knows, such as a texture of the application, always counts as changed.
    /// </para>
    /// <para>
    /// Everything counts as changed in the first call, and when one of the options is another one, also the matrix. Only
    /// <see cref="RenderOptions.Area"/> does not count.
    /// </para>
    /// </remarks>
    /// <param name="picture">What the next frame shows.</param>
    /// <param name="options">The options that the renderer gets for it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="picture"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture.</exception>
    public void Update(Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        Compare(picture.Content, options);
        _copy.Clear();
        (_picture, _recorder) = (picture, null);
    }

    /// <summary>Compares what is in a recorder with the content of the last call, and adds the pixels that can differ.</summary>
    /// <inheritdoc cref="Update(Picture, in RenderOptions)" path="/remarks" />
    /// <param name="recorder">What the next frame shows. It is copied, so the recorder can be cleared and used again after this call.</param>
    /// <param name="options">The options that the renderer gets for it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="recorder"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="RenderOptions.ContinuesTarget"/> is set.</exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the recorder.</exception>
    public void Update(PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        var content = recorder.Content;
        Compare(content, options);
        (_picture, _recorder) = (null, recorder);
        _copy.Set(content);
    }

    /// <summary>Gets whether the next frame differs from the last one. If not, the window already shows it, and there is nothing to draw.</summary>
    /// <remarks>
    /// <para>
    /// <b>No change is lost by this question.</b> Only <see cref="EndFrame()"/> says that the window has the changes. So a second call gives the same
    /// result, and what a hidden window does not draw comes with its next frame. <see cref="GetArea"/> directly after it gives the same area as
    /// without it.
    /// </para>
    /// <para>
    /// A program that always draws whole frames, without <see cref="GetArea"/>, calls this before it draws, and not between drawing and
    /// <see cref="EndFrame()"/>.
    /// </para>
    /// </remarks>
    /// <param name="size">The size of the window in pixels. If it is another one than that of the last frame, everything has changed.</param>
    /// <returns>Whether <see cref="GetArea"/> has pixels for an image with the last frame, whose age is 1.</returns>
    public bool HasChanges(Size32 size)
    {
        if (!_hasGivenArea)
        {
            // If the program draws whole frames, nobody else says that the next one has these changes.
            TakeChanges(size);
        }
        else if (size != _size)
        {
            // The program may now show a whole frame of this size. Then the size of the last area needs everything again.
            Invalidate();
        }
        return !GetChanges(size).Intersect(new Rect32(Point32.Zero, size)).IsEmpty;
    }

    /// <summary>Gets the pixels that have to be drawn again in an image, so that it has the next frame.</summary>
    /// <remarks>
    /// Draw what it gives, also after a second call for the same frame: <see cref="EndFrame()"/> counts the changes until the last call as shown.
    /// </remarks>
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
        TakeChanges(size);
        _hasGivenArea = true;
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
    /// <remarks>
    /// This is for a frame that has everything. If something can be missing, use <see cref="EndFrame(RenderResult)"/>. Otherwise it stays away until
    /// something changes at its place.
    /// </remarks>
    public void EndFrame()
    {
        (_lacksSomething, _isCut) = (_lacksSomething && !_changes.IsEverything, _isCut && !_changes.IsEverything);
        _frames[_nextFrame] = _changes.Union(_laterChanges);
        _nextFrame = (_nextFrame + 1) % _frames.Length;
        _frameCount = Math.Min(_frameCount + 1, _frames.Length);
        (_changes, _laterChanges) = (_laterChanges, PixelArea.Empty);
        _hasGivenArea = false;
    }

    /// <summary>Says that the frame is shown, as <see cref="EndFrame()"/>, and whether something is missing in it.</summary>
    /// <remarks>
    /// What is missing can come back without a change at its place. So after a frame without <see cref="RenderResult.IsComplete"/>, the next change draws
    /// everything again: something else can have left room for it. If <see cref="RenderResult.OmittedBy"/> has <see cref="RenderLimitKinds.Memory"/>, the next
    /// frame draws everything also without a change, as after <see cref="Invalidate"/>. If only <see cref="RenderResult.ReducedBy"/> has it, the next change
    /// draws everything, because a part of an image could look different from the rest. With <see cref="RenderLimitKinds.Work"/>, what is left out can be anywhere
    /// in the window. So if the frame has only drawn an area, the next one draws everything once, also without a change. After such a frame, also a change that
    /// nobody sees draws everything: with another price, something else can fit.
    /// </remarks>
    /// <param name="result">What the renderer returned for the frame.</param>
    public void EndFrame(RenderResult result)
    {
        var isCut = (result.OmittedBy & RenderLimitKinds.Work) != 0;
        var isOldAround = isCut && !_changes.IsEverything;
        EndFrame();
        _isCut = isCut;
        _lacksSomething |= !result.IsComplete || (result.ReducedBy & RenderLimitKinds.Memory) != 0;
        if (isOldAround || (result.OmittedBy & RenderLimitKinds.Memory) != 0)
        {
            Invalidate();
        }
    }

    /// <summary>Gets what the slots of a picture showed in the last call of <c>Update</c>, or null if this had another one.</summary>
    /// <param name="source">The picture or the recorder that is drawn.</param>
    internal FrameSlots? GetSlots(object source) => source == _picture || source == _recorder ? _comparer.Slots : null;

    // Says that the next frame has all changes until now.
    private void TakeChanges(Size32 size)
    {
        var changes = GetChanges(size);
        if (_lacksSomething && !changes.Intersect(new Rect32(Point32.Zero, size)).IsEmpty)
        {
            changes = PixelArea.Everything;
        }
        (_changes, _laterChanges, _size) = (changes, PixelArea.Empty, size);
    }

    private PixelArea GetChanges(Size32 size) => size == _size ? _changes.Union(_laterChanges) : PixelArea.Everything;

    private void Compare(in PictureContent content, in RenderOptions options)
    {
        options.CheckFrame();
        // If an exception ends the comparison, nobody knows what has changed.
        var laterChanges = _laterChanges;
        _laterChanges = PixelArea.Everything;
        (var last, _picture, _recorder) = (_picture, null, null); // Nor what the slots show
        if (_hasContent && options.HasSameLook(_options))
        {
            var before = last is null ? _copy.Content : last.Content;
            var changes = _comparer.Compare(before, content, options.Transform);

            // What nobody sees has a price too. With another one, something else fits.
            _laterChanges = !_isCut || _comparer.HasSameWork(before, content) ? laterChanges.Union(changes) : PixelArea.Everything;
        }
        else
        {
            // Everything has changed. But the frame shows what the images have now, and the next one only draws again what changes after it.
            _comparer.Read(content);
        }
        (_options, _hasContent) = (options with { History = null }, true);
    }
}
