// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>What happens to the area of a frame before the next one is drawn.</summary>
internal enum FrameDisposal : byte
{
    /// <summary>The next frame is drawn over it.</summary>
    Keep,

    /// <summary>It becomes transparent.</summary>
    Clear,

    /// <summary>It becomes what it was before the frame.</summary>
    Restore,
}
