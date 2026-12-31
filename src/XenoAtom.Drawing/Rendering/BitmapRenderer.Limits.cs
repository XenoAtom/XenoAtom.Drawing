// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

// Everything that is drawn comes through here. Pictures with a limit are cut first, and the rest of the renderer only sees what is left of them.
partial class BitmapRenderer
{
    private FrameSlots? _slotsOfLimits; // If no history has read the slots

    private RenderResult Render(WritableBitmap target, in PictureContent content, in RenderOptions options, FrameSlots? slots, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_isRendering)
        {
            throw new InvalidOperationException("The renderer is already drawing a frame.");
        }
        options.CheckTarget();
        var output = OutputPlan.Resolve(target.Format, options, ref _outputPlan, cancellationToken);
        _isRendering = true;
        try
        {
            using var scope = _shared.BeginCancellation(cancellationToken);
            if ((content.Effects & PictureEffects.HasLimits) == 0)
            {
                return RenderAll(target, content, options, slots, output);
            }
            try
            {
                slots ??= _slotsOfLimits ??= new();
                return RenderAll(target, _shared.Limiter.Limit(content, options.Transform, target.Size, slots), options, slots, output);
            }
            finally
            {
                EndLimits();
            }
        }
        finally
        {
            _isRendering = false;
        }
    }

    private RenderResult Render(BitmapSpan target, in PictureContent content, in RenderOptions options, FrameSlots? slots, CancellationToken cancellationToken)
    {
        if (target.Size.Width <= 0)
        {
            throw new ArgumentException("The target has no pixels.", nameof(target));
        }
        if (_isRendering)
        {
            throw new InvalidOperationException("The renderer is already drawing a frame.");
        }
        options.CheckTarget();
        var output = OutputPlan.Resolve(target.Format, options, ref _outputPlan, cancellationToken);
        _isRendering = true;
        try
        {
            using var scope = _shared.BeginCancellation(cancellationToken);
            if ((content.Effects & PictureEffects.HasLimits) == 0)
            {
                return RenderAll(target, content, options, slots, output);
            }
            try
            {
                slots ??= _slotsOfLimits ??= new();
                return RenderAll(target, _shared.Limiter.Limit(content, options.Transform, target.Size, slots), options, slots, output);
            }
            finally
            {
                EndLimits();
            }
        }
        finally
        {
            _isRendering = false;
        }
    }

    private RenderResult DrawSurface(WritableBitmap bitmap, in PictureContent content, in RenderOptions options)
    {
        if (_isRendering)
        {
            throw new InvalidOperationException("The renderer is already drawing a frame.");
        }
        _isRendering = true;
        try
        {
            if ((content.Effects & PictureEffects.HasLimits) == 0)
            {
                return DrawAllToSurface(bitmap, content, options, null);
            }
            try
            {
                var slots = _slotsOfLimits ??= new();
                return DrawAllToSurface(bitmap, _shared.Limiter.Limit(content, options.Transform, bitmap.Size, slots), options, slots);
            }
            finally
            {
                EndLimits();
            }
        }
        finally
        {
            _isRendering = false;
        }
    }

    // Also after an exception, and before a frame that never began.
    private void EndLimits()
    {
        _shared.Limiter.Clear();
        _slotsOfLimits?.Clear();
    }
}
