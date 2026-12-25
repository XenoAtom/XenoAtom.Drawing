// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Helpers;

internal static class StrokeExtensions
{
    // No miter is longer: larger paths have no outline.
    private const double MaxMiterLength = 1e70;

    /// <summary>Gets how far a stroke can be from its path.</summary>
    public static double GetReach(this in Stroke stroke, bool hasCorners)
    {
        var factor = stroke.Cap == LineCap.Square ? Math.Sqrt(2) : 1;
        if (hasCorners && stroke.Join == LineJoin.Miter && stroke.MiterLimit > factor)
        {
            factor = stroke.MiterLimit;
        }
        return Math.Min(stroke.Width * 0.5 * factor, Math.Max(stroke.Width, MaxMiterLength));
    }
}
