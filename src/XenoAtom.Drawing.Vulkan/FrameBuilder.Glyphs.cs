// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Vulkan;

// The glyphs of a text. Small ones that are not turned are images in the atlas, at a few places within a pixel. The others are tiles.
internal sealed partial class FrameBuilder
{
    // In pixels. Each letter of a larger font takes much of the atlas, and there are few of them on a screen.
    private const double MaxSizeOfImages = 64;

    // How far an image can be from the position of its glyph, with its size.
    private const int ReachOfImages = 2048;

    private void AddGlyphs(GlyphRun run, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (RectF64.Intersect(transform.TransformBounds(run.Bounds).Inflate(1), _clips[clip].Rect).IsEmpty)
        {
            return;
        }

        var size = run.Size;
        var matrix = new Matrix3x2F64(transform.M11 * size, transform.M12 * size, transform.M21 * size, transform.M22 * size, 0, 0);
        var color = command.HasSource ? AddPaint(content, command, transform) : GetValues(command.Color);
        var isOpaque = content.IsOpaque(command);
        if (transform.IsAxisAligned && Math.Max(Math.Abs(matrix.M11) + Math.Abs(matrix.M12), Math.Abs(matrix.M21) + Math.Abs(matrix.M22)) <= MaxSizeOfImages)
        {
            AddImages(run, matrix, transform, color, isOpaque, clip);
            return;
        }

        var glyphs = run.Glyphs;
        var positions = run.Positions;
        for (var i = 0; i < glyphs.Length && TryTakeGlyph(); i++)
        {
            AddGlyph(run.Source, glyphs[i], matrix, transform.Transform(positions[i]), color, isOpaque, clip);
        }
    }

    // Copies of a picture can draw the same run again and again, so each glyph counts as a command.
    private bool TryTakeGlyph()
    {
        if (_commandsLeft == 0 || Math.Max(Instances.Count, Solids.Count) >= _maxInstances)
        {
            return false;
        }
        _commandsLeft--;
        return true;
    }

    private void AddImages(GlyphRun run, in Matrix3x2F64 matrix, in Matrix3x2F64 transform, in Vector4 color, bool isOpaque, int clip)
    {
        // Where letters follow each other, their distances matter: there are four places within a pixel. In the other direction there is one, so
        // that a line looks the same everywhere, and letters stand on the same row of pixels.
        const int placesPerPixel = 4;
        var isUpright = matrix.M12 == 0 && matrix.M21 == 0;
        var (stepsX, stepsY) = isUpright ? (placesPerPixel, 1) : (1, placesPerPixel);
        var source = run.Source;
        var strike = _cache.GetStrike(source, matrix);
        var glyphs = run.Glyphs;
        var positions = run.Positions;
        var visible = _clips[clip].Pixels;
        var solid = _clips[clip].Solid;
        var reach = new RectF64(visible.Left, visible.Top, visible.Right, visible.Bottom).Inflate(ReachOfImages);
        var origin = new Point32(visible.Left - byte.MaxValue, visible.Top - byte.MaxValue);
        var draw = -1;
        for (var i = 0; i < glyphs.Length && TryTakeGlyph(); i++)
        {
            var position = transform.Transform(positions[i]);
            if (!reach.Contains(position))
            {
                continue;
            }
            int x = (int)Math.Floor(position.X * stepsX + 0.5), y = (int)Math.Floor(position.Y * stepsY + 0.5);
            var fraction = (uint)((x & (stepsX - 1)) * (16 / stepsX) | (y & (stepsY - 1)) * (16 / stepsY) << 4);
            ref readonly var image = ref _cache.GetImage(strike, source, glyphs[i], fraction, matrix);
            if (image.Size == 0)
            {
                continue;
            }

            if (image.IsLarge)
            {
                AddGlyph(source, glyphs[i], matrix, position, color, isOpaque, clip);
                draw = -1;
                continue;
            }
            var pixels = Rect32.FromSize((x >> BitOperations.Log2((uint)stepsX)) + image.Left, (y >> BitOperations.Log2((uint)stepsY)) + image.Top, (int)(image.Size & 0xFFFF), (int)(image.Size >> 16));
            var part = Rect32.Intersect(pixels, visible);
            if (part.IsEmpty)
            {
                continue;
            }
            if (image.Place == GlyphImage.NoPlace || !solid.Contains(part))
            {
                // The atlas has no room, or only a part of a pixel is visible. The tiles are at the same place.
                AddGlyph(source, glyphs[i], matrix, new(x / (double)stepsX, y / (double)stepsY), color, isOpaque, clip);
                draw = -1; // What follows is drawn over it
                continue;
            }

            if (draw < 0)
            {
                draw = Draws.Count;
                Draws.Add(new(color, origin, clip));
            }
            Instances.Add(GpuInstance.CreateImage(pixels.Left - origin.X, pixels.Top - origin.Y, image.Size, image.Place, draw));
        }
    }

    // One glyph with the tiles of its outline.
    private void AddGlyph(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, PointF64 position, in Vector4 color, bool isOpaque, int clip)
    {
        var placement = new TilePlacement(source.GetBounds(glyph), null, new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y), _clips[clip].Pixels);
        if (placement.Visible.IsEmpty)
        {
            return;
        }

        var index = _cache.GetTiles(source, _cache.GetIdentity(source), glyph, placement);
        var place = new Size32(placement.X, placement.Y);
        ref readonly var cached = ref _cache[index];
        var isReady = cached.Job < 0;
        Draws.Add(new(color, isReady ? cached.Origin + place : default, clip));
        AddTilesOrWait(new() { Index = index, Place = place, IsOpaque = isOpaque, Clip = clip, Draw = Draws.Count - 1, InstanceCount = Instances.Count }, isReady);
    }
}
