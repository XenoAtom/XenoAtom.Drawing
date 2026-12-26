// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>Takes the rows of an image from a decoder, from top to bottom.</summary>
internal abstract class RowSink
{
    /// <summary>Gets where to write the next row, in the layout that the sink was made for. It contains anything.</summary>
    public abstract Span<byte> GetRow();

    /// <summary>Takes the row that was written into <see cref="GetRow"/>.</summary>
    public abstract void EndRow();

    /// <summary>Goes back to the first row. All rows then come again, with more details than before.</summary>
    public abstract void Restart();
}
