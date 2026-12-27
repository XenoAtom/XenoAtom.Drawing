// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>An image whose content can be replaced. The pictures that draw it stay the same.</summary>
/// <remarks>
/// <para>
/// Use it for an image that is shown while its file still arrives, for the frames of an animation, or for a small image until the large one is there. Record
/// the picture once, and give the slot another content whenever there is one. A <see cref="RedrawHistory"/> finds the pixels that change.
/// </para>
/// <para>
/// <b>Size.</b> The content can have any number of pixels. It is stretched to the <see cref="Size"/> of the slot, so the picture does not notice whether it is
/// the image itself, a smaller one, or a frame of a video.
/// </para>
/// <para>
/// <b>A part of the content.</b> With <see cref="SetContent(ImageSource?, Rect32)"/>, only an area of the content is shown, and no pixel outside of it has an
/// effect, also not at its border. This works where the image is drawn as a whole or with a <see cref="ImageOptions.Source"/>. An
/// <see cref="ImagePattern"/> and an image in nine parts draw nothing until all of the content is valid. To show such an image while it arrives, give the slot
/// a <see cref="WritableBitmap"/> that is transparent at first, without an area, and write the pixels into it.
/// </para>
/// <para>
/// <b>Threads.</b> Any thread can set the content at any time. A renderer reads it once for each frame, so a frame never shows two contents. When a frame only
/// draws an area, see <see cref="RenderOptions.History"/>.
/// </para>
/// <para>
/// <b>Lifetime.</b> The slot keeps its content alive until it gets another one, and a <see cref="RedrawHistory"/> keeps the ones that it has seen last. What was
/// recorded for a GPU still shows the old content, also if it is submitted later. For a texture of the application, the rules of its image stay the same.
/// </para>
/// <para>
/// <b>A slot in a slot</b> is allowed. If a slot contains itself, also through others, it draws nothing, and <see cref="RenderResult.OmittedBy"/> has
/// <see cref="RenderLimitKinds.Nesting"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var photo = new ImageSlot(new Size32(4000, 3000));
/// recorder.DrawImage(photo, new RectF64(0, 0, 400, 300));
/// photo.SetContent(thumbnail); // Later comes the photo itself
/// </code>
/// </example>
public sealed class ImageSlot : ImageSource
{
    private readonly Lock _lock = new();
    private SlotState _state = new(null, Rect32.Empty, 1);

    // Whether somebody has read the state. Until then, the next one replaces it with the same revision: nobody can have shown it.
    private bool _isSeen;

    /// <summary>Creates a slot without a content, which draws nothing.</summary>
    /// <param name="size">The width and the height for the pictures, at least one pixel. They never change.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not positive.</exception>
    public ImageSlot(Size32 size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        Size = size;
    }

    /// <inheritdoc />
    public override Size32 Size { get; }

    /// <summary>Gets what the slot shows. If it is <c>null</c>, it draws nothing.</summary>
    public ImageSource? Content
        => GetContent(out _);

    /// <summary>Reads the content and the part that can be shown at the same instant.</summary>
    /// <param name="validArea">The valid pixels in the content, empty if there are none.</param>
    /// <returns>The current image, or <see langword="null"/> for an empty slot.</returns>
    public ImageSource? GetContent(out Rect32 validArea)
    {
        lock (_lock)
        {
            validArea = _state.ValidArea;
            return _state.Content;
        }
    }

    /// <inheritdoc />
    /// <remarks>Nobody knows what the next content will be. A renderer looks at the content itself.</remarks>
    internal override bool IsOpaque => false;

    /// <inheritdoc />
    internal override ImageColors Colors => ImageColors.Extended;

    /// <summary>Shows another image from the next frame on.</summary>
    /// <param name="content">The image, or <c>null</c> to draw nothing. It can be the same again, which changes nothing.</param>
    public void SetContent(ImageSource? content) => Set(content, content is null ? Rect32.Empty : new(Point32.Zero, content.Size));

    /// <summary>Shows a part of an image from the next frame on.</summary>
    /// <param name="content">The image, or <c>null</c> to draw nothing.</param>
    /// <param name="validArea">
    /// The pixels of the content that can be shown, such as <see cref="BitmapDecodeResult.Available"/>. The rest of the slot is transparent. An empty area draws
    /// nothing.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">The area is not completely in the content, or it has pixels and there is no content.</exception>
    public void SetContent(ImageSource? content, Rect32 validArea)
    {
        if (validArea.IsEmpty)
        {
            validArea = Rect32.Empty;
        }
        else if (content is null || !new Rect32(Point32.Zero, content.Size).Contains(validArea))
        {
            throw new ArgumentOutOfRangeException(nameof(validArea), validArea, content is null ? "Without a content, the area must be empty." : $"The area has to be in the content of {content.Size.Width} × {content.Size.Height} pixels.");
        }
        Set(content, validArea);
    }

    /// <inheritdoc />
    public override string ToString() => $"{nameof(ImageSlot)} {Size.Width} × {Size.Height}, {Describe(Content)}";

    // Of a slot not what is in it, because that can be this one.
    private static string? Describe(ImageSource? content) => content switch
    {
        null => "empty",
        ImageSlot => $"{nameof(ImageSlot)} {content.Size.Width} × {content.Size.Height}",
        _ => content.ToString(),
    };

    /// <inheritdoc />
    internal override bool IsSlot => true;

    /// <inheritdoc />
    internal override SlotState ReadSlot()
    {
        lock (_lock)
        {
            _isSeen = true;
            return _state;
        }
    }

    private void Set(ImageSource? content, Rect32 validArea)
    {
        lock (_lock)
        {
            if (content == _state.Content && validArea == _state.ValidArea)
            {
                return;
            }
            _state = new(content, validArea, _state.Revision + (_isSeen ? 1 : 0));
            _isSeen = false;
        }
    }
}

/// <summary>What a slot shows at a moment.</summary>
/// <param name="content">The image, or null.</param>
/// <param name="validArea">The pixels of it that can be shown.</param>
/// <param name="revision">
/// A number that grows with each change after somebody has read the slot, beginning with 1. If it has grown by one, nobody has seen anything between the two states.
/// </param>
internal readonly struct SlotState(ImageSource? content, Rect32 validArea, long revision)
{
    public readonly ImageSource? Content = content;
    public readonly Rect32 ValidArea = validArea;
    public readonly long Revision = revision;
}
