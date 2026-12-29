// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Knows which pixels the draws of a frame change.</summary>
internal interface IDrawnPixels
{
    /// <summary>Adds the pixels that a draw changes, with the ones of the draws after it that must be in the same pass. They are in the page or target where it goes.</summary>
    /// <param name="draw">The draw.</param>
    /// <param name="pixels">Gets their rectangles.</param>
    /// <returns>The next draw that can be in another pass.</returns>
    int GetPixels(int draw, ref UnsafeList<Rect32> pixels);
}

// While a frame is built, each mode that reads what is below it ends the segment. With 20 cards that have such a mode, each ground is in the segment that has the
// mode of the card before it, so 20 segments follow each other. Here, these segments are the steps of a group, and each draw goes into the first step that is not
// before anything it touches: all grounds into one, and all modes into the next one. What touches each other keeps its order.
internal sealed partial class LayerPlan
{
    // How many draws are looked at for each step that this can save. On an Apple M4 Pro, they take about as long as a pass takes the processor, so the time that
    // the GPU saves is a gain.
    private const int MaxDrawsPerStep = 512;

    // The segments of a group, in their order.
    private UnsafeList<int> _steps = new();

    // For each step that has draws, how many segments follow each other until it.
    private UnsafeList<int> _chainsOfSteps = new();

    // The layers that have ended in a group, and the step of the next draw.
    private UnsafeList<(int Segment, int Step)> _innerOfGroup = new();
    private UnsafeList<int> _readsOfGroup = new();
    private readonly StepCells _cells = new();
    private UnsafeList<Rect32> _pixels = new();

    // Where the draws of all groups go: from one draw on, until the next move or the end of its run.
    private UnsafeList<Move> _moves = new();

    // The lists before the moves.
    private UnsafeList<Run> _oldRuns = new();
    private UnsafeList<int> _oldEnded = new();

    private void MoveDraws(int drawCount, IDrawnPixels drawn)
    {
        _moves.Clear();
        for (var i = 0; i < _segments.Count; i++)
        {
            if (IsNextStep(i))
            {
                continue;
            }
            _steps.Clear();
            _steps.Add(i);
            for (var next = _segments[i].Reader; next >= 0 && _segments[next].Previous == _steps[_steps.Count - 1] && IsNextStep(next); next = _segments[next].Reader)
            {
                _steps.Add(next);
            }

            // Two steps have a mode that reads the first one, so they stay two.
            if (_steps.Count is > 2 and <= StepCells.MaxSteps)
            {
                var firstMove = _moves.Count;
                SetGroup(i + 1);
                if (IsWorthALook(i + 1, drawCount) && TryFindSteps(i + 1, drawCount, drawn) && TrySetChains(firstMove))
                {
                    MoveGroup(firstMove);
                }
                else
                {
                    SetGroup(0);
                    _moves.UnsafeSetCount(firstMove);
                }
            }
        }
        if (_moves.Count > 0)
        {
            _moves.AsSpan().Sort(static (left, right) => left.FirstDraw.CompareTo(right.FirstDraw));
            MoveRuns(drawCount);
            MoveUses();
            MoveEnds();
        }
    }

    // Whether draws of a segment can go into the one before it. They cannot if something reads what is there until then, or if they are seamless: their samples
    // belong together. And if the one before it has ended all pages, it must stay before what comes after it, or they could not share their memory.
    private bool IsNextStep(int segment)
    {
        ref readonly var next = ref _segments.UnsafeGetRefAt(segment);
        return next is { Previous: >= 0, IsSeamless: false } && _segments[next.Previous] is { End: SegmentEnd.Segment, IsSeamless: false, IsRead: false };
    }

    private void SetGroup(int group)
    {
        foreach (var step in _steps.AsSpan())
        {
            _segments[step].Group = group;
        }
    }

    // The modes are few, so they are looked at first. If all of them are above each other, they need all steps.
    private bool IsWorthALook(int group, int drawCount)
    {
        ref readonly var first = ref _segments[_steps[0]];
        var endRun = _segments[_steps[_steps.Count - 1]].EndRun;
        _cells.Clear(first.Page?.Size ?? _pageSize);
        var (stepCount, segment, end) = (1, _steps[0], GetRange(endRun - 1, drawCount).End);
        for (var i = FindUse(_runs[first.FirstRun].FirstDraw); i < _uses.Count && _uses[i].FirstDraw < end; i++)
        {
            ref readonly var use = ref _uses[i];
            if (use.Way == BlendWay.Copy && _segments[use.Segment].Group == group)
            {
                // The first mode of each later segment has something below it, or there would be no new one.
                var step = use.Segment == _steps[0] ? 0 : _cells.GetLast(use.Pixels, use.Segment == segment ? -1 : 0) + 1;
                _cells.Set(use.Pixels, step);
                (segment, stepCount) = (use.Segment, Math.Max(stepCount, step + 1));
            }
        }
        var drawsLeft = (long)MaxDrawsPerStep * (_steps.Count - stepCount);
        for (var i = first.FirstRun; i < endRun && drawsLeft > 0; i++)
        {
            if (_segments[_runs[i].Segment].Group == group)
            {
                var range = GetRange(i, drawCount);
                drawsLeft -= range.End - range.First;
            }
        }
        return drawsLeft > 0;
    }

