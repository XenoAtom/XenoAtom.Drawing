// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

// Pictures with a limit of their own.
partial class CellFrame
{
    // How many of them the frame has until now
    private int _pictureCount;

    // A picture with a limit, or one that is cut. The first one leaves a part of everything for what comes after it, such as the toolbar of a browser: see
    // PictureReserve. No other picture pays for the question.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddRarePicture(in PictureContent content, in PictureCommand command, in Matrix3x2F64 transform, int clip)
    {
        var picture = content.GetPicture(command);
        if ((picture.Effects & PictureEffects.ReachesOut) == 0 && RectF64.Intersect(picture.GetBoundsInPixels(transform), Clips[clip].Rect).IsEmpty)
        {
            return;
        }
        if (command.MaxWork == 0)
        {
            Add(picture.Content, transform, clip);
            return;
        }
        Cancellation?.Check();
        var left = CommandsLeft;
        var (commands, clips, blurredPixels) = (PictureReserve.Take(ref left), PictureReserve.Take(ref _clipsLeft), PictureReserve.Take(ref _blurredPixelsLeft));
        CommandsLeft = left;
        var (maxItems, maxRowItems, maxClips, number, paints, glyphs) = (_maxItems, _maxRowItems, _maxClips, _batch.Picture, _paints.BeginPicture(), Glyphs.BeginPicture());
        (_maxItems, _maxRowItems, _maxClips) = (PictureReserve.GetMax(maxItems, Items.Count), PictureReserve.GetMax(maxRowItems, CountRowItems()), PictureReserve.GetMax(maxClips, Clips.Count));
        _sureItems = 0;
        var (surfaces, maxPixels) = (_shared.Surfaces, _shared.Surfaces.MaxUsedPixels);
        surfaces.MaxUsedPixels = PictureReserve.GetMax(maxPixels, _isCounting ? _needs[0].Kept : surfaces.UsedPixels + _pixelsOfBackdrops);
        _batch.Picture = _clipBatch.Picture = number == 0 ? ++_pictureCount : number;
        Add(picture.Content, transform, clip);
        Cancellation?.Check();
        (CommandsLeft, _clipsLeft, _blurredPixelsLeft) = (Math.Max(CommandsLeft, 0) + commands, _clipsLeft + clips, Math.Max(_blurredPixelsLeft, 0) + blurredPixels);
        (_maxClips, _batch.Picture, _clipBatch.Picture, surfaces.MaxUsedPixels) = (maxClips, number, number, maxPixels);

        // A part of a frame that is full has to stay so: it is divided, and then nothing is missing.
        if (!MustBeDivided)
        {
            (_maxItems, _maxRowItems, _sureItems) = (maxItems, maxRowItems, 0);
            _paints.EndPicture(paints);
            Glyphs.EndPicture(glyphs, keepsFull: _keepsGlyphs); // Then the frame is built again, without the glyphs of others
        }
    }
}
