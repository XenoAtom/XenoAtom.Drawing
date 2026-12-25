// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Unicode;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>Everything that changes the result of shaping, and nothing else: the key of <see cref="ShapingCache"/>.</summary>
internal readonly ref struct ShapingRequest
{
    /// <summary>The text with the characters around it that change its glyphs.</summary>
    public required ReadOnlySpan<char> Context { get; init; }

    /// <summary>The place in <see cref="Context"/> where the text starts.</summary>
    public required int Start { get; init; }

    /// <summary>The length of the text.</summary>
    public required int Length { get; init; }

    /// <summary>Whether a mark at the start has no letter before it because the paragraph starts there.</summary>
    public required bool IsParagraphStart { get; init; }

    public required FontInstance Instance { get; init; }

    public required FontFeature[] Features { get; init; }

    public required bool IsRightToLeft { get; init; }

    public required UnicodeScript Script { get; init; }

    /// <summary>The language, as a tag of BCP 47. It is empty when it is not known.</summary>
    public required string Language { get; init; }

    public ReadOnlySpan<char> Text => Context.Slice(Start, Length);

    public override int GetHashCode() => HashCode.Combine(
        string.GetHashCode(Context), // Random for each process, so a text cannot be made to be slow.
        Start,
        Length,
        Instance,
        Script,
        (IsRightToLeft ? 1 : 0) | (IsParagraphStart ? 2 : 0),
        Features.Length,
        Language);
}
