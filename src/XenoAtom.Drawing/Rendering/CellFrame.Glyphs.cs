// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Collections;

namespace XenoAtom.Drawing;

/// <summary>Where the image of a small glyph is.</summary>
/// <param name="Glyph">The index of the image in <see cref="CellFrame.Glyphs"/>.</param>
/// <param name="Left">The pixel of the target in which its first column is.</param>
/// <param name="Top">The one of its first row.</param>
internal readonly record struct CellGlyphPlace(int Glyph, int Left, int Top);

// The glyphs of a text. Small ones that are not turned are images, at the places of SmallGlyphs. The others are tiles, also all of a run that turns
// one of its glyphs. What has colors of its own, such as an emoji, is a picture. Nothing here depends on the view of a part of a frame, except which items there are.
internal sealed partial class CellFrame
{
    private GlyphLook _textLook;

    // Whether the glyphs of other frames, and the ones below a cover, stay.
    private bool _keepsGlyphs = true;

    // Whether the picture of a glyph is added. A rectangle in it that covers everything must not remove what the rest of the text needs.
    private bool _isInPainting;

    /// <summary>The places of small glyphs.</summary>
    public UnsafeList<CellGlyphPlace> GlyphPlaces = new();

    /// <summary>Gets the images of small glyphs. They stay for the next frames.</summary>
    public CellGlyphs Glyphs { get; }

    /// <summary>Gets how much the weight of a text is corrected, from 0 to 1.</summary>
    public float TextWeight { get; private set; }

