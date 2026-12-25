// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Why a file could not be decoded.</summary>
public enum BitmapDecodeError
{
    /// <summary>No codec knows the first bytes.</summary>
    UnknownFormat,

    /// <summary>The file breaks the rules of its format: something in it is wrong, or its end is missing.</summary>
    Damaged,

    /// <summary>The file is valid, but uses a part of its format that the codec does not have.</summary>
    Unsupported,

    /// <summary>The image needs more than the <see cref="BitmapDecodeOptions"/> allow.</summary>
    LimitExceeded,
}