    // Adds a move for the draws of a group, which has the number of a step in place of a segment. Returns false if they need all steps.
    private bool TryFindSteps(int group, int drawCount, IDrawnPixels drawn)
    {
        ref readonly var first = ref _segments[_steps[0]];
        _cells.Clear(first.Page?.Size ?? _pageSize);
        _chainsOfSteps.Clear();
        _innerOfGroup.Clear();
        var (innerCount, use, endRun) = (0, FindUse(_runs[first.FirstRun].FirstDraw), _segments[_steps[_steps.Count - 1]].EndRun);
        for (var i = first.FirstRun; i < endRun; i++)
        {
            var run = _runs[i];
            if (_segments[run.Segment].Group != group)
            {
                continue;
            }
            if (run.Inner >= 0)
            {
                _innerOfGroup.Add((run.Inner, 0));
            }
            var (firstMove, end) = (_moves.Count, GetRange(i, drawCount).End);
            for (int draw = run.FirstDraw, next; draw < end; draw = next)
            {
                while (use < _uses.Count && (_uses[use].FirstDraw < draw || _uses[use].EndDraw <= draw))
                {
                    use++;
                }
                _pixels.Clear();
                var readsBelow = false;
                if (use < _uses.Count && _uses[use].FirstDraw == draw)
                {
                    // Its tiles can reach out of its pixels, and these can have holes, as in a stroke. The first segment already is one pass, so all of it
                    // stays in the first step, also if such rectangles overlap.
                    ref readonly var part = ref _uses[use];
                    next = part.EndDraw;
                    readsBelow = part.Way == BlendWay.Copy && run.Segment != _steps[0];
                    _pixels.Add(part.Pixels);
                }
                else
                {
                    next = drawn.GetPixels(draw, ref _pixels);
                }
                if (next > end || !TryAddDraws(readsBelow, out var step))
                {
                    return false;
                }
                for (; innerCount < _innerOfGroup.Count; innerCount++)
                {
                    _innerOfGroup[innerCount].Step = step;
                }
                if (_moves.Count == firstMove || _moves[_moves.Count - 1].Segment != step)
                {
                    _moves.Add(new() { FirstDraw = draw, Segment = step });
                }
            }
        }
        _innerOfGroup.UnsafeSetCount(innerCount); // Nothing shows the others
        return _chainsOfSteps.Count > 0;
    }

    private bool TryAddDraws(bool readsBelow, out int step)
    {
        var last = -1;
        foreach (var pixels in _pixels.AsSpan())
        {
            last = _cells.GetLast(pixels, last);
        }
        step = readsBelow ? last + 1 : Math.Max(last, 0);
        if (step >= _steps.Count - 1)
        {
            return false;
        }
        if (step == _chainsOfSteps.Count)
        {
            _chainsOfSteps.Add(0);
        }
        foreach (var pixels in _pixels.AsSpan())
        {
            _cells.Set(pixels, step);
        }
        return true;
    }

    // Returns whether no more segments follow each other than before. A layer with many of them can go into an earlier step.
    private bool TrySetChains(int firstMove)
    {
        foreach (var (segment, step) in _innerOfGroup.AsSpan())
        {
            ref var chain = ref _chainsOfSteps[_segments[segment].ReadsBelow ? 0 : step];
            chain = Math.Max(chain, _segments[segment].Chain + 1);
        }
        _readsOfGroup.Clear();
        foreach (var step in _steps.AsSpan())
        {
            for (var read = _segments[step].FirstRead; read >= 0; read = _reads[read].Next)
            {
                _readsOfGroup.Add(read);
                ref var chain = ref _chainsOfSteps[_moves[FindMove(firstMove, _reads[read].Draw)].Segment];
                chain = Math.Max(chain, _segments[_reads[read].Source].Chain + 1);
            }
        }
        var last = _segments[_steps[0]].FirstChain - 1;
        foreach (var chain in _chainsOfSteps.AsSpan())
        {
            last = Math.Max(last + 1, chain);
        }
        return last <= _segments[_steps[_steps.Count - 1]].Chain;
    }

