// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan;

// The glyphs of a text. Small ones that are not turned are images in the atlas, at a few places within a pixel. The others are tiles, also all of
// a run that turns one of its glyphs. What has colors of its own, such as an emoji, is a picture.
internal sealed partial class FrameBuilder
{
    private const int RoomOfGlyphs = PictureContent.RoomOfGlyphs;

    // Of longer runs, often only a part is visible.
    private const int MaxGlyphsOfKeptRuns = 1 << 10;

    // 32 MB. After that, the runs that are still drawn start again.
    internal const int MaxKeptGlyphs = 1 << 21;

    // A program can make all runs anew for each frame. So a run is only kept when it comes back: here are the hash codes of the ones that were
    // drawn once, and the frame that drew them.
    private readonly (int Hash, uint Frame)[] _seenRuns = new (int, uint)[1 << 12];
    private uint _frame = 1;
    private readonly ConditionalWeakTable<GlyphRun, RunImages> _runs = [];
    private int _keptGlyphs;
    private uint _textWeight;
    private uint _textWeightInLight;
    private GlyphLook _textLook;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGlyphs(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        if (HasTiles(clip))
        {
            var visible = RectF64.Intersect(transform.TransformBounds(content.GetGlyphBounds(command)).Inflate(RoomOfGlyphs), _clips[clip].Rect);
            switch (GetCell(visible.RoundOut(), _clips[clip].TileClip))
            {
                case ClipCell.Hidden:
                    return;
                case ClipCell.Inside:
                    clip = _clips[clip].Inner;
                    break;
            }
        }

        // Nothing is known of a copy from the frame before.
        if (command.Kind == PictureCommandKind.GlyphsCopy || !TryAddKeptImages((GlyphRun)content.Objects[command.Shape], content, command, transform, clip))
        {
            AddEachGlyph(content, command, transform, clip);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddEachGlyph(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var run = content.GetRun(command);
        ref readonly var span = ref run.Span;
        var matrix = GetMatrix(transform, span.Size);
        var color = command.HasSource ? AddPaint(content, command, transform, span.Glyphs.Length) : GetValues(command.Color);
        var isOpaque = _hasDepth && content.IsOpaque(command);
        if (!span.Rotations.IsEmpty)
        {
            AddTurnedGlyphs(span, content, command, transform, color, isOpaque, clip);
            return;
        }
        if (SmallGlyphs.AreSmall(matrix))
        {
            AddImages(run, content, command, matrix, transform, color, isOpaque, clip);
            return;
        }

        var positions = span.Positions;
        var strike = 0UL;
        for (var i = 0; i < positions.Length && TryTakeGlyph(); i++)
        {
            AddGlyphOrPainting(span, i, ref strike, matrix, transform.Transform(positions[i]), content, command, transform, ref color, isOpaque, clip);
        }
    }

    // From the space of a glyph to pixels, without its place.
    private static Matrix3x2F64 GetMatrix(in Matrix3x2F64 transform, double size) => new(transform.M11 * size, transform.M12 * size, transform.M21 * size, transform.M22 * size, 0, 0);

    // Each glyph has a matrix of its own. The paint is the one of the whole run, and does not turn.
    private void AddTurnedGlyphs(in GlyphSpan span, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, Vector4 color, bool isOpaque, int clip)
    {
        for (var i = 0; i < span.Glyphs.Length && TryTakeGlyph(); i++)
        {
            var toPixels = span.GetGlyphTransform(i) * transform;
            if (toPixels.IsFinite)
            {
                var strike = 0UL;
                AddGlyphOrPainting(span, i, ref strike, toPixels, new(toPixels.M31, toPixels.M32), content, command, transform, ref color, isOpaque, clip);
            }
        }
    }

    // Copies of a picture can draw the same run again and again, so each glyph counts as a command.
    private bool TryTakeGlyph()
    {
        if (_commandsLeft == 0 || Math.Max(Instances.Count, Solids.Count) >= _maxInstances)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return false;
        }
        _commandsLeft--;
        return true;
    }

    // A run that comes back has the places of all its images, if nothing cuts them.
    private bool TryAddKeptImages(GlyphRun run, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var matrix = GetMatrix(transform, run.Size);
        if (run.HasRotations || !SmallGlyphs.AreSmall(matrix))
        {
            return false;
        }

        // The images only depend on where the run is within a pixel. While the atlas is full, each glyph is counted, which says whether it is worth to start again.
        var toPlace = SmallGlyphs.GetMatrixFromOrigin(transform, out var origin, out var isNear);
        if (!isNear || run.Count > MaxGlyphsOfKeptRuns || _cache.IsAtlasFull || FindRun(run) is not { } images)
        {
            return false;
        }
        var options = command.GlyphOptions;
        if (images.Generation != _cache.Generation || images.TextLook != _textLook || images.Options != options || images.Matrix != matrix
            || images.Fraction != new PointF64(toPlace.M31, toPlace.M32))
        {
            Complete(images, run, matrix, toPlace, options);
        }
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        var bounds = images.Bounds.Offset(origin);
        if (!images.IsComplete || !clipState.Solid.Contains(Rect32.Intersect(bounds, clipState.Pixels)) || _commandsLeft < run.Count
            || images.Count > _maxInstances - Math.Max(Instances.Count + _laterInstances, Solids.Count))
        {
            return false;
        }

        // The glyphs are taken before the paint. If it is the last one that has a place, nothing can follow them.
        _commandsLeft -= run.Count;
        Draws.Add(new(GetValues(content, command, transform), bounds.TopLeft, clip, GetWeight(images.Look)));
        var count = Instances.Count;
        Instances.UnsafeSetCount(count + images.Count);
        GpuInstance.PlaceAll(images.Instances, Instances.AsSpan()[count..], 0, Draws.Count - 1);
        return true;
    }

    private void AddImages(
        in PictureRun run, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, in Matrix3x2F64 transform, Vector4 color, bool isOpaque, int clip)
    {
        ref readonly var span = ref run.Span;
        var toPlace = SmallGlyphs.GetMatrixFromOrigin(transform, out var origin, out _);
        ref readonly var clipState = ref _clips.UnsafeGetRefAt(clip);
        var visible = clipState.Pixels;
        var options = command.GlyphOptions;
        visible = visible.Offset(new(-origin.Width, -origin.Height));

        // In a clip with tiles, only a glyph that is completely inside of them has an image.
        var inner = clipState.TileClip == 0 ? clip : clipState.Inner;
        var solid = _clips[inner].Solid.Offset(new(-origin.Width, -origin.Height));
        var near = new RectF64(visible.Left, visible.Top, visible.Right, visible.Bottom).Inflate(RoomOfGlyphs);
        var reach = near.Inflate(SmallGlyphs.Reach);
        var hasFarInk = run.ReachOfGlyphs >= SmallGlyphs.Reach / SmallGlyphs.MaxSize;
        var places = SmallGlyphs.GetPlaces(matrix, options, span.IsVertical);
        var look = SmallGlyphs.GetLook(_textLook, matrix, options, places);
        var first = new Point32(visible.Left - SmallGlyphs.MaxWidth, visible.Top - SmallGlyphs.MaxWidth);
        var source = span.Source;
        var strike = _cache.GetStrike(source, matrix, look);
        var glyphs = span.Glyphs;
        var positions = span.Positions;
        var draw = -1;
        var tileStrike = 0UL;
        for (var i = 0; i < glyphs.Length && TryTakeGlyph(); i++)
        {
            var position = toPlace.Transform(positions[i]);
            if (!reach.Contains(position))
            {
                // No image reaches the view from here, but an outline that is far away from its origin does. No common font has one, and a long
                // line has many glyphs outside of the view.
                if (hasFarInk && matrix.TransformBounds(source.GetBounds(glyphs[i])).Offset(position - default(PointF64)).IntersectsWith(near))
                {
                    AddGlyphOrPainting(span, i, ref tileStrike, matrix, SmallGlyphs.RoundPosition(position, places) + origin, content, command, transform, ref color, isOpaque, clip, look.IsFitted);
                    draw = -1;
                }
                continue;
            }
            ref readonly var image = ref GetGlyph(strike, source, glyphs[i], matrix, look, places, ref position, out var place);
            if (image.Size == 0)
            {
                continue;
            }

            var onScreen = new PointF64(position.X + origin.Width, position.Y + origin.Height);
            if (image.IsPainting)
            {
                AddPainting(span, i, matrix, onScreen, content, command, transform, ref color, clip);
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
                AddGlyph(ref tileStrike, source, glyphs[i], matrix, onScreen, color, isOpaque, cell == ClipCell.Inside ? inner : clip, look.IsFitted);
                draw = -1;
                continue;
            }

            if (draw < 0)
            {
                draw = Draws.Count;
                Draws.Add(new(color, first + origin, inner, GetWeight(look)));
            }
            Instances.Add(GpuInstance.CreateGlyph(pixels.Left - first.X, pixels.Top - first.Y, image.Size, image.Place, draw));
        }
    }

    private uint GetWeight(GlyphLook look) => look.Order == SubpixelOrder.None ? _textWeight : _textWeight | GpuDraw.HasSubpixels;

    private ref readonly GlyphImage GetGlyph(
        uint strike, GlyphSource source, uint glyph, in Matrix3x2F64 matrix, GlyphLook look, GlyphPlaces places, ref PointF64 position, out Point32 place)
    {
        position = SmallGlyphs.RoundPosition(position, places);
        return ref _cache.GetImage(strike, source, glyph, SmallGlyphs.GetFraction(position, out place), matrix, look);
    }

    /// <summary>Gets the bytes charged for cached runs of glyphs.</summary>
    internal long RunBytes => (long)_keptGlyphs * Unsafe.SizeOf<GpuInstance>();

    /// <summary>Discards the places of glyphs kept for whole runs.</summary>
    internal void FreeRuns()
    {
        _runs.Clear();
        _keptGlyphs = 0;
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

        // Another run can have the same hash code, which has 26 bits. That one is then kept when it is drawn for the first time, which changes no pixel.
        if (seen.Hash != hash)
        {
            // Several runs can have the same place. A run has it until the next frame ends, and is kept there if it comes back. If each one took it from the one
            // before it, none of them would ever be kept.
            if (_frame - seen.Frame > 1)
            {
                seen = (hash, _frame);
            }
            return null;
        }
        seen = (0, _frame - 2); // Free for the next one

        _keptGlyphs += run.Count;
        if (_keptGlyphs > MaxKeptGlyphs)
        {
            FreeRuns();
            _keptGlyphs = run.Count;
        }
        images = new() { Generation = -1 };
        _runs.Add(run, images);
        return images;
    }

    // Finds the images of all glyphs, also of those that nobody sees now.
    private void Complete(RunImages images, GlyphRun run, in Matrix3x2F64 matrix, in Matrix3x2F64 toPlace, GlyphOptions options)
    {
        const int maxDistance = 1 << 28;
        var places = SmallGlyphs.GetPlaces(matrix, options, run.IsVertical);
        var look = SmallGlyphs.GetLook(_textLook, matrix, options, places);
        (images.Matrix, images.TextLook, images.Options, images.Fraction, images.Look) = (matrix, _textLook, options, new(toPlace.M31, toPlace.M32), look);
        (images.Generation, images.IsComplete, images.Count) = (_cache.Generation, false, 0);
        var all = toPlace.TransformBounds(run.Bounds).Inflate(SmallGlyphs.Reach);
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
            ref readonly var image = ref GetGlyph(strike, run.Source, glyphs[i], matrix, look, places, ref position, out var place);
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
        in GlyphSpan span, int index, ref ulong strike, in Matrix3x2F64 matrix, PointF64 position, in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform,
        ref Vector4 color, bool isOpaque, int clip, bool isFitted = false)
    {
        if (_cache.IsPainting(span.Source, span.Glyphs[index]))
        {
            AddPainting(span, index, matrix, position, content, command, transform, ref color, clip);
        }
        else
        {
            AddGlyph(ref strike, span.Source, span.Glyphs[index], matrix, position, color, isOpaque, clip, isFitted);
        }
    }

    // One glyph with colors of its own. Its bitmap needs a paint, and the one of the text can be the last that has a place.
    private void AddPainting(
        in GlyphSpan span, int index, in Matrix3x2F64 matrix, PointF64 position, in PictureContent content, in PictureCommand text, in Matrix3x2F64 transform, ref Vector4 color, int clip)
    {
        if (Paints.IsFull)
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }
        var textColor = content.GetTextColor(text);
        if (_cache.Paintings.Get(span.Source, span.Glyphs[index], textColor) is not { } picture)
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
            if (!RectF64.Intersect(picture.GetBoundsInPixels(toPixels), _clips[clip].Rect).IsEmpty)
            {
                command = command.MultiplyOpacity(textColor.A);
                Add(picture.Content with { Commands = new(in command) }, toPixels, clip);
            }
        }
        else
        {
            AddLayer(picture.Content, picture.GetBoundsInPixels(toPixels), textColor.A, isSeamless: false, toPixels, clip);
        }

