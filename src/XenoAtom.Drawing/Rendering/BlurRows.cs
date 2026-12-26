// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws the rows of the steps of a blur. If there is enough to do, the thread pool helps.</summary>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
internal sealed class BlurRows(int costPerHelper) : SharedWork(maxHelpers: 0, costPerHelper)
{
    private const int RowsPerChunk = 16;

    // One for each thread.
    private BlurKernels[] _kernels = [new()];
    private FilterStep _step;
    private FilterStep _before;
    private LightSurface? _source;
    private LightSurface? _target;

    /// <summary>Draws a step, and returns when it is done.</summary>
    /// <param name="step">The step. It is not a copy.</param>
    /// <param name="before">The step before it.</param>
    /// <param name="source">The picture of the step before.</param>
    /// <param name="target">Gets the picture. It has the pixels of the step.</param>
    public void Draw(in FilterStep step, in FilterStep before, LightSurface source, LightSurface target)
    {
        // About half a nanosecond for each pair of pixels that is added.
        var pixels = step.Pixels;
        var costOfPixel = 4 + BlurFormula.GetReachOfTaps(step.Variance);
        var chunkCount = (pixels.Height + RowsPerChunk - 1) / RowsPerChunk;
        var helperCount = GetHelperCount(chunkCount, (long)pixels.Width * pixels.Height * costOfPixel / 20);
        var first = _kernels.Length;
        if (first <= helperCount)
        {
            Array.Resize(ref _kernels, helperCount + 1);
            for (var i = first; i <= helperCount; i++)
            {
                _kernels[i] = new();
            }
        }
        (_step, _before, _source, _target) = (step, before, source, target);
        try
        {
            DoAll(chunkCount, helperCount);
        }
        finally
        {
            (_source, _target) = (null, null);
        }
    }

    protected override void Work(int chunk, int worker)
    {
        var first = _step.Pixels.Top + chunk * RowsPerChunk;
        _kernels[worker].Draw(_step, _before, _source!, _target!, first, Math.Min(first + RowsPerChunk, _step.Pixels.Bottom));
    }
}
