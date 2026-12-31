// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Metal;

/// <summary>Metal cannot create or do something, such as when there is no memory.</summary>
public class MetalException : Exception
{
    /// <summary>Creates an exception.</summary>
    public MetalException() : base("A call of Metal has failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    /// <param name="message">What has failed.</param>
    public MetalException(string? message) : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    /// <param name="message">What has failed.</param>
    /// <param name="innerException">The cause.</param>
    public MetalException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}

/// <summary>The GPU is gone, or the system has taken it from this process. Create everything again with another device.</summary>
public sealed class MetalDeviceLostException : MetalException
{
    /// <summary>Creates an exception.</summary>
    public MetalDeviceLostException() : base("The device is lost.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    /// <param name="message">What has happened.</param>
    public MetalDeviceLostException(string? message) : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    /// <param name="message">What has happened.</param>
    /// <param name="innerException">The cause.</param>
    public MetalDeviceLostException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
