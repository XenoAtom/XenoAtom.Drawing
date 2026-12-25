// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>A file could not be decoded. No bitmap was made, not even a part of one.</summary>
public sealed class BitmapDecodeException : Exception
{
    /// <summary>Creates an exception.</summary>
    /// <param name="error">The kind of the failure.</param>
    /// <param name="message">What was wrong, for a person.</param>
    public BitmapDecodeException(BitmapDecodeError error, string message)
        : base(message)
    {
        Error = error;
    }

    /// <summary>Creates an exception that has another one as its reason.</summary>
    /// <param name="error">The kind of the failure.</param>
    /// <param name="message">What was wrong, for a person.</param>
    /// <param name="innerException">The reason.</param>
    public BitmapDecodeException(BitmapDecodeError error, string message, Exception? innerException)
        : base(message, innerException)
    {
        Error = error;
    }

    /// <summary>Gets the kind of the failure.</summary>
    public BitmapDecodeError Error { get; }
}
