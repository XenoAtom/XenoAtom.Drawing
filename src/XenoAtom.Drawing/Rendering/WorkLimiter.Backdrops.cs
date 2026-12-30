// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// What a backdrop costs because of what is below it. Without a GPU, each one paints again all that it reads. So with a thousand shapes below a thousand backdrops,
// a renderer paints a million of them.
partial class WorkLimiter
{
    private const int PartsPerSide = 16;
    private const int PartsPerRow = PartsPerSide + 1;
    private const int CellSize = 16;
    private const int MaxPartsOfSmall = 4;

    // Below a backdrop, a renderer paints each pixel. Otherwise, it finds one color for a cell that nothing divides.
    private const double PaintedAgain = 2;

    // Backdrops read whole cells of pixels.
    private const double RoomOfBackdrop = Room + 16;

    // The target in 16 x 16 parts, and what it costs to paint again what the pictures with a limit have in each of them until now. What a program draws itself does not
    // count. What is outside of the target belongs to the parts at its edges. The pages of planes have other pixels, but nothing gets cheaper if they count in these
    // parts too. The last number of each row of parts is what it costs to look at all that is in the row.
    private readonly double[] _painted = new double[PartsPerRow * PartsPerSide];
    private SizeF64 _part;
    private double _look;

    // Whether there is a backdrop that has to pay. Without one, nobody counts what is in the parts.
    private bool _hasBackdrops;

    // Whether a content has a backdrop that has to pay: one of a picture with a limit.
    private static bool HasCounted(PictureEffects effects, bool isPaid)
        => (effects & PictureEffects.HasBackdrop) != 0 && (isPaid || (effects & PictureEffects.HasLimitedBackdrop) != 0);

    // The same as Walk, for something whose backdrops only see what is in it: the frame, a layer that is not open, a plane or an image.
    private Rest WalkAlone(in PictureContent content, int layer, in Space space, Modes modes, ref PictureLayers? overlay)
    {
        // The backdrop of a layer is its first command, and sees what is below the layer. Then the others in the layer pay for this too.
        if (!HasCounted(content.Effects, (modes & Modes.Pays) != 0) || (_hasBackdrops && content.Commands is [{ Kind: PictureCommandKind.BackdropOfLayer }, ..]))
        {
            return Walk(content, layer, space, modes, ref overlay);
        }
        using var below = new PooledBuffer<double>(_painted.Length);
        var (hadBackdrops, isEstimate) = (_hasBackdrops, _isEstimate);
        _painted.CopyTo(below.Span);
        _painted.AsSpan().Clear();
        (_hasBackdrops, _isEstimate) = (true, false); // Blocks do not know what is below a backdrop
        var rest = Walk(content, layer, space, modes, ref overlay);
        for (var i = 0; i < _painted.Length; i++)
        {
            _painted[i] = below.Span[i] + (hadBackdrops ? _painted[i] : 0);
        }
        (_hasBackdrops, _isEstimate) = (hadBackdrops, isEstimate);
        return rest;
    }

    // Remembers something with many commands whose price is known, so that nobody has to look at them. Below a backdrop, their places have to be known too. So this is
    // only possible if all of it is in few parts.
    private bool TryPaintAll(RectF64 seen, double price)
    {
        if (!_hasBackdrops)
        {
            return true;
        }
        var parts = GetParts(seen);
        if (parts.Width * parts.Height > MaxPartsOfSmall)
        {
            return false;
        }
        for (var y = parts.Top; y < parts.Bottom; y++)
        {
            foreach (ref var part in _painted.AsSpan(y * PartsPerRow + parts.Left, parts.Width))
            {
                part += PaintedAgain * price;
            }
            _painted[y * PartsPerRow + PartsPerSide] += price / WorkPrices.Command * _look; // It has no more things than this
        }
        return true;
    }

