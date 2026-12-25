// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

// The glyphs of a text: each one has the tiles of its outline.
internal sealed partial class FrameBuilder
{
    private void AddGlyphs(GlyphRun run, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (RectF64.Intersect(transform.TransformBounds(run.Bounds), _clips[clip].Rect).IsEmpty)
        {
            return;
        }

        var (source, size) = (run.Source, run.Size);
        var identity = _cache.GetIdentity(source);
        var glyphs = run.Glyphs;
        var positions = run.Positions;
        var color = command.HasSource ? AddPaint(content, command, transform) : GetValues(command.Color);
        var isOpaque = content.IsOpaque(command);
        var visible = _clips[clip].Pixels;
        for (var i = 0; i < glyphs.Length; i++)
        {
            // Copies of a picture can draw the same run again and again, so each glyph counts as a command.
            if (_commandsLeft == 0 || Math.Max(Instances.Count, Solids.Count) >= _maxInstances)
            {
                return;
            }
            _commandsLeft--;

            var origin = transform.Transform(positions[i]);
            var matrix = new Matrix3x2F64(transform.M11 * size, transform.M12 * size, transform.M21 * size, transform.M22 * size, origin.X, origin.Y);
            var placement = new TilePlacement(source.GetBounds(glyphs[i]), null, matrix, visible);
            if (placement.Visible.IsEmpty)
            {
                continue;
            }

            var index = _cache.GetTiles(source, identity, glyphs[i], placement);
            var place = new Size32(placement.X, placement.Y);
            ref readonly var cached = ref _cache[index];
            var isReady = cached.Job < 0;
            Draws.Add(new(color, isReady ? cached.Origin + place : default, clip));
            AddTilesOrWait(new() { Index = index, Place = place, IsOpaque = isOpaque, Clip = clip, Draw = Draws.Count - 1, InstanceCount = Instances.Count }, isReady);
        }
    }
}
