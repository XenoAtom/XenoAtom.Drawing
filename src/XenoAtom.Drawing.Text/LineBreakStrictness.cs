// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>How strict the rules for the end of a line are, as <c>line-break</c> of CSS has it.</summary>
/// <remarks>
/// <see cref="Loose"/>, <see cref="Normal"/> and <see cref="Strict"/> are about Chinese and Japanese punctuation. They also have what browsers do
/// beside the rules of Unicode: no line ends inside of <c>!important</c>, <c>23/Jan</c> and <c>a|b</c>, but one can end after the hyphen of
/// <c>ABCD-1234</c>.
/// </remarks>
public enum LineBreakStrictness
{
    /// <summary>The rules of Unicode (UAX #14) and nothing else, as in a <see cref="TextLayout"/>.</summary>
    Default,

    /// <summary>
    /// For short lines, such as in newspapers: a line can also start with a mark that repeats a character, with a hyphen after an ideograph and with
    /// an ellipsis. In Chinese and Japanese, it can start with <c>！</c> and <c>％</c>, and end with <c>￥</c>.
    /// </summary>
    Loose,

    /// <summary>What most texts have, and browsers use without <c>line-break</c>: a line can start with small kana. In Chinese and Japanese, it can
    /// start with <c>〜</c>.</summary>
    Normal,

    /// <summary>A line cannot start with small kana.</summary>
    Strict,

    /// <summary>
    /// A line can end between any two characters, also around spaces and punctuation, as in a terminal. This is not <c>overflow-wrap</c> of CSS, which
    /// cuts a word only if it is longer than a whole line: for that, look for <see cref="TextBoundaries.Line"/> first, and for
    /// <see cref="TextBoundaries.Character"/> if there is none.
    /// </summary>
    Anywhere,
}