    // Remembers something that has been paid. In no part, it costs more than all of it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Paint(RectF64 seen, double pixel, double price)
    {
        var parts = GetParts(seen);
        for (var y = parts.Top; y < parts.Bottom; y++)
        {
            var height = GetLength(seen.Top, seen.Bottom, y, _part.Height);
            for (var x = parts.Left; x < parts.Right; x++)
            {
                var width = GetLength(seen.Left, seen.Right, x, _part.Width);
                _painted[y * PartsPerRow + x] += WorkPrices.HiddenCommand + PaintedAgain * Math.Min(WorkPrices.GetArea(width, height, pixel).Total, price);
            }
            _painted[y * PartsPerRow + PartsPerSide] += _look;
        }

        // The first part and the last one have no end
        static double GetLength(double start, double end, int index, double length)
            => (index == PartsPerSide - 1 ? end : Math.Min(end, (index + 1) * length)) - (index == 0 ? start : Math.Max(start, index * length));
    }

    // The same for glyphs, which can all be at the same place. Each one is painted again where it is.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void PaintGlyphs(GlyphRun run, in Matrix3x2F64 matrix, RectF64 seen, bool isComplete, double price)
    {
        var reach = run.ReachOfGlyphs * run.Size * Work.GetScale(matrix) + Room;
        var window = seen.Inflate(reach);
        var count = run.Count;
        if (!isComplete)
        {
            count = 0;
            foreach (var position in run.Positions)
            {
                count += window.Contains(matrix.Transform(position)) ? 1 : 0;
            }
        }
        var one = PaintedAgain * price / Math.Max(count, 1);

        // In a line of text, some glyphs after each other are in the same parts. So these are only found for the first of them.
        var (parts, places) = (default(Rect32), default(RectF64));
        count = 0;
        foreach (var position in run.Positions)
        {
            var place = matrix.Transform(position);
            if (!isComplete && !window.Contains(place))
            {
                continue;
            }
            if (!places.Contains(place))
            {
                AddGlyphs(parts, count, one);
                parts = GetParts(new RectF64(place, place).Inflate(reach));
                var (left, right) = GetPlaces(parts.Left, parts.Right - 1, _part.Width, reach);
                var (top, bottom) = GetPlaces(parts.Top, parts.Bottom - 1, _part.Height, reach);
                (places, count) = (new(left, top, right, bottom), 0);
            }
            count++;
        }
        AddGlyphs(parts, count, one);

        // Where a glyph can be whose first part and last one are these. The ones at the edges have no end.
        static (double Start, double End) GetPlaces(int first, int last, double length, double reach)
            => (Math.Max(first == 0 ? double.NegativeInfinity : first * length + reach, last == 0 ? double.NegativeInfinity : last * length - reach),
                Math.Min(first == PartsPerSide - 1 ? double.PositiveInfinity : (first + 1) * length + reach, last == PartsPerSide - 1 ? double.PositiveInfinity : (last + 1) * length - reach));
    }

    private void AddGlyphs(Rect32 parts, int count, double price)
    {
        for (var y = parts.Top; y < parts.Bottom; y++)
        {
            foreach (ref var part in _painted.AsSpan(y * PartsPerRow + parts.Left, parts.Width))
            {
                part += count * price;
            }
            _painted[y * PartsPerRow + PartsPerSide] += count * _look;
        }
    }

    // What a backdrop paints again.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool TryPayBelow(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, in Space space, RectF64 seen)
    {
        // In a layer with a filter, it can have larger pixels: see PictureContent.GetReachBelow
        var reach = content.GetReachOfBackdrop(command, matrix, blurQuality: null);
        var (around, room) = (new SizeF64(-2 * space.Target.Left, -2 * space.Target.Top), RoomOfBackdrop);
        var parts = GetParts(seen.Inflate(new InsetsF64(reach.Width + around.Width + room, reach.Height + around.Height + room)));
        var sum = 0.0;
        for (var y = parts.Top; y < parts.Bottom; y++)
        {
            foreach (var part in _painted.AsSpan(y * PartsPerRow + parts.Left, parts.Width))
            {
                sum += part;
            }
            sum += _painted[y * PartsPerRow + PartsPerSide];
        }
        return TryPay(sum);
    }

    private Rect32 GetParts(RectF64 pixels)
    {
        return new(GetIndex(pixels.Left / _part.Width), GetIndex(pixels.Top / _part.Height), GetIndex(pixels.Right / _part.Width) + 1, GetIndex(pixels.Bottom / _part.Height) + 1);

        static int GetIndex(double part) => (int)Math.Clamp(part, 0, PartsPerSide - 1);
    }
}
