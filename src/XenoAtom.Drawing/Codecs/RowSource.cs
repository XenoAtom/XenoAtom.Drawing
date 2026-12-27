// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>Reads the rows of one image out of a file, as far as it has arrived, and goes on when there is more.</summary>
/// <param name="size">The size of the image before it is turned.</param>
/// <param name="layout">How the rows are written.</param>
/// <param name="profile">What their numbers mean. It is supported.</param>
internal abstract class RowSource(Size32 size, RowLayout layout, ColorProfile profile) : IDisposable
{
    /// <summary>Gets the size of the image before it is turned.</summary>
    public Size32 Size { get; protected set; } = size;

    /// <summary>Gets how the rows are written.</summary>
    public RowLayout Layout { get; } = layout;

    /// <summary>Gets what the numbers of the rows mean.</summary>
    public ColorProfile Profile { get; } = profile;

    /// <summary>
    /// Gets whether the source keeps the whole image, whose details come in several steps. It can then write all rows into another sink too. Other
    /// sources write each row once.
    /// </summary>
    public abstract bool CanRepeat { get; }

    /// <summary>Gets whether nothing more comes out of the file.</summary>
    public bool IsFinished { get; protected set; }

    /// <summary>Reads what is new, and writes the rows that are known.</summary>
    /// <param name="file">The file, as far as it has arrived.</param>
    /// <param name="isComplete">Whether nothing follows after it.</param>
    /// <param name="sink">Where the rows go: the same one at each call, unless <see cref="CanRepeat"/> is <c>true</c>.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="BitmapDecodeException">The pixels are damaged or incomplete, and the options do not allow it.</exception>
    public abstract void Read(ReadOnlySpan<byte> file, bool isComplete, RowSink sink, CancellationToken cancellationToken);

    public abstract void Dispose();

    /// <summary>Reads a whole file into a new bitmap.</summary>
    /// <param name="file">The file.</param>
    /// <param name="orientation">How to turn the image.</param>
    /// <param name="format">The format of the bitmap.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <param name="peakLuminance">Optional content peak luminance in candelas per square meter.</param>
    public Bitmap ReadBitmap(ReadOnlySpan<byte> file, BitmapOrientation orientation, BitmapFormat format, CancellationToken cancellationToken, double? peakLuminance = null)
    {
        using var writer = new RowWriter(Size, Layout, orientation, format, Profile);
        Read(file, isComplete: true, writer, cancellationToken);
        return !writer.ValidArea.IsEmpty ? writer.ToBitmap(peakLuminance) : throw new BitmapDecodeException(BitmapDecodeError.Damaged, "The file has not one complete row of pixels.");
    }
}
