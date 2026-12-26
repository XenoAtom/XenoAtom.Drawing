// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Vulkan;

/// <summary>
/// What a constructor creates on the GPU, until the end of the object. A constructor that fails disposes it, because its caller gets nothing to
/// dispose: a device can have no memory for the next object, or can be lost.
/// </summary>
internal sealed class OwnedObjects : IDisposable
{
    private readonly List<IDisposable> _objects = [];

    /// <summary>Adds an object.</summary>
    /// <returns>The same object.</returns>
    public T Add<T>(T item) where T : IDisposable
    {
        _objects.Add(item);
        return item;
    }

    /// <summary>Disposes all objects, the last one first.</summary>
    public void Dispose()
    {
        for (var i = _objects.Count - 1; i >= 0; i--)
        {
            _objects[i].Dispose();
        }
        _objects.Clear();
    }
}
