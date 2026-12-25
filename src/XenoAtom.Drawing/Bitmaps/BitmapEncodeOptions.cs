// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>How to write a bitmap. The type says in which format, such as <see cref="PngEncodeOptions"/> or <see cref="JpegEncodeOptions"/>.</summary>
/// <remarks>A codec of an application can have its own type.</remarks>
public abstract class BitmapEncodeOptions
{
    /// <summary>Gets the codec that writes the file.</summary>
    public abstract IBitmapCodec Codec { get; }
}
