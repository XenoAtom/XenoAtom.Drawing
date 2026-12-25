// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// The glyphs of a text. Small ones that are not turned are images in the atlas, at a few places within a pixel. The others are tiles. What has
// colors of its own, such as an emoji, is a picture.
internal sealed partial class FrameBuilder
{
    // In pixels. Each letter of a larger font takes much of the atlas, and there are few of them on a screen.
    private const double MaxSizeOfImages = 64;

    // How far an image can be from the position of its glyph, with its size.
    private const int ReachOfImages = 2048;

    // Rounding, the fit and the subpixels change less than two pixels around a glyph.
    private const int RoomOfGlyphs = 2;

    // Of longer runs, often only a part is visible.
    private const int MaxGlyphsOfKeptRuns = 1 << 10;

    // 32 MB. After that, the runs that are still drawn start again.
    private const int MaxKeptGlyphs = 1 << 21;

    // A program can make all runs anew for each frame. So a run is only kept when it comes back: here are the hash codes of the ones that were
    // drawn once.
    private readonly int[] _seenRuns = new int[1 << 12];
    private readonly ConditionalWeakTable<GlyphRun, RunImages> _runs = [];
    private int _keptGlyphs;
    private uint _textWeight;
    private GlyphLook _textLook;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGlyphs(GlyphRun run, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (HasTiles(clip))
        {
            var visible = RectF64.Intersect(transform.TransformBounds(run.Bounds).Inflate(RoomOfGlyphs), _clips[clip].Rect);
            switch (GetCell(visible.RoundOut(), _clips[clip].TileClip))
            {
                case ClipCell.Hidden:
                    return;
                case ClipCell.Inside:
                    clip = _clips[clip].Inner;
                    break;
            }
        }

        var size = run.Size;
        var matrix = new Matrix3x2F64(transform.M11 * size, transform.M12 * size, transform.M21 * size, transform.M22 * size, 0, 0);
        var color = command.HasSource ? AddPaint(content, command, transform, run.Count) : GetValues(command.Color);
        var isOpaque = _hasDepth && content.IsOpaque(command);
        if (transform.IsAxisAligned && Math.Max(Math.Abs(matrix.M11) + Math.Abs(matrix.M12), Math.Abs(matrix.M21) + Math.Abs(matrix.M22)) <= MaxSizeOfImages)
        {
            AddImages(run, content, command, matrix, transform, color, isOpaque, clip);
            return;
        }

        var glyphs = run.Glyphs;
        var positions = run.Positions;
        for (var i = 0; i < glyphs.Length && TryTakeGlyph(); i++)
        {
            AddGlyphOrPainting(run, i, matrix, transform.Transform(positions[i]), content, command, transform, ref color, isOpaque, clip);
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

    private void AddImages(
        GlyphRun run, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, in Matrix3x2F64 transform, Vector4 color, bool isOpaque, int clip)
    {
        // The images only depend on where the run is within a pixel. This is rounded, so that another way to the same place gives the same.
        const double maxDistance = 1 << 29, fractionsPerPixel = 4096;
        double x = Math.Round(transform.M31 * fractionsPerPixel) / fractionsPerPixel, y = Math.Round(transform.M32 * fractionsPerPixel) / fractionsPerPixel;
        var isNear = Math.Abs(x) <= maxDistance && Math.Abs(y) <= maxDistance;
        double wholeX = isNear ? Math.Floor(x) : 0, wholeY = isNear ? Math.Floor(y) : 0;
        var origin = new Size32((int)wholeX, (int)wholeY);
        var toPlace = new Matrix3x2F64(transform.M11, transform.M12, transform.M21, transform.M22, x - wholeX, y - wholeY);
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        var visible = clipState.Pixels;

        // The colors of a pixel lie side by side, and only the heights of letters are fitted. So both need an upright text.
        var look = matrix.M12 == 0 && matrix.M21 == 0 ? new GlyphLook(_textLook.Order, _textLook.IsFitted && matrix.M22 is > GlyphFit.MinSize and < GlyphFit.MaxSize) : default;
        var weight = look.Order == SubpixelOrder.None ? _textWeight : _textWeight | GpuDraw.HasSubpixels;

        // While the atlas is full, each glyph is counted, which says whether it is worth to start again.
        if (isNear && run.Count <= MaxGlyphsOfKeptRuns && !_cache.IsAtlasFull && FindRun(run) is { } images)
        {
            if (images.Generation != _cache.Generation || images.Look != look || images.Matrix != matrix || images.Fraction != new PointF64(toPlace.M31, toPlace.M32))
            {
                Complete(images, run, matrix, toPlace, look);
            }
            var bounds = images.Bounds.Offset(origin);
            if (images.IsComplete && clipState.Solid.Contains(Rect32.Intersect(bounds, visible)) && _commandsLeft >= run.Count
                && images.Count <= _maxInstances - Math.Max(Instances.Count + _laterInstances, Solids.Count))
            {
                _commandsLeft -= run.Count;
                Draws.Add(new(color, bounds.TopLeft, clip, weight));
                var count = Instances.Count;
                Instances.UnsafeSetCount(count + images.Count);
                GpuInstance.PlaceAll(images.Instances, Instances.AsSpan()[count..], 0, Draws.Count - 1);
                return;
            }
        }

        visible = visible.Offset(new(-origin.Width, -origin.Height));

        // In a clip with tiles, only a glyph that is completely inside of them has an image.
        var inner = clipState.TileClip == 0 ? clip : clipState.Inner;
        var solid = _clips[inner].Solid.Offset(new(-origin.Width, -origin.Height));
        var near = new RectF64(visible.Left, visible.Top, visible.Right, visible.Bottom).Inflate(RoomOfGlyphs);
        var reach = near.Inflate(ReachOfImages);
        var hasFarInk = run.ReachOfGlyphs >= ReachOfImages / MaxSizeOfImages;
        var first = new Point32(visible.Left - byte.MaxValue, visible.Top - byte.MaxValue);
        var strike = _cache.GetStrike(run.Source, matrix, look);
        var glyphs = run.Glyphs;
        var positions = run.Positions;
        var draw = -1;
        for (var i = 0; i < glyphs.Length && TryTakeGlyph(); i++)
        {
            var position = toPlace.Transform(positions[i]);
            if (!reach.Contains(position))
            {
                // No image reaches the view from here, but an outline that is far away from its origin does. No common font has one, and a long
                // line has many glyphs outside of the view.
                if (hasFarInk && matrix.TransformBounds(run.Source.GetBounds(glyphs[i])).Offset(position - default(PointF64)).IntersectsWith(near))
                {
                    AddGlyphOrPainting(run, i, matrix, RoundPosition(position, matrix) + origin, content, command, transform, ref color, isOpaque, clip, look.IsFitted);
                    draw = -1;
                }
                continue;
            }
            ref readonly var image = ref GetGlyph(strike, run.Source, glyphs[i], matrix, look, ref position, out var place);
            if (image.Size == 0)
            {
                continue;
            }

            var onScreen = new PointF64(position.X + origin.Width, position.Y + origin.Height);
            if (image.IsPainting)
            {
                AddPainting(run, i, matrix, onScreen, content, command, transform, ref color, clip);
                draw = -1; // What follows is drawn over it
                continue;
            }

            var pixels = image.IsLarge ? visible : Rect32.FromSize(place.X + image.Left, place.Y + image.Top, (int)(image.Size & 0xFFFF), (int)(image.Size >> 16));
            var part = Rect32.Intersect(pixels, visible);
            if (part.IsEmpty)
            {
                continue;
            }
            var cell = clipState.TileClip == 0 ? ClipCell.Inside : GetCell(part.Offset(origin), clipState.TileClip);
            if (cell == ClipCell.Hidden)
            {
                continue;
            }
            if (cell != ClipCell.Inside || image.Place == GlyphImage.NoPlace || !solid.Contains(part))
            {
                // It is too large, the atlas has no room, or only a part of a pixel is visible. The tiles are at the same place.
                AddGlyph(run.Source, glyphs[i], matrix, onScreen, color, isOpaque, cell == ClipCell.Inside ? inner : clip, look.IsFitted);
                draw = -1;
                continue;
            }

            if (draw < 0)
            {
                draw = Draws.Count;
                Draws.Add(new(color, first + origin, inner, weight));
            }
            Instances.Add(GpuInstance.CreateGlyph(pixels.Left - first.X, pixels.Top - first.Y, image.Size, image.Place, draw));
        }
    }

    // Rounds the position of a glyph to one that has an image. Where letters follow each other, their distances matter: there are four places
    // within a pixel. In the other direction there is one, so that a line looks the same everywhere, and letters stand on the same row.
    private static PointF64 RoundPosition(PointF64 position, in Matrix3x2F64 matrix)
    {
        return matrix.IsScaleTranslation
            ? new(Quarter(position.X), Math.Floor(position.Y + 0.5))
            : new(Math.Floor(position.X + 0.5), Quarter(position.Y));

        static double Quarter(double value) => Math.Floor(value * 4 + 0.5) * 0.25;
    }

    private ref readonly GlyphImage GetGlyph(uint strike, GlyphSource source, uint glyph, in Matrix3x2F64 matrix, GlyphLook look, ref PointF64 position, out Point32 place)
    {
        // Whole pixels fit in an int even when quarters would not.
        const int unitsPerPixel = 16;
        position = RoundPosition(position, matrix);
        place = new((int)Math.Floor(position.X), (int)Math.Floor(position.Y));
        var fraction = (uint)((position.X - place.X) * unitsPerPixel) | ((uint)((position.Y - place.Y) * unitsPerPixel) << 4);
        return ref _cache.GetImage(strike, source, glyph, fraction, matrix, look);
    }

    // Returns null for a run that is drawn for the first time.
    private RunImages? FindRun(GlyphRun run)
    {
        if (_runs.TryGetValue(run, out var images))
        {
            return images;
        }
        var hash = RuntimeHelpers.GetHashCode(run);
        ref var seen = ref _seenRuns[hash & (_seenRuns.Length - 1)];
        if (seen != hash)
        {
            seen = hash;
            return null;
        }

        _keptGlyphs += run.Count;
        if (_keptGlyphs > MaxKeptGlyphs)
        {
            _runs.Clear();
            _keptGlyphs = run.Count;
        }
        images = new() { Generation = -1 };
        _runs.Add(run, images);
        return images;
    }

    // Finds the images of all glyphs, also of those that nobody sees now.
    private void Complete(RunImages images, GlyphRun run, in Matrix3x2F64 matrix, in Matrix3x2F64 toPlace, GlyphLook look)
    {
        const int maxDistance = 1 << 28;
        (images.Matrix, images.Look, images.Fraction, images.Generation, images.IsComplete, images.Count) = (matrix, look, new(toPlace.M31, toPlace.M32), _cache.Generation, false, 0);
        var all = toPlace.TransformBounds(run.Bounds).Inflate(ReachOfImages);
        if (!(Math.Max(Math.Abs(all.Left), Math.Abs(all.Top)) < maxDistance && Math.Max(all.Width, all.Height) < ushort.MaxValue))
        {
            return;
        }

        var first = new Point32((int)all.Left, (int)all.Top);
        var strike = _cache.GetStrike(run.Source, matrix, look);
        var glyphs = run.Glyphs;
        var positions = run.Positions;
        var instances = images.GetPlace(glyphs.Length);
        var bounds = default(Rect32);
        var count = 0;
        for (var i = 0; i < glyphs.Length; i++)
        {
            var position = toPlace.Transform(positions[i]);
            if (!position.IsFinite)
            {
                continue;
            }
            if (!all.Contains(position))
            {
                return;
            }
            ref readonly var image = ref GetGlyph(strike, run.Source, glyphs[i], matrix, look, ref position, out var place);
            if (image.Size == 0)
            {
                continue;
            }
            if (image.Place == GlyphImage.NoPlace)
            {
                return; // Also a painting
            }
            var pixels = Rect32.FromSize(place.X + image.Left, place.Y + image.Top, (int)(image.Size & 0xFFFF), (int)(image.Size >> 16));
            bounds = count == 0 ? pixels : Rect32.Union(bounds, pixels);
            instances[count++] = GpuInstance.CreateGlyph(pixels.Left - first.X, pixels.Top - first.Y, image.Size, image.Place, 0);
        }

        // From here on, the first pixel is the one of the bounds.
        (images.Bounds, images.Count, images.IsComplete) = (Rect32.FromSize(first.X, first.Y, bounds.Right - first.X, bounds.Bottom - first.Y), count, true);
    }

    // One glyph of which nothing is known.
    private void AddGlyphOrPainting(
        GlyphRun run, int index, in Matrix3x2F64 matrix, PointF64 position, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, ref Vector4 color,
        bool isOpaque, int clip, bool isFitted = false)
    {
        if (_cache.IsPainting(run.Source, run.Glyphs[index]))
        {
            AddPainting(run, index, matrix, position, content, command, transform, ref color, clip);
        }
        else
        {
            AddGlyph(run.Source, run.Glyphs[index], matrix, position, color, isOpaque, clip, isFitted);
        }
    }

    // One glyph with colors of its own. Its bitmap needs a paint, and the one of the text can be the last that has a place.
    private void AddPainting(
        GlyphRun run, int index, in Matrix3x2F64 matrix, PointF64 position, in PictureContent content, in PictureCommand text, in Matrix3x2F64 transform, ref Vector4 color, int clip)
    {
        var textColor = content.GetTextColor(text);
        if (Paints.IsFull || _cache.Paintings.Get(run.Source, run.Glyphs[index], textColor) is not { } picture)
        {
            return;
        }
        var toPixels = new Matrix3x2F64(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y);
        if (textColor.A >= 1)
        {
            AddPicture(picture, toPixels, clip);
        }
        else if (picture.Content.Commands is [var command] && command.CanHaveOpacityOfLayer)
        {
            if (!RectF64.Intersect(toPixels.TransformBounds(picture.OuterBounds), _clips[clip].Rect).IsEmpty)
            {
                command = command.MultiplyOpacity(textColor.A);
                Add(picture.Content with { Commands = new(in command) }, toPixels, clip);
            }
        }
        else
        {
            AddLayer(picture.Content, picture.OuterBounds, textColor.A, isSeamless: false, toPixels, clip);
        }

        // A texture belongs to the draws that follow its paint in the same pass and the same batch. What was drawn here can be in another one.
        if (text.HasSource && content.GetSource(text) is ImagePattern && !Paints.IsFull)
        {
            color = AddPaint(content, text, transform, run.Count - index - 1);
        }
    }

    // One glyph with the tiles of its outline.
    private void AddGlyph(GlyphSource source, uint glyph, in Matrix3x2F64 matrix, PointF64 position, in Vector4 color, bool isOpaque, int clip, bool isFitted = false)
    {
        var bounds = TileCache.GetBounds(source, glyph, matrix, isFitted);
        var placement = new TilePlacement(bounds, null, new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y), _clips[clip].Pixels);
        if (placement.Visible.IsEmpty || !TryReserveInnerDraw(clip))
        {
            return;
        }

        var index = _cache.GetTiles(source, _cache.GetIdentity(source), glyph, placement, isFitted);
        ref readonly var cached = ref _cache[index];
        var isReady = cached.Job < 0;
        var place = new Size32(placement.X, placement.Y);
        var draw = AddDraw(color, isReady ? cached.Origin + place : default, clip, _textWeight);
        var tiles = new WaitingTiles { Index = index, Place = place, IsOpaque = isOpaque, Clip = clip, Draw = draw, InstanceCount = Instances.Count };
        if (isReady)
        {
            AddTiles(tiles);
        }
        else
        {
            _waiting.Add(tiles);
        }
    }
}
