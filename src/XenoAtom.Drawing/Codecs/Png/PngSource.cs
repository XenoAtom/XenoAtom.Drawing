// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Png;

/// <summary>Reads the rows of the image of a PNG file, or of its frames one after the other.</summary>
internal abstract class PngSource : RowSource
{
    /// <summary>Allocates the memory for rows with the width of the image. <see cref="Start"/> has to follow.</summary>
    protected PngSource(PngHeader header, ColorProfile profile, bool allowIncomplete)
        : base(header.Size, PngSamples.GetLayout(header), profile)
    {
        Header = header;
        Reader = new(header, allowIncomplete);
    }

    protected PngHeader Header { get; }

    protected PngRowReader Reader { get; }

    /// <summary>Creates the source for a file, which reads its image.</summary>
    /// <param name="header">The header of the file.</param>
    /// <param name="profile">What the numbers mean. It is supported.</param>
    /// <param name="allowIncomplete">Whether damaged and missing pixels end the image, instead of an exception.</param>
    public static PngSource Create(PngHeader header, ColorProfile profile, bool allowIncomplete)
    {
        PngSource source = header.IsInterlaced ? new PngInterlacedSource(header, profile, allowIncomplete) : new PngRowSource(header, profile, allowIncomplete);
        source.Start(header.Size, header.DataStart, PngHeader.IDAT);
        return source;
    }

    /// <summary>Begins with an image or with a frame.</summary>
    /// <param name="size">Its size, which is not larger than the image.</param>
    /// <param name="chunk">The position of its first chunk.</param>
    /// <param name="type">The type of its chunks.</param>
    public virtual void Start(Size32 size, int chunk, uint type)
    {
        Size = size;
        IsFinished = false;
        Reader.Start(chunk, type);
    }

    public override void Dispose() => Reader.Dispose();
}
