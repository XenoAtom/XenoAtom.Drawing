// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using XenoAtom.Drawing.Codecs;

namespace XenoAtom.Drawing;

/// <summary>Reads the files of one image format, and can also write them.</summary>
/// <remarks>
/// <para>
/// Those of <see cref="BitmapCodecs"/> are always there. To add a format such as TIFF, implement this interface and pass it to <see cref="BitmapCodecs.Register"/>.
/// Then all methods of <see cref="Bitmap"/> that load, decode or save know it.
/// </para>
/// <para>
/// The files come from strangers. A codec has to survive any bytes: it throws a <see cref="BitmapDecodeException"/>, in a time and with a memory
/// that fit the size of the file and the image. Many threads can call the same codec at the same time.
/// </para>
/// <para>Later versions can add members to this interface. They have a body, so a codec of today still compiles and works.</para>
/// </remarks>
public interface IBitmapCodec
{
    /// <summary>Gets the name of the format for a person, such as <c>PNG</c>.</summary>
    string Name { get; }

    /// <summary>Gets the extensions of its files with their dot, such as <c>.jpg</c> and <c>.jpeg</c>. The case does not matter.</summary>
    IReadOnlyList<string> FileExtensions { get; }

    /// <summary>Finds out from the first bytes whether a file has this format.</summary>
    /// <param name="header">The first bytes of the file: 64 of them, or all if it has fewer.</param>
    bool CanDecode(ReadOnlySpan<byte> header);

    /// <summary>Reads what a file says about its image, without decoding the pixels.</summary>
    /// <param name="data">The file, or its start.</param>
    /// <param name="info">The result.</param>
    /// <returns>
    /// <c>false</c> if the data ends before everything is known. The caller then calls again with more, or finds that the file is damaged.
    /// </returns>
    /// <exception cref="BitmapDecodeException">The file is damaged, or has something that the codec does not support.</exception>
    bool TryReadInfo(ReadOnlySpan<byte> data, [NotNullWhen(true)] out BitmapInfo? info);

    /// <summary>Decodes the pixels.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="options">
    /// What the caller wants, and its limits. Call <see cref="BitmapDecodeOptions.ThrowIfTooLarge(Size32, Size32, long)"/> before memory is allocated.
    /// </param>
    /// <param name="cancellationToken">Stops the work. Look at it every few rows.</param>
    /// <returns>The bitmap, as the options want it. <see cref="BitmapDecodeOptions.CreateBitmap(BitmapInfo, Size32, ReadOnlySpan{byte}, int)"/> makes it of plain pixels.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="BitmapDecodeException">The file is damaged, has something that the codec does not support, or is over a limit.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    Bitmap Decode(ReadOnlySpan<byte> data, BitmapDecodeOptions options, CancellationToken cancellationToken);

    /// <summary>Creates a decoder for a file that can arrive in parts, and that can have several frames.</summary>
    /// <param name="options">What the caller wants, and its limits.</param>
    /// <returns>
    /// A decoder without data. If a codec does not implement this method, its decoder has one frame, which appears when the whole file is there.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    BitmapDecoder CreateDecoder(BitmapDecodeOptions options) => new WholeFileDecoder(this, options);

    /// <summary>Gets whether <see cref="Encode"/> works.</summary>
    /// <value>The default is <c>false</c>.</value>
    bool CanEncode => false;

    /// <summary>Writes a bitmap as a file of this format.</summary>
    /// <param name="bitmap">The bitmap.</param>
    /// <param name="options">The options of this format, or <c>null</c> for its default ones.</param>
    /// <param name="destination">Where to write the file.</param>
    /// <param name="cancellationToken">Stops the work. Look at it every few rows.</param>
    /// <exception cref="NotSupportedException">The codec cannot write files, or not such a bitmap.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="bitmap"/> or <paramref name="destination"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are those of another format.</exception>
    /// <exception cref="OperationCanceledException">The work was stopped.</exception>
    void Encode(Bitmap bitmap, BitmapEncodeOptions? options, IBufferWriter<byte> destination, CancellationToken cancellationToken)
        => throw new NotSupportedException($"{Name} files can be read, but not written.");
}
