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
    private void* _rootContent;

    /// <summary>Draws all pending blurred layers in <paramref name="frame"/> and returns when all are complete.</summary>
    public void Draw(CellFrame frame, in PictureContent rootContent, out RenderLimitKinds omittedBy, out RenderLimitKinds reducedBy)
    {
        var count = frame.PendingBlurs.Length;
        if (count == 0)
        {
            (omittedBy, reducedBy) = (RenderLimitKinds.None, RenderLimitKinds.None);
            return;
        }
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
        for (var i = 0; i <= helperCount; i++)
        {
            _workers[i].ResetResults();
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
        (omittedBy, reducedBy) = (RenderLimitKinds.None, RenderLimitKinds.None);
        for (var i = 0; i < _workers.Length; i++)
        {
            omittedBy |= _workers[i].OmittedBy;
            reducedBy |= _workers[i].ReducedBy;
            _workers[i].ResetResults();
        }
    }

    protected override void Work(int chunk, int worker)
    {
        var frame = _frame!;
        ref readonly var item = ref frame.PendingBlurs[chunk];
        var steps = frame.PendingSteps.Slice(item.FirstStep, item.StepCount);
        var target = frame.Blurs[item.BlurIndex].Surface!;
        var owner = item.Owner is null ? Unsafe.AsRef<PictureContent>(_rootContent) : item.Owner.Content;
        var layerContent = owner.GetClosedContent(owner.GetLayer(item.LayerIndex));
        _workers[worker].Draw(in layerContent, in item, steps, target, Cancellation);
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

        public Worker(CellLimits limits)
        {
            _shared = new(limits);
            _renderer = new(limits, _shared);
        }

        public RenderLimitKinds OmittedBy;
        public RenderLimitKinds ReducedBy;

        public void ResetResults() => (OmittedBy, ReducedBy) = (RenderLimitKinds.None, RenderLimitKinds.None);

        public void Draw(in PictureContent content, in PendingBlur item, ReadOnlySpan<FilterStep> steps, LightSurface target, FrameCancellation? cancellation)
        {
            ref readonly var first = ref steps[steps.Length - 1];
            Prepare(ref _bufferA, _scratchA, first.Pixels);
            _shared.SetCancellation(cancellation);
            try
            {
                _shared.BeginPicture();
                _renderer.Result = default;
                _renderer.Frame.Clear();
                var hasContent = !item.Options.Cut.IsEmpty
                    && _renderer.Draw(content, item.Options, _scratchA.Pixels.Offset(item.Options.Way), new(_scratchA, item.Options.Way));
                OmittedBy |= _renderer.Result.OmittedBy;
                ReducedBy |= _renderer.Result.ReducedBy;
                _renderer.Frame.Clear();
                if (!hasContent)
                {
                    for (var y = target.Pixels.Top; y < target.Pixels.Bottom; y++)
                    {
                        target.GetRow(y).Clear();
                    }
                    return;
                }
                var current = _scratchA;
                for (var i = steps.Length - 2; i >= 0; i--)
                {
                    cancellation?.Check();
                    ref readonly var step = ref steps[i];
                    if (step.Kind == FilterStepKind.Copy)
                    {
                        continue;
                    }
                    LightSurface next;
                    if (i == 0)
                    {
                        next = target;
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
            }
        }

        private static void Prepare(ref Vector4[] buffer, LightSurface surface, Rect32 pixels)
        {
            var needed = pixels.Width * pixels.Height;
            if (buffer.Length < needed)
            {
                buffer = GC.AllocateUninitializedArray<Vector4>(needed);
            }
            surface.Begin(pixels, buffer, 0);
        }
    }
}
