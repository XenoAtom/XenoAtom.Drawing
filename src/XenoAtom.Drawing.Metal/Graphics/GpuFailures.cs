// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Pomme;
using static Pomme.Foundation;
using static Pomme.Metal;
using static Pomme.ObjCRuntime;

namespace XenoAtom.Drawing.Metal.Graphics;

/// <summary>Collects what the GPU could not do for a device. Any thread can use it.</summary>
/// <remarks>A command buffer of the application can outlive the device, and keeps this object. So it does not refer to the device.</remarks>
internal sealed unsafe class GpuFailures
{
    private static long s_lastKey;

    // Marks the command buffers that are counted. Another number for each object, because one command buffer can have commands of several devices.
    private readonly nint _key = (nint)Interlocked.Increment(ref s_lastKey);
    private readonly Lock _lock = new();
    private int _count;
    private bool _isLost;
    private bool _needsDepthMemory;

    /// <summary>Gets how many command buffers the GPU could not complete.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Gets whether the device cannot be used any more.</summary>
    public bool IsLost => Volatile.Read(ref _isLost);

    /// <summary>Gets whether a pass had, or can have had, too many shapes for a depth without memory.</summary>
    public bool NeedsDepthMemory => Volatile.Read(ref _needsDepthMemory);

    /// <summary>
    /// Metal calls this on a thread of its own, when a command buffer of the application is completed. It does so once for each picture that was drawn with the
    /// command buffer, and only the first call counts.
    /// </summary>
    public void OnCompleted(MTLCommandBufferProtocol commands)
    {
        if (commands.Status() == MTLCommandBufferStatus.MTLCommandBufferStatusError)
        {
            using var pool = new AutoreleasePool();
            lock (_lock)
            {
                // The mark is in the command buffer itself: another one can get the same address later
                var owner = new ObjCObject(commands.Handle);
                if (objc_getAssociatedObject(owner, (void*)_key).Handle != 0)
                {
                    return;
                }
                objc_setAssociatedObject(owner, (void*)_key, new(commands.Device().Handle), objc_AssociationPolicy.OBJC_ASSOCIATION_ASSIGN);
            }
            Add(GetCode(commands.Error()));
        }
    }

    /// <summary>Counts a failure.</summary>
    public void Add(MTLCommandBufferError error)
    {
        Learn(error);
        Interlocked.Increment(ref _count);
    }

    /// <summary>Uses what an error says, without counting it. This can happen several times for one error.</summary>
    public void Learn(MTLCommandBufferError error)
    {
        if (error is MTLCommandBufferError.MTLCommandBufferErrorAccessRevoked or MTLCommandBufferError.MTLCommandBufferErrorDeviceRemoved)
        {
            Volatile.Write(ref _isLost, true);
        }
        else if (error is MTLCommandBufferError.MTLCommandBufferErrorMemoryless or MTLCommandBufferError.MTLCommandBufferErrorTimeout)
        {
            // The GPU of a virtual Mac hangs instead of saying that there were too many shapes. After a second time, macOS ignores the whole queue.
            Volatile.Write(ref _needsDepthMemory, true);
        }
    }

    public static MTLCommandBufferError GetCode(NSError error) => error.Handle == 0 ? MTLCommandBufferError.MTLCommandBufferErrorInternal : (MTLCommandBufferError)error.Code();
}
