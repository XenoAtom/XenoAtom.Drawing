// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>One token for the frame and all its workers. The renderer reuses the scope after the last worker has finished.</summary>
internal sealed class FrameCancellation : IDisposable
{
    internal const int Interval = 4096;

    // A tall item can touch many rows. An item in a wide row can add an entry in every cell.
    public static int BatchSize(int length) => length <= 16 ? Interval : Math.Max(65536 / length, 1);

    private readonly CellShared _shared;
    private CancellationToken _token;

    public FrameCancellation(CellShared shared)
    {
        _shared = shared;
        CheckPath = Check;
    }

    public Action CheckPath { get; }

    public bool IsCancellationRequested => _token.IsCancellationRequested;

    public void Begin(CancellationToken token)
    {
        _token = token;
        _shared.SetCancellation(this);
    }

    public bool IsCancellation(OperationCanceledException error) => _token.IsCancellationRequested && error.CancellationToken == _token;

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