    /// <summary>Gets the image of an item that is a small glyph.</summary>
    /// <param name="item">The item.</param>
    /// <param name="place">Gets its place in the target.</param>
    public ref readonly CellGlyph GetGlyph(in CellItem item, out CellGlyphPlace place)
    {
        place = GlyphPlaces.UnsafeGetRefAt(item.Index);
        return ref Glyphs[place.Glyph];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddGlyphs(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var run = content.GetRun(command);
        if (RectF64.Intersect(transform.TransformBounds(run.Bounds).Inflate(PictureContent.RoomOfGlyphs), Clips[clip].Rect).IsEmpty)
        {
            return;
        }
        ref readonly var span = ref run.Span;
        var size = span.Size;
        var matrix = new Matrix3x2F64(transform.M11 * size, transform.M12 * size, transform.M21 * size, transform.M22 * size, 0, 0);

        // All glyphs have one paint. If there is no place for it, there is none for an item either.
        var text = IsFull ? default : CreateItem(content, command, transform);
        text.IsText = true;
        var textColor = content.GetTextColor(command);
        if (!span.Rotations.IsEmpty)
        {
            AddTurnedGlyphs(span, text, textColor, transform, clip);
            return;
        }
        if (SmallGlyphs.AreSmall(matrix))
        {
            AddSmallGlyphs(run, text, textColor, command.GlyphOptions, matrix, transform, clip);
            return;
        }
        var positions = span.Positions;
        for (var i = 0; i < positions.Length && TryTakeGlyph(); i++)
        {
            AddGlyphOrPainting(span, i, text, textColor, matrix, transform.Transform(positions[i]), clip, isFitted: false);
        }
    }

    // Each glyph has a matrix of its own. The paint is the one of the whole run, and does not turn.
    private void AddTurnedGlyphs(in GlyphSpan span, in CellItem text, Color textColor, in Matrix3x2F64 transform, int clip)
    {
        for (var i = 0; i < span.Glyphs.Length && TryTakeGlyph(); i++)
        {
            var toPixels = span.GetGlyphTransform(i) * transform;
            if (toPixels.IsFinite)
            {
                AddGlyphOrPainting(span, i, text, textColor, toPixels, new(toPixels.M31, toPixels.M32), clip, isFitted: false);
            }
        }
    }

    // Copies of a picture can draw the same run again and again, so each glyph counts as a command.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryTakeGlyph()
    {
        if (_commandsBeforeCheck == 0 && !RefillCommands())
        {
            AddLimit(RenderLimitKinds.Shapes);
            return false;
        }
        _commandsBeforeCheck--;
        return true;
    }

    private void AddSmallGlyphs(in PictureRun run, in CellItem text, Color textColor, GlyphOptions options, in Matrix3x2F64 matrix, in Matrix3x2F64 transform, int clip)
    {
        ref readonly var span = ref run.Span;
        var toPlace = SmallGlyphs.GetMatrixFromOrigin(transform, out var origin, out _);
        var places = SmallGlyphs.GetPlaces(matrix, options, span.IsVertical);
        var look = SmallGlyphs.GetLook(_textLook, matrix, options, places);
        var visible = Clips[clip].Pixels;
        RectF64 near = visible.Offset(new(-origin.Width, -origin.Height));
        near = near.Inflate(PictureContent.RoomOfGlyphs);
        var reach = near.Inflate(SmallGlyphs.Reach);

        // The same for the view, but with the real reach of these glyphs: those of the other parts of a frame need no place here.
        RectF64 seen = _view.Offset(new(-origin.Width, -origin.Height));
        var scale = Math.Max(Math.Abs(matrix.M11) + Math.Abs(matrix.M12), Math.Abs(matrix.M21) + Math.Abs(matrix.M22));
        seen = seen.Inflate(PictureContent.RoomOfGlyphs + run.ReachOfGlyphs * scale);
        var hasFarInk = run.ReachOfGlyphs >= SmallGlyphs.Reach / SmallGlyphs.MaxSize;
        var source = span.Source;
        uint? strike = null; // Also takes a place, so only for a glyph that is seen
        var glyphs = span.Glyphs;
        var positions = span.Positions;
        for (var i = 0; i < glyphs.Length && TryTakeGlyph(); i++)
        {
            var position = toPlace.Transform(positions[i]);
            if (!reach.Contains(position))
            {
                // No image reaches the clip from here, but an outline that is far away from its origin does. No common font has one.
                if (hasFarInk && matrix.TransformBounds(source.GetBounds(glyphs[i])).Offset(position - default(PointF64)).IntersectsWith(near))
                {
                    AddGlyphOrPainting(span, i, text, textColor, matrix, SmallGlyphs.RoundPosition(position, places) + origin, clip, look.IsFitted);
                }
                continue;
            }
            position = SmallGlyphs.RoundPosition(position, places);
            var fraction = SmallGlyphs.GetFraction(position, out var pixel);
            var isSeen = seen.Contains(position) && !_isLeftOut;
            var index = isSeen ? Glyphs.GetIndex(strike ??= Glyphs.GetStrike(source, matrix, look), source, glyphs[i], fraction, matrix, look) : -1;
            if (index < 0)
            {
                // It is in another part of the frame, or there is no place for it. The commands of a picture still count.
                if (_shared.Paintings.IsPainting(source, glyphs[i]))
                {
                    AddPainting(source, glyphs[i], textColor, matrix, position + origin, clip);
                }
                else if (isSeen)
                {
                    AddLimit(RenderLimitKinds.Shapes);
                }
                continue;
            }
            var image = Glyphs[index];
            switch (image.Kind)
            {
                case CellGlyphKind.Empty:
                    continue;
                case CellGlyphKind.Large:
                    AddGlyph(text, source, glyphs[i], matrix, position + origin, clip, look.IsFitted);
                    continue;
                case CellGlyphKind.Painting:
                    AddPainting(source, glyphs[i], textColor, matrix, position + origin, clip);
                    continue;
            }

            int left = pixel.X + image.Left + origin.Width, top = pixel.Y + image.Top + origin.Height;
            var pixels = Rect32.Intersect(Rect32.FromSize(left, top, image.Width, image.Height), visible);
            if (!pixels.IntersectsWith(_view) || !HasPlace())
            {
                continue;
            }
            ref readonly var state = ref Clips.UnsafeGetRefAt(clip);
            var isWhole = state.Solid.Contains(pixels);
            if (!isWhole)
            {
                // Only the samples of an outline say what is left of a pixel that both cut. It is at the same place, and gray. If the image has colors, or
                // if only the outline gets samples in this layer, the cells that the clip does not cut keep the image.
                var hasImageBeside = (look.Order != SubpixelOrder.None || _isSeamless) && HasTiles(clip);
                AddGlyph(text with { IsOnlyCut = hasImageBeside }, source, glyphs[i], matrix, position + origin, clip, look.IsFitted);
                if (!hasImageBeside)
                {
                    continue;
                }
            }
            if (Glyphs.TryUse(index, source, glyphs[i], fraction, matrix, look))
            {
                GlyphPlaces.Add(new(index, left, top));
                AddItem(text with { HasSubpixels = image.PartCount > 1 }, CellItemKind.Glyph, GlyphPlaces.Count - 1, pixels, clip);
            }
            else
            {
                AddLimit(RenderLimitKinds.Shapes);
            }
        }
    }

    // Which cells such a clip cuts is only known later.
    private bool HasTiles(int clip)
    {
        for (var i = Clips[clip].Shape; i != 0; i = Clips[i].Next)
        {
            if (Clips[i].Kind == CellClipKind.Tiles)
            {
                return true;
            }
        }
        return false;
    }

    // One glyph of which nothing is known.
    private void AddGlyphOrPainting(
        in GlyphSpan span, int index, in CellItem text, Color textColor, in Matrix3x2F64 matrix, PointF64 position, int clip, bool isFitted)
    {
        var glyph = span.Glyphs[index];
        if (_shared.Paintings.IsPainting(span.Source, glyph))
        {
            AddPainting(span.Source, glyph, textColor, matrix, position, clip);
        }
        else
        {
            AddGlyph(text, span.Source, glyph, matrix, position, clip, isFitted);
        }
    }

    // One glyph with colors of its own.
    private void AddPainting(GlyphSource source, uint glyph, Color textColor, in Matrix3x2F64 matrix, PointF64 position, int clip)
    {
        if (_shared.Paintings.Get(source, glyph, textColor) is not { } picture)
        {
            return;
        }
        var toPixels = new Matrix3x2F64(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y);
        var bounds = picture.GetBoundsInPixels(toPixels);
        if (RectF64.Intersect(bounds, Clips[clip].Rect).IsEmpty)
        {
            return;
        }
        var isInPainting = _isInPainting;
        _isInPainting = true;
        var alpha = Math.Min(textColor.A, 1);
        var hasOneCommand = picture.Content.Commands.Length == 1 && picture.Content.Commands[0].CanHaveOpacityOfLayer;
        if ((picture.Effects & ~PictureEffects.AlsoInLayers) != PictureEffects.None || (alpha < 1 && !hasOneCommand))
        {
            // A glyph changes nothing below it, and its parts can overlap.
            AddLayer(picture.Content, bounds, new() { Opacity = alpha }, toPixels, clip);
        }
        else if (alpha < 1)
        {
            var command = picture.Content.Commands[0].MultiplyOpacity(alpha);
            Add(picture.Content with { Commands = new(in command) }, toPixels, clip);
        }
        else
        {
            Add(picture.Content, toPixels, clip);
        }
        _isInPainting = isInPainting;
    }

    // One glyph with the tiles of its outline.
    private void AddGlyph(in CellItem text, GlyphSource source, uint glyph, in Matrix3x2F64 matrix, PointF64 position, int clip, bool isFitted)
    {
        var hasPlace = !IsFull;
        if (!hasPlace && !IsFirstWithoutPlace)
        {
            return;
        }
        var toPixels = new Matrix3x2F64(matrix.M11, matrix.M12, matrix.M21, matrix.M22, position.X, position.Y);
        if (GetPixels(SmallGlyphs.GetBounds(source, glyph, matrix, isFitted), null, toPixels, clip) is not { IsEmpty: false } pixels)
        {
            return;
        }
        if (hasPlace)
        {
            AddItem(text, CellItemKind.Tiles, _batch.Add(source, glyph, toPixels, Rect32.Intersect(pixels, GetView(clip)), isFitted), pixels, clip);
        }
        else
        {
            AddLimit(RenderLimitKinds.Shapes);
        }
    }
}
