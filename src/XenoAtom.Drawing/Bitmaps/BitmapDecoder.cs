// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Decodes a file that can arrive in parts, and that can have several frames.</summary>
/// <remarks>
/// <para>
/// <see cref="IBitmapCodec.CreateDecoder"/> creates one. Call <see cref="Update"/> with each part of the file when it arrives.
/// <see cref="Decode(int, WritableBitmap, CancellationToken)"/> then writes what the file has so far into a bitmap of the caller. For a complete
/// file with one image, <see cref="Bitmap.Decode(ReadOnlySpan{byte})"/> is simpler.
/// </para>
/// <para>
/// Each frame is finished: what earlier frames leave, and how they are mixed, is done inside. The decoder has no clock. The caller decides when it
/// shows a frame, and how long a very short one lasts.
/// </para>
/// <para>
/// A decoder keeps a copy of the file, because each frame and each target can be asked for again. Only one thread at a time can use it. Dispose it
/// to give its memory back.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using BitmapDecoder decoder = BitmapCodecs.Png.CreateDecoder(new BitmapDecodeOptions { AllowIncomplete = true });
/// WritableBitmap? target = null;
/// byte[] part = new byte[16 * 1024];
/// int count;
/// do
/// {
///     count = upload.Read(part);
///     if (decoder.Update(part.AsSpan(0, count), isComplete: count == 0) != BitmapDecodeStatus.NeedsHeader)
///     {
///         target ??= decoder.CreateTarget();
///         BitmapDecodeResult result = decoder.Decode(0, target);
///     }
/// }
/// while (count > 0);
/// </code>
/// </example>
public abstract class BitmapDecoder : IDisposable
{
    /// <summary>Creates a decoder that has no data yet.</summary>
    /// <param name="options">What the caller wants, and its limits.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    protected BitmapDecoder(BitmapDecodeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
    }

    /// <summary>
    /// Gets what the caller wants, and its limits. The target of <see cref="Decode(int, WritableBitmap, CancellationToken)"/> has a format of its
    /// own, so <see cref="BitmapDecodeOptions.Format"/> only counts for <see cref="CreateTarget"/>.
    /// </summary>
    public BitmapDecodeOptions Options { get; }

    /// <summary>Takes the next part of the file, and finds out what is new. It does not decode the pixels.</summary>
    /// <param name="data">
    /// The bytes that follow those of the last call. There can be any number of them, also none. The decoder copies them, so the memory is yours
    /// again when the method returns.
    /// </param>
    /// <param name="isComplete">Whether nothing follows, also if the connection was lost. Until then, missing bytes are never a fault.</param>
    /// <exception cref="BitmapDecodeException">
    /// The file is damaged, has something that is not supported, or is over a limit. Each later call throws the same again.
    /// </exception>
    /// <exception cref="InvalidOperationException">The file is already complete.</exception>
    /// <exception cref="ObjectDisposedException">The decoder is disposed.</exception>
    public abstract BitmapDecodeStatus Update(ReadOnlySpan<byte> data, bool isComplete);

    /// <summary>Gets what the file says about its image, or <c>null</c> as long as its header has not arrived.</summary>
    public abstract BitmapInfo? Info { get; }

    /// <summary>
    /// Gets the size of the frames, which is the one that the target needs. It is the size of the upright image, or a smaller one if
    /// <see cref="BitmapDecodeOptions.MinSize"/> asks for less.
    /// </summary>
    /// <value>It is 0, 0 as long as <see cref="Info"/> is <c>null</c>.</value>
    public abstract Size32 DecodedSize { get; }

    /// <summary>Gets the number of frames that are known so far. The last one can still be incomplete.</summary>
    /// <value>
    /// It is 0 as long as <see cref="Info"/> is <c>null</c>. In an animated PNG, it can stay 0 for some time after that: its file can begin with an image
    /// for programs that know no animations, which is not a frame.
    /// </value>
    public abstract int FrameCount { get; }

    /// <summary>Gets how often an animation is played, where 0 means for ever.</summary>
    /// <value>It is <c>null</c> for an image that does not move, and as long as it is not known.</value>
    public abstract int? LoopCount { get; }

    /// <summary>Gets what is known about a frame.</summary>
    /// <param name="index">The number of the frame. The first one is 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such frame, or it has not arrived.</exception>
    public abstract BitmapFrameInfo GetFrame(int index);

    /// <summary>Writes a frame into a bitmap, as far as it has arrived.</summary>
    /// <param name="frame">The number of the frame. The first one is 0.</param>
    /// <param name="target">
    /// The bitmap to write into. It has <see cref="DecodedSize"/>, and any format. If the image can have transparent pixels and the format has an
    /// alpha, the bitmap must not be <see cref="BitmapAlpha.Opaque"/>. <see cref="CreateTarget"/> makes one that fits.
    /// </param>
    /// <param name="cancellationToken">Stops the work. What was written until then stays.</param>
    /// <returns>The area with pixels to show, the area that has changed, and whether more of the file could still change it.</returns>
    /// <remarks>
    /// <para>
    /// Use the same target again for a file that arrives in parts, and do not write into it yourself. The decoder then goes on where it was, and a
    /// renderer copies only the new rows to the GPU. With another target, it begins at the first row again.
    /// </para>
    /// <para>
    /// Nobody else can read the target while this method writes. So for an animation, use two targets in turns: one that is shown, and one for the
    /// next frame.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">There is no such frame, or it has not arrived.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException">The target has another size, or no alpha although the image can have one.</exception>
    /// <exception cref="BitmapDecodeException">
    /// The pixels are damaged, or end too early although the file is complete. Or the colors have a profile that is not supported. The options can
    /// allow each of these.
    /// </exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    /// <exception cref="InvalidOperationException">This thread already reads or writes the target.</exception>
    /// <exception cref="ObjectDisposedException">The decoder is disposed.</exception>
    public abstract BitmapDecodeResult Decode(int frame, WritableBitmap target, CancellationToken cancellationToken);

    /// <summary>Writes a frame into a bitmap, as far as it has arrived.</summary>
    /// <param name="frame">The number of the frame. The first one is 0.</param>
    /// <param name="target">The bitmap to write into. <see cref="CreateTarget"/> makes one that fits.</param>
    /// <returns>The area with pixels to show, the area that has changed, and whether more of the file could still change it.</returns>
    /// <inheritdoc cref="Decode(int, WritableBitmap, CancellationToken)" path="/remarks|/exception[not(@cref='T:System.OperationCanceledException')]" />
    public BitmapDecodeResult Decode(int frame, WritableBitmap target) => Decode(frame, target, CancellationToken.None);

    /// <summary>
    /// Creates a bitmap that fits: it has <see cref="DecodedSize"/>, the format of the options, and an alpha if the image can have one.
    /// </summary>
    /// <exception cref="InvalidOperationException">The header of the file has not arrived, so that <see cref="Info"/> is <c>null</c>.</exception>
    public WritableBitmap CreateTarget()
    {
        var info = Info ?? throw new InvalidOperationException("The header of the file has not arrived yet, so the size of the image is not known.");
        return new(DecodedSize, Options.Format, info.HasAlpha && Options.Format.HasAlpha ? BitmapAlpha.Straight : BitmapAlpha.Opaque);
    }

    /// <summary>Gives the memory of the decoder back, and forgets the file. The targets stay as they are.</summary>
    public abstract void Dispose();
}
