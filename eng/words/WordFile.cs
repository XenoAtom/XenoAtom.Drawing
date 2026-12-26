// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;

namespace XenoAtom.Drawing.WordPacker;

/// <summary>A list of ICU: comments with its license, then one word on each line.</summary>
/// <param name="Header">The comments before the first word, as they are in the file.</param>
/// <param name="Words">The words, in the order of the file.</param>
internal sealed record WordFile(string Header, List<string> Words)
{
    public static WordFile Parse(byte[] content)
    {
        var header = new StringBuilder();
        var words = new List<string>();
        foreach (var line in Encoding.UTF8.GetString(content).TrimStart('\uFEFF').Split('\n'))
        {
            var comment = line.IndexOf('#');
            var word = (comment < 0 ? line : line[..comment]).Trim();
            if (word.Length > 0)
            {
                words.Add(word);
            }
            else if (words.Count == 0 && comment >= 0)
            {
                header.Append(line.TrimEnd()).Append('\n');
            }
        }
        return new WordFile(header.ToString(), words);
    }
}
