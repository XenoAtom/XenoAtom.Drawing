// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Draws independent small blurred layers across worker threads.</summary>
/// <param name="limits">The limits for each worker renderer.</param>
/// <param name="costPerHelper">How much work there must be for each thread that helps.</param>
internal sealed unsafe class BlurBatchWork(CellLimits limits, int costPerHelper) : SharedWork(maxHelpers: 0, costPerHelper)
{
    private readonly CellLimits _workerLimits = limits.GetInner();
    private Worker[] _workers = [];
    private CellFrame? _frame;

    // Like CellRows._target, a ref struct on the caller's stack. DoAll joins every claimed chunk, even on failure.
    private void* _rootContent;

    /// <summary>Draws the pending layers. Returns false if one needs the ordinary walk in drawing order.</summary>
    public bool TryDraw(CellFrame frame, in PictureContent rootContent, CellShared shared)
    {
        var count = frame.PendingBlurs.Length;
        var totalCost = 0L;
        foreach (ref readonly var item in frame.PendingBlurs)
        {
            var first = frame.PendingSteps[item.FirstStep + item.StepCount - 1].Pixels;
            totalCost += Math.Max((long)first.Width * first.Height, 1024);
        }
        var helperCount = GetHelperCount(count, totalCost);
        while (_workers.Length <= helperCount)
        {
            ObjectArray.Add(ref _workers, new(_workerLimits));
        }
        // A late helper from a larger batch can participate, even after an interrupted frame.
        foreach (var worker in _workers)
        {
            worker.ResetResults();
        }
        _frame = frame;
        _rootContent = Unsafe.AsPointer(ref Unsafe.AsRef(in rootContent));
        try
        {
            DoAll(count, helperCount);
        }
        finally
        {
            _frame = null;
            _rootContent = null;
        }
        var complete = true;
        foreach (var worker in _workers)
        {
            complete &= !worker.NeedsWalk;
            shared.Surfaces.CountScratchPixels(worker.ScratchPixels);
            shared.Counters?.AddShapes(worker.DrawCalls, worker.NewShapes);
        }
        return complete;
    }

    /// <summary>Gets about how many bytes the workers needed since the last call.</summary>
    public long TakeListSize()
    {
        var size = 0L;
        foreach (var worker in _workers)
        {
            size += worker.TakeListSize();
        }
        return size;
    }

    protected override void Work(int chunk, int worker)
    {
        var frame = _frame!;
        ref readonly var item = ref frame.PendingBlurs[chunk];
        var steps = frame.PendingSteps.Slice(item.FirstStep, item.StepCount);
        var owner = item.Owner is null ? Unsafe.AsRef<PictureContent>(_rootContent) : item.Owner.Content;
        var layerContent = owner.GetContent(owner.GetLayer(item.LayerIndex), isClosed: true);
        _workers[worker].Draw(layerContent, item, steps, Cancellation);
    }

    private sealed class Worker
    {
        private readonly CellShared _shared;
        private readonly CellRenderer _renderer;
        private readonly BlurKernels _kernels = new();
        private readonly LightSurface _scratchA = new();
        private readonly LightSurface _scratchB = new();
        private Vector4[] _bufferA = [];
        private Vector4[] _bufferB = [];
        private int _largestA;
        private int _largestB;

        public Worker(CellLimits limits)
        {
            _shared = new(limits);
            _renderer = new(limits, _shared);
        }

        public bool NeedsWalk;
        public long ScratchPixels;
        public int DrawCalls;
        public int NewShapes;

        public void ResetResults() => (NeedsWalk, ScratchPixels, DrawCalls, NewShapes) = (false, 0, 0, 0);

        public long TakeListSize()
        {
            var size = _shared.TakeListSize() + (_largestA + _largestB) * LightSurface.BytesPerPixel;
            (_largestA, _largestB) = (0, 0);
            return size;
        }

        public void Draw(in PictureContent content, in PendingBlur item, ReadOnlySpan<FilterStep> steps, FrameCancellation? cancellation)
        {
            if (NeedsWalk)
            {
                return;
            }
            var pixels = steps[^1].Pixels.Offset(item.Options.Way);
            _shared.SetCancellation(cancellation);
            try
            {
                _shared.BeginPicture();
                _renderer.Result = default;
                if (!_renderer.TryBuild(content, item.Options, CellFrame.GetCells(pixels, item.Options.Visible))
                    || _renderer.Frame.Items.Count == 0 || _renderer.Result != default)
                {
                    NeedsWalk = true;
                    return;
                }
                DrawCalls += _renderer.Frame.Items.Count;
                NewShapes += _renderer.Frame.Batch.Count;
                Prepare(ref _bufferA, _scratchA, steps[^1].Pixels);
                _renderer.DrawRows(new(_scratchA, item.Options.Way));
                var current = _scratchA;
                for (var i = steps.Length - 2; i >= 0; i--)
                {
                    cancellation?.Check();
                    ref readonly var step = ref steps[i];
                    LightSurface next;
                    if (i == 0)
                    {
                        next = item.Target;
                    }
                    else if (ReferenceEquals(current, _scratchA))
                    {
                        Prepare(ref _bufferB, _scratchB, step.Pixels);
                        next = _scratchB;
                    }
                    else
                    {
                        Prepare(ref _bufferA, _scratchA, step.Pixels);
                        next = _scratchA;
                    }
                    _kernels.Draw(step, steps[i + 1], current, next, step.Pixels.Top, step.Pixels.Bottom);
                    current = next;
                }
            }
            finally
            {
                _shared.SetCancellation(null);
                _renderer.Frame.Clear();
            }
        }

        private void Prepare(ref Vector4[] buffer, LightSurface surface, Rect32 pixels)
        {
            var needed = pixels.Width * pixels.Height;
            ScratchPixels += LightSurfaces.GetCount(pixels);
            ref var largest = ref (ReferenceEquals(surface, _scratchA) ? ref _largestA : ref _largestB);
            largest = Math.Max(largest, needed);
            if (buffer.Length < needed)
            {
                buffer = GC.AllocateUninitializedArray<Vector4>(needed);
            }
            surface.Begin(pixels, buffer, 0);
        }
    }
}
