// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.IO.Compression;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Text.Words;

/// <summary>All words of a language, as a graph of their letters. It is immutable.</summary>
internal sealed class WordList
{
    private readonly WordEdge[] _edges;
    private readonly char _firstLetter;

    /// <summary>Unpacks a list.</summary>
    /// <param name="name">The name of its file.</param>
    /// <param name="firstLetter">The first character of the script.</param>
    public WordList(string name, char firstLetter)
    {
        _firstLetter = firstLetter;
        using var stream = new BrotliStream(typeof(WordList).Assembly.GetManifestResourceStream(name + ".words.br")!, CompressionMode.Decompress);
        var count = 0;
        stream.ReadExactly(MemoryMarshal.AsBytes(new Span<int>(ref count)));
        _edges = new WordEdge[count];
        stream.ReadExactly(MemoryMarshal.AsBytes(_edges.AsSpan()));
    }

    /// <summary>Goes on with the next letter of a word.</summary>
    /// <param name="place">Where the steps for this letter are: 0 for the first letter. Receives the place for the next one, or -1 if no word goes on.</param>
    /// <param name="text">The text.</param>
    /// <param name="index">The place of the letter.</param>
    /// <param name="isWord">Receives whether the letters up to this one are a word.</param>
    /// <returns><see langword="false"/> if no word has this letter here.</returns>
    public bool TryMove(ref int place, ReadOnlySpan<char> text, int index, out bool isWord)
    {
        if (place >= 0)
        {
            var label = GetLabel(text, index);
            for (var i = place; ; i++)
            {
                var edge = _edges[i];
                if (edge.Label == label)
                {
                    place = edge.Offset != 0 ? i + edge.Offset : -1;
                    isWord = edge.IsWordEnd;
                    return true;
                }
                if (edge.IsLast)
                {
                    break;
                }
            }
        }
        isWord = false;
        return false;
    }

    /// <summary>
    /// Gets the number of a letter. Two Burmese marks can stand in both orders and mean the same: the lists have the one of Unicode, and many texts the other one.
    /// </summary>
    private byte GetLabel(ReadOnlySpan<char> text, int index)
    {
        const char DotBelow = '\u1037';
        const char Killer = '\u103A';
        var letter = text[index];
        if (letter == Killer && index + 1 < text.Length && text[index + 1] == DotBelow)
        {
            letter = DotBelow;
        }
        else if (letter == DotBelow && index > 0 && text[index - 1] == Killer)
        {
            letter = Killer;
        }
        return WordEdge.GetLabel(letter, _firstLetter);
    }
}
