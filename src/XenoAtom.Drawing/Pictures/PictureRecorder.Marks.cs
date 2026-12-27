// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

public sealed partial class PictureRecorder
{
    private PictureMarks? _marks;

    /// <summary>Marks the following draws with an identifier for a link, a tag or a tool.</summary>
    /// <param name="id">A number chosen by the caller. Any value can be used, also more than once.</param>
    /// <returns>The scope of the mark. Ending it also ends all scopes inside it.</returns>
    /// <remarks>
    /// A <see cref="PictureReader"/> gives both ends with the same identifier. Empty marks disappear.
    /// Marks do not prevent folding, change any pixel or count as a change for <see cref="RedrawHistory"/>.
    /// </remarks>
    public RecordingScope Mark(int id)
    {
        var (serial, index) = (_marks ??= new()).Begin(id, _openLayers.Count, _commands.Count, _clip);
        // Negative clip numbers distinguish marks without enlarging RecordingScope.
        return new(this, serial, 0, ~index);
    }

    private void EndMark(long serial, int index)
    {
        if (_marks is not null && _marks.TryGet(serial, index, out var depth, out var clip))
        {
            EndLayers(depth);
            _marks.End(index, _commands.AsSpan());
            _clip = clip;
        }
    }
}
