// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace XenoAtom.Drawing.Text.Layout;

/// <summary>Remembers which font another font needs for a text. The answers do not change, so forgetting them only costs time.</summary>
internal sealed class FallbackCache
{
    private const int MaximumCount = 4096;

    /// <summary>The longest text that is kept. Words and characters are shorter, but a character can have any number of marks.</summary>
    private const int MaximumTextLength = 256;

    // The dictionary of .NET finds a piece of a text without a string for it, which XenoAtom.Collections cannot do.
    private readonly Dictionary<Key, Font?> _fonts = new(Comparer.Instance);

    public int Count => _fonts.Count;

    public bool TryGet(ReadOnlySpan<char> text, Font font, string? language, out Font? fallback) =>
        _fonts.GetAlternateLookup<Request>().TryGetValue(new Request(text, font, language), out fallback);

    public void Add(ReadOnlySpan<char> text, Font font, string? language, Font? fallback)
    {
        if (text.Length > MaximumTextLength)
        {
            return;
        }

        if (_fonts.Count == MaximumCount)
        {
            _fonts.Clear();
        }
        _fonts[new Key(text.ToString(), font, language)] = fallback;
    }

    private readonly record struct Key(string Text, Font Font, string? Language);

    private readonly ref struct Request(ReadOnlySpan<char> text, Font font, string? language)
    {
        public readonly ReadOnlySpan<char> Text = text;
        public readonly Font Font = font;
        public readonly string? Language = language;
    }

    private sealed class Comparer : IEqualityComparer<Key>, IAlternateEqualityComparer<Request, Key>
    {
        public static readonly Comparer Instance = new();

        public bool Equals(Key x, Key y) => x.Equals(y);

        public int GetHashCode([DisallowNull] Key key) => GetHashCode(new Request(key.Text, key.Font, key.Language));

        public bool Equals(Request alternate, Key other) =>
            alternate.Text.SequenceEqual(other.Text) && alternate.Language == other.Language && alternate.Font.Equals(other.Font);

        public int GetHashCode(Request alternate) => HashCode.Combine(string.GetHashCode(alternate.Text), alternate.Font);

        public Key Create(Request alternate) => new(alternate.Text.ToString(), alternate.Font, alternate.Language);
    }
}
