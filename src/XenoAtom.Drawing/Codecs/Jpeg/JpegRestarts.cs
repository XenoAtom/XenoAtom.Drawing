// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>Counts the units between the marks where decoding starts again.</summary>
internal struct JpegRestarts
{
    private readonly int _interval;

    // Without an interval, this goes down from 0 and is never 0 again: an image has fewer than 2^31 units.
    private int _rest;
    private int _index;

    public JpegRestarts(int interval)
    {
        _interval = interval;
        _rest = interval;
    }

    /// <summary>Call this before each unit.</summary>
    /// <returns><c>false</c> if there should be a mark, but is none.</returns>
    public bool TryNext(ref JpegBitReader bits, scoped Span<int> previousDc)
    {
        if (_rest-- == 0 && _interval > 0)
        {
            if (!bits.TryRestart(_index))
            {
                return false;
            }
            previousDc.Clear();
            _index = (_index + 1) & 7;
            _rest = _interval - 1;
        }
        return true;
    }
}
