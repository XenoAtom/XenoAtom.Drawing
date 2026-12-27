// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws the rows of the steps of a blur, and of the other passes of a filter. If there is enough to do, the thread pool helps.</summary>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
internal sealed class BlurRows(int costPerHelper) : SharedWork(maxHelpers: 0, costPerHelper)
{
    private const int RowsPerChunk = 16;

    // One for each thread.
    private BlurKernels[] _kernels = [new()];
    private FilterKernels[] _filters = [new()];
    private FilterPlan? _plan;
    private int _pass;
    private FilterStep _step;
    private FilterStep _before;
    private LightSurface? _source;
    private LightSurface? _second;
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
        var costOfPixel = 4 + BlurFormula.GetReachOfTaps(step.Blur.Variance) * (step.Blur.Slope == 0 ? 1 : 2);
        var chunkCount = (pixels.Height + RowsPerChunk - 1) / RowsPerChunk;
        var helperCount = GetHelperCount(chunkCount, (long)pixels.Width * pixels.Height * costOfPixel / 20);
        AddWorkers(helperCount);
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

    /// <summary>Draws a pass that has a program, and returns when it is done.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="pass">The index of the pass.</param>
    /// <param name="first">The first picture that it reads, or null if it has no pixels.</param>
    /// <param name="second">The second one, or null.</param>
    /// <param name="target">Gets the picture. It has the pixels of the pass.</param>
    public void Draw(FilterPlan plan, int pass, LightSurface? first, LightSurface? second, LightSurface target)
    {
        // About a nanosecond for each operation. The conversions take longer, and a matrix has five items.
        var pixels = target.Pixels;
        var chunkCount = (pixels.Height + RowsPerChunk - 1) / RowsPerChunk;
        var helperCount = GetHelperCount(chunkCount, (long)pixels.Width * pixels.Height * plan.Passes[pass].ItemCount);
        AddWorkers(helperCount);
        (_plan, _pass, _source, _second, _target) = (plan, pass, first, second, target);
        try
        {
            DoAll(chunkCount, helperCount);
        }
        finally
        {
            (_plan, _source, _second, _target) = (null, null, null, null);
        }
    }

    // A thread that is late from an earlier step can take rows of this one, which can be of the other kind. So both have all workers that there ever were.
    private void AddWorkers(int helperCount)
    {
        while (_kernels.Length <= helperCount)
        {
            ObjectArray.Add(ref _kernels, new());
        }
        while (_filters.Length <= helperCount)
        {
            ObjectArray.Add(ref _filters, new());
        }
    }

    /// <summary>Gets the bytes of the lists that the programs needed on all threads since the last call.</summary>
    public long TakeListSize()
    {
        var size = 0L;
        foreach (var filter in _filters)
        {
            size += filter.TakeListSize();
        }
        return size;
    }

    protected override void Work(int chunk, int worker)
    {
        var pixels = _target!.Pixels;
        var first = pixels.Top + chunk * RowsPerChunk;
        var end = Math.Min(first + RowsPerChunk, pixels.Bottom);
        if (_plan is { } plan)
        {
            _filters[worker].Cancellation = Cancellation;
            _filters[worker].Draw(plan, plan.Passes[_pass], _source, _second, _target, first, end);
        }
        else
        {
            _kernels[worker].Draw(_step, _before, _source!, _target, first, end);
        }
    }
}
