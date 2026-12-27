// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>The pipelines for a target. The last item can draw everything, but takes longer for each pixel than the others.</summary>
/// <remarks>
/// <para>
/// To create an item takes longer than a frame. So a frame only creates the one that it needs. Then a thread of the thread pool creates the last one,
/// which can draw everything, or the first gradient or image would stop an animation. A frame whose own item is missing takes one that can draw the same,
/// and the other thread creates the missing one for the frames after it. So nothing is created that no frame needs, except for the last item.
/// </para>
/// <para>One thread at a time can use a set, and any other one can call <see cref="GetExact"/> meanwhile.</para>
/// </remarks>
/// <typeparam name="T">The type of an item, which has the pipelines for a kind of frame.</typeparam>
/// <param name="create">Creates an item. Several threads can call it at the same time, each one for another item.</param>
/// <param name="count">The number of items.</param>
/// <param name="isChain">Whether each item can also draw all that the ones before it can, and not only the last one.</param>
internal sealed class PipelineSet<T>(Func<int, T> create, int count, bool isChain = true) : IDisposable where T : class, IDisposable
{
    private readonly object _lock = new();
    private readonly T?[] _items = new T?[count];
    private readonly bool[] _isRequested = new bool[count]; // Only once, also if it fails
    private readonly Queue<int> _requests = new();
    private readonly bool[] _isInWork = new bool[count]; // What a thread creates now
    private bool _hasThread;
    private bool _isStopped;
    private bool _isDisposed;

    /// <summary>Gets the number of items that are there now.</summary>
    public int ItemCount
    {
        get
        {
            var count = 0;
            for (var i = 0; i < _items.Length; i++)
            {
                count += Volatile.Read(ref _items[i]) is null ? 0 : 1;
            }
            return count;
        }
    }

    /// <summary>Gets an item, or one that can draw the same if it is not there yet. If there is none, this call creates the item, and never waits for another one.</summary>
    /// <remarks>If this fails, the next call tries it again.</remarks>
    public T Get(int index)
    {
        if (Find(index) is { } item)
        {
            return item;
        }
        item = Create(index);
        Request(_items.Length - 1);
        return item;
    }

    /// <summary>Gets an item, and never a later one. If it is not there, this call creates it, or waits until another thread has created it.</summary>
    /// <remarks>If this fails, the next call tries it again.</remarks>
    public T GetExact(int index) => Volatile.Read(ref _items[index]) ?? Create(index);

    /// <summary>Gets an item, or one that can draw the same if it is not there yet. If there is none, the other thread creates the item for the next calls.</summary>
    public T? TryGet(int index)
    {
        var item = Find(index);
        if (item is null)
        {
            Request(index);
        }
        return item;
    }

    /// <summary>Gets whether an item is there.</summary>
    public bool Has(int index) => Volatile.Read(ref _items[index]) is not null;

    /// <summary>Lets the other thread begin no more items.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _isStopped = true;
        }
    }

    /// <summary>Disposes all items. This waits for those that other threads create now. After that, nothing creates one any more.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            (_isStopped, _isDisposed) = (true, true);
            while (_isInWork.Contains(true))
            {
                Monitor.Wait(_lock);
            }
            foreach (ref var item in _items.AsSpan())
            {
                item?.Dispose();
                item = null;
            }
        }
    }

    private T? Find(int index)
    {
        if (Volatile.Read(ref _items[index]) is { } item)
        {
            return item;
        }
        for (var i = isChain ? index + 1 : Math.Max(index + 1, _items.Length - 1); i < _items.Length; i++)
        {
            if (Volatile.Read(ref _items[i]) is { } later)
            {
                Request(index);
                return later;
            }
        }
        return null;
    }

    private T Create(int index)
    {
        lock (_lock)
        {
            while (_isInWork[index])
            {
                Monitor.Wait(_lock);
            }
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (_items[index] is { } ready)
            {
                return ready;
            }
            _isInWork[index] = true;
        }
        return CreateNow(index);
    }

    // For the thread that has said that the item is in work
    private T CreateNow(int index)
    {
        T? item = null;
        try
        {
            item = create(index);
        }
        finally
        {
            lock (_lock)
            {
                _items[index] = item;
                _isInWork[index] = false;
                Monitor.PulseAll(_lock);
            }
        }
        return item;
    }

    private void Request(int index)
    {
        if (_isRequested[index])
        {
            return;
        }
        _isRequested[index] = true;
        lock (_lock)
        {
            if (_items[index] is not null)
            {
                return;
            }
            _requests.Enqueue(index);
            if (_hasThread)
            {
                return;
            }
            _hasThread = true;
        }
        Task.Run(CreateRequested);
    }

    private void CreateRequested()
    {
        while (true)
        {
            int index;
            lock (_lock)
            {
                if (_isStopped || !_requests.TryDequeue(out index))
                {
                    _hasThread = false;
                    return;
                }
                if (_items[index] is not null || _isInWork[index])
                {
                    continue;
                }
                _isInWork[index] = true;
            }
            try
            {
                CreateNow(index);
            }
            catch
            {
                // A frame that needs it takes a later one, or creates it itself and gets the exception if this fails again.
            }
        }
    }
}
