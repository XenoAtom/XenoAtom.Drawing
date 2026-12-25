// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.Intrinsics;

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>A set of scripts, with one bit for each.</summary>
internal readonly struct ScriptSet
{
    private readonly Vector256<ulong> _bits;

    private ScriptSet(Vector256<ulong> bits) => _bits = bits;

    public ScriptSet(UnicodeScript script) => _bits = Vector256<ulong>.Zero.WithElement((int)script >> 6, 1UL << (int)script);

    public ScriptSet(ReadOnlySpan<UnicodeScript> scripts)
    {
        foreach (var script in scripts)
        {
            _bits |= new ScriptSet(script)._bits;
        }
    }

    public bool IsEmpty => _bits == Vector256<ulong>.Zero;

    public bool Contains(UnicodeScript script) => (_bits.GetElement((int)script >> 6) >> (int)script & 1) != 0;

    /// <summary>Gets the scripts that are in both sets.</summary>
    public ScriptSet Intersect(ScriptSet other) => new(_bits & other._bits);

    /// <summary>Gets the script with the lowest number. The set must not be empty.</summary>
    public UnicodeScript First()
    {
        var word = 0;
        while (_bits.GetElement(word) == 0)
        {
            word++;
        }
        return (UnicodeScript)(word * 64 + BitOperations.TrailingZeroCount(_bits.GetElement(word)));
    }
}
