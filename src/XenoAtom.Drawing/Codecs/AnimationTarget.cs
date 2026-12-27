// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Codecs;

/// <summary>A bitmap into which frames are written, and what it does not have yet.</summary>
internal sealed class AnimationTarget(WritableBitmap bitmap, RowWriter writer) : IDisposable
{
    // The revision after the last write. If it is another one, somebody else has written into the bitmap.
    private long _revision = -1;

    public WritableBitmap Bitmap { get; } = bitmap;

    /// <summary>Gets the area of the image, before it is turned, that has changed since the last write.</summary>
    public Rect32 Missing { get; set; }

    /// <summary>Copies what is missing.</summary>
    /// <returns>The area of the bitmap that has changed.</returns>
    public Rect32 Write(Animation animation, BitmapOrientation orientation)
    {
        var access = Bitmap.LockWrite();
        var changes = Rect32.Empty;
        try
        {
            var size = orientation.Turn(Bitmap.Size);
            var missing = Bitmap.Revision == _revision ? Missing : new(Point32.Zero, size);
            if (!missing.IsEmpty)
            {
                changes = orientation.Turn(missing, size);
                writer.SetTarget(Bitmap);
                animation.WriteRows(writer, missing.Top, missing.Bottom);
                writer.Flush();
            }
            Missing = Rect32.Empty;
        }
        finally
        {
            _revision = access.End(changes);
        }
        return changes;
    }

    public void Dispose() => writer.Dispose();
}
