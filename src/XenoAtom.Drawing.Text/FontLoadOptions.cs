// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>How much it may cost to load a font. The same options can serve many threads.</summary>
/// <example>
/// <code>
/// static FontFace LoadFromPage(byte[] file)
///     => FontFace.Load(file, 0, new FontLoadOptions { MaxUnpackedBytes = 32 &lt;&lt; 20 });
/// </code>
/// </example>
public sealed class FontLoadOptions
{
    /// <summary>Gets the options of the methods that take none.</summary>
    public static FontLoadOptions Default { get; } = new();

    /// <summary>Gets the largest number of bytes of a font from a file in the format WOFF or WOFF2, once it is unpacked.</summary>
    /// <value>The default is 128 MiB, as in the browsers.</value>
    /// <remarks>
    /// Such a file can be a thousand times smaller than its font, so choose a limit for files from strangers. Loading needs up to five times this
    /// memory for a short time. A font that is not packed has no limit.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive.</exception>
    public long MaxUnpackedBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 128L << 20;
}
