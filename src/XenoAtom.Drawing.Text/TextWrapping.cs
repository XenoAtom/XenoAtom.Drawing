// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>What happens to a line that is too long.</summary>
public enum TextWrapping
{
    /// <summary>It goes on in the next line. A word that is longer than a line is cut between two characters.</summary>
    Wrap,

    /// <summary>It goes on in the next line. A word that is longer than a line stays whole and is wider than the text.</summary>
    WrapWholeWords,

    /// <summary>It stays one line and is wider than the text. Only a line break in the text starts another one.</summary>
    NoWrap,
}
