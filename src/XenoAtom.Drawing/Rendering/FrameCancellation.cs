// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>One token for the frame and all its workers. The renderer reuses the scope after the last worker has finished.</summary>
internal sealed class FrameCancellation : IDisposable
{
    internal const int Interval = 4096;
    private CancellationToken _token;

    private readonly CellShared _shared;

    public FrameCancellation(CellShared shared)
    {
        _shared = shared;
        CheckPath = Check;
    }

    public Action CheckPath { get; }

    public void Begin(CancellationToken token)
    {
        _token = token;
        _shared.SetCancellation(this);
    }

    public void Check()
    {
        _shared.OnCancellationCheck?.Invoke();
        _token.ThrowIfCancellationRequested();
    }

    public void Dispose()
    {
        _shared.SetCancellation(null);
        _token = default;
    }
}
