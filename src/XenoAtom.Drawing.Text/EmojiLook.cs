// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>Whether a character is shown as a colored picture. Many can be both, such as a heart.</summary>
public enum EmojiLook
{
    /// <summary>The text decides, with the rules of UTS #51: see <see cref="TextAnalysis.IsEmoji"/>.</summary>
    Automatic,

    /// <summary>As a text, in the color of the letters around.</summary>
    Text,

    /// <summary>As a picture with colors.</summary>
    Emoji,
}