        // A texture belongs to the draws that follow its paint in the same pass and the same batch. What was drawn here can be in another one.
        if (text.HasSource && content.GetSource(text) is ImagePattern && !Paints.IsFull)
        {
            color = AddPaint(content, text, transform, span.Glyphs.Length - index - 1);
        }
    }

    // One glyph with the tiles of its outline. All glyphs of a run with the same matrix have the same strike, which is 0 until the first one needs it.
    [SkipLocalsInit]
    private void AddGlyph(
        ref ulong strike, GlyphSource source, uint glyph, in Matrix3x2F64 matrix, PointF64 position, in Vector4 color, bool isOpaque, int clip, bool isFitted = false)
    {
        var bounds = SmallGlyphs.GetBounds(source, glyph, matrix, isFitted);
        var placement = new TilePlacement(bounds, null, new(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y), _clips[clip].Pixels);
        if (placement.Visible.IsEmpty)
        {
            return;
        }
        if (!TryReserveInnerDraw(clip))
        {
            AddLimit(RenderLimitKinds.Shapes);
            return;
        }

        if (strike == 0)
        {
            strike = _cache.GetTileStrike(source, matrix, isFitted);
        }
        var index = _cache.GetTiles(strike, source, glyph, placement, isFitted);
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
            AddWaiting(tiles);
        }
    }
}
