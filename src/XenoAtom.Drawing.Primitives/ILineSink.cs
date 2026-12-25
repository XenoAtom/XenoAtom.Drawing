// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>Takes the lines that <see cref="PathFlattener"/> and <see cref="PathStroker"/> make.</summary>
/// <remarks>
/// <para>
/// Each contour comes as one <see cref="BeginContour"/>, one or more <see cref="AddLines"/>, and one <see cref="EndContour"/>. All points
/// are finite.
/// </para>
/// <para>
/// Write a sink as a struct, or as a <c>ref struct</c> that writes into a span: the compiler then makes code of its own for it, which calls
/// its methods without an interface. A <see cref="PathBuilder"/> is a sink too, which makes a path of the lines.
/// </para>
/// </remarks>
public interface ILineSink
{
    /// <summary>Starts a contour.</summary>
    /// <param name="start">Its first point.</param>
    void BeginContour(PointF64 start);

    /// <summary>Continues the contour with lines from its last point through each of these.</summary>
    /// <param name="points">The ends of the lines, at least one. They are only valid during the call.</param>
    void AddLines(scoped ReadOnlySpan<PointF64> points);

    /// <summary>Ends the contour.</summary>
    /// <param name="isClosed">
    /// Whether a line from the last point back to the first one belongs to it. That line is not among the others. To fill an area, close
    /// every contour.
    /// </param>
    void EndContour(bool isClosed);
}
