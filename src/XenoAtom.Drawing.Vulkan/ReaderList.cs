// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The recordings that read a buffer or a texture. As long as there is one, nobody can write it again.</summary>
/// <remarks>Recordings do not end in the order in which they began, so all of them count, not only the last one.</remarks>
internal struct ReaderList()
{
    private UnsafeList<RecordingToken> _readers = new();

    /// <summary>Gets the number of entries, including any that have finished since the last check.</summary>
    internal int Count => _readers.Count;

    /// <summary>Adds a recording.</summary>
    public void Add(RecordingToken recording)
    {
        if (_readers.Count == 0 || _readers[_readers.Count - 1] != recording)
        {
            RemoveReleased();
            if (!_readers.AsSpan().Contains(recording)) // Two recordings can take turns.
            {
                _readers.Add(recording);
            }
        }
    }

    /// <summary>Gets whether a recording can still read it.</summary>
    public bool HasAny()
    {
        RemoveReleased();
        return _readers.Count > 0;
    }

    private void RemoveReleased()
    {
        var count = 0;
        var readers = _readers.AsSpan();
        foreach (var reader in readers)
        {
            if (!reader.IsReleased)
            {
                readers[count++] = reader;
            }
        }
        _readers.UnsafeSetCount(count);
    }
}