    // The last segments get the draws, so that they are as late as possible. Then layers beside each other share passes also if one of them had more segments.
    private void MoveGroup(int firstMove)
    {
        var steps = _steps.AsSpan()[(_steps.Count - _chainsOfSteps.Count)..];
        foreach (var step in _steps.AsSpan())
        {
            (_segments[step].HasDraws, _segments[step].FirstRead) = (false, -1);
        }
        foreach (var read in _readsOfGroup.AsSpan())
        {
            ref var segment = ref _segments[steps[_moves[FindMove(firstMove, _reads[read].Draw)].Segment]];
            (_reads[read].Next, segment.FirstRead) = (segment.FirstRead, read);
        }
        foreach (var (segment, step) in _innerOfGroup.AsSpan())
        {
            _segments[segment].Reader = steps[step];
            if (step > 0 && _segments[segment].ReadsBelow)
            {
                // It reads the page as it is before the first step, but would have the same time as this step. The segment after what it reads is the first of
                // the group, and all of this one stays in the first step. So the layer is never shown after the second step, and what is in it is over earlier.
                ref var first = ref _segments[steps[0]];
                _reads.Add((segment, -1, first.FirstRead));
                first.FirstRead = _reads.Count - 1;
            }
        }
        foreach (ref var move in _moves.AsSpan()[firstMove..])
        {
            move.Segment = steps[move.Segment];
            _segments[move.Segment].HasDraws = true;
        }
    }

    private void MoveRuns(int drawCount)
    {
        (_runs, _oldRuns) = (_oldRuns, _runs);
        _runs.Clear();
        var move = 0;
        for (var i = 0; i < _oldRuns.Count; i++)
        {
            var (run, end) = (_oldRuns[i], i + 1 < _oldRuns.Count ? _oldRuns[i + 1].FirstDraw : drawCount);
            if (_segments[run.Segment].Group == 0 || run.FirstDraw == end)
            {
                _runs.Add(run);
                continue;
            }
            for (; move < _moves.Count && _moves[move].FirstDraw < end; move++)
            {
                _runs.Add(new() { FirstDraw = _moves[move].FirstDraw, Segment = _moves[move].Segment, Inner = -1 });
            }
        }

        // A segment can have draws before its old first run.
        for (var i = _runs.Count - 1; i >= 0; i--)
        {
            _segments[_runs[i].Segment].FirstRun = i;
        }
    }

    private void MoveUses()
    {
        var move = 0;
        foreach (ref var use in _uses.AsSpan())
        {
            if (_segments[use.Segment].Group == 0)
            {
                continue;
            }
            while (move + 1 < _moves.Count && _moves[move + 1].FirstDraw <= use.FirstDraw)
            {
                move++;
            }
            use.Segment = _moves[move].Segment;
        }
    }

    // A step can need a layer that ended after it. Only the next step needs this one, so all of them can end where the last one does.
    private void MoveEnds()
    {
        (_ended, _oldEnded) = (_oldEnded, _ended);
        _ended.Clear();
        foreach (var segment in _oldEnded.AsSpan())
        {
            var (group, reader) = (_segments[segment].Group, _segments[segment].Reader);
            if (group == 0)
            {
                _ended.Add(segment);
            }
            else if (reader < 0 || _segments[reader].Group != group)
            {
                var first = _ended.Count;
                for (var step = segment; step >= 0 && _segments[step].Group == group; step = _segments[step].Previous)
                {
                    _ended.Add(step);
                }
                _ended.AsSpan()[first..].Reverse();
            }
        }
    }

    // The first use that has this draw or a later one.
    private int FindUse(int draw)
    {
        var (first, end) = (0, _uses.Count);
        while (first < end)
        {
            var middle = (first + end) >>> 1;
            (first, end) = _uses[middle].FirstDraw < draw ? (middle + 1, end) : (first, middle);
        }
        return first;
    }

    // The last move of a group until a draw. All of its moves come after the ones of other groups.
    private int FindMove(int firstMove, int draw)
    {
        var (first, end) = (firstMove, _moves.Count);
        while (first + 1 < end)
        {
            var middle = (first + end) >>> 1;
            (first, end) = _moves[middle].FirstDraw <= draw ? (middle, end) : (first, middle);
        }
        return first;
    }

    private struct Move
    {
        public int FirstDraw;

        /// <summary>The segment, or the number of its step until this is known.</summary>
        public int Segment;
    }
}
