// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Text.Words;

namespace XenoAtom.Drawing.WordPacker;

/// <summary>
/// Makes the smallest graph that has all words of a list: words with the same beginning share it, and words with the same end share that too. The words
/// come sorted, so that a node is complete as soon as the next word leaves it (Daciuk and others, 2000).
/// </summary>
internal sealed class WordGraphBuilder
{
    private readonly Dictionary<string, Node> _known = [];
    private readonly List<Node> _path = [new Node()];
    private byte[] _last = [];

    /// <summary>Adds a word, which is behind the last one in the order of its labels.</summary>
    public void Add(byte[] word)
    {
        if (word.AsSpan().SequenceCompareTo(_last) <= 0)
        {
            throw new ArgumentException("The words are not sorted, or one is there twice.", nameof(word));
        }
        var common = word.AsSpan().CommonPrefixLength(_last);
        Close(common);
        foreach (var label in word.AsSpan(common))
        {
            var node = new Node();
            _path[^1].Edges.Add((label, node));
            _path.Add(node);
        }
        _path[^1].IsWordEnd = true;
        _last = word;
    }

    /// <summary>Gets the edges of all nodes, those of the first node first. A node is near the one that leads to it, which Brotli packs best.</summary>
    public WordEdge[] Build()
    {
        Close(0);
        var nodes = new List<Node>();
        var edgeCount = 0;
        var waiting = new Stack<Node>([_path[0]]);
        while (waiting.TryPop(out var node))
        {
            if (node.Place >= 0 || node.Edges.Count == 0)
            {
                continue;
            }
            node.Place = edgeCount;
            edgeCount += node.Edges.Count;
            nodes.Add(node);
            for (var i = node.Edges.Count - 1; i >= 0; i--)
            {
                waiting.Push(node.Edges[i].Target);
            }
        }

        var edges = new List<WordEdge>(edgeCount);
        foreach (var node in nodes)
        {
            foreach (var (index, (label, target)) in node.Edges.Index())
            {
                var offset = target.Edges.Count == 0 ? 0 : target.Place - edges.Count;
                edges.Add(new WordEdge(label, target.IsWordEnd, index == node.Edges.Count - 1, offset));
            }
        }
        return edges.ToArray();
    }

    /// <summary>Completes the nodes of the last word behind its first letters, and takes one that is there already instead.</summary>
    private void Close(int length)
    {
        while (_path.Count > length + 1)
        {
            var node = _path[^1];
            _path.RemoveAt(_path.Count - 1);
            var key = $"{node.IsWordEnd} {string.Join(' ', node.Edges.Select(edge => $"{edge.Label}:{edge.Target.Number}"))}";
            if (!_known.TryGetValue(key, out var known))
            {
                known = node;
                node.Number = _known.Count;
                _known.Add(key, node);
            }
            var edges = _path[^1].Edges;
            edges[^1] = (edges[^1].Label, known);
        }
    }

    private sealed class Node
    {
        public List<(byte Label, Node Target)> Edges { get; } = [];

        public bool IsWordEnd { get; set; }

        public int Number { get; set; }

        public int Place { get; set; } = -1;
    }
}
