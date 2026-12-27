// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

/// <summary>Finds what the commands and the clips of finished pictures cost, with the numbers of <see cref="WorkPrices"/>.</summary>
internal static class CommandWork
{
    // As the renderers, which leave out a shape with more. A command pays for each of them.
    private const int MaxClipShapes = 64;

    // A stroke with more lengths is an attack, and a frame has to pay before it looks at them.
    public const int MaxFreeDashes = 64;

    /// <summary>Gets what a command costs that neither is a layer nor has other commands in it.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    /// <param name="clipShapes">How many shapes its clip has: see <see cref="GetClipShapes"/>.</param>
    /// <param name="pixel">Gets the price of a pixel of it.</param>
    /// <returns>The price in the space of the command. The pixels of an image are not in it, nor the pictures of a filter.</returns>
    public static Work Get(in PictureContent content, in PictureCommand command, int clipShapes, out double pixel)
    {
        pixel = WorkPrices.GetShapePixel(command.Kind) + clipShapes * WorkPrices.ClipPixel;
        var things = WorkPrices.Command;
        if (command.HasSource)
        {
            AddSource(content, command, ref things, ref pixel);
        }
        var work = command.Kind switch
        {
            PictureCommandKind.Rect when command.Stroke == 0 => WorkPrices.GetArea(content.GetRect(command.Shape), pixel),
            PictureCommandKind.Path => GetPath(content, command, pixel),
            PictureCommandKind.Glyphs => GetGlyphs((GlyphRun)content.Objects[command.Shape], pixel),
            PictureCommandKind.Rect or PictureCommandKind.UniformRoundedRect or PictureCommandKind.RoundedRect or PictureCommandKind.Ellipse or PictureCommandKind.Line => GetShape(content, command, pixel),
            PictureCommandKind.Image or PictureCommandKind.ImageInParts or PictureCommandKind.Shadow => WorkPrices.GetArea(content.GetRect(command.Shape), pixel),
            PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer => GetBackdrop(content, command, ref pixel),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Kind, "A finished picture has no such command, or it has others in it."),
        };
        return work with { Things = work.Things + things };
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddSource(in PictureContent content, in PictureCommand command, ref double things, ref double pixel)
    {
        if (command.IsImage)
        {
            pixel += WorkPrices.GetImagePixel(command.Filter);
            return;
        }
        var source = content.GetSource(command);
        things += WorkPrices.GetPaint(source);
        pixel += WorkPrices.GetPaintPixel(source);
    }

    private static Work GetPath(in PictureContent content, in PictureCommand command, double pixel)
    {
        var path = (GeometryPath)content.Objects[command.Shape];
        var size = path.GetSize();
        return command.Stroke == 0 ? WorkPrices.GetFill(size, path.Bounds, pixel) : GetStroke(size, content.GetStroke(command.Stroke), pixel);
    }

    private static Work GetStroke(in PathSize size, in Stroke stroke, double pixel)
        => stroke.Dashes.Length > MaxFreeDashes ? Work.Endless : WorkPrices.GetStroke(size, stroke, pixel, WorkPrices.GetDashCount(size, stroke));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Work GetGlyphs(GlyphRun run, double pixel)
    {
        var work = new Work(run.Count * WorkPrices.Glyph, run.Count * run.Size * WorkPrices.GlyphPixel, run.Count * run.Size * run.Size * pixel);
        return GlyphWork.TryGet(run, out var more) ? work + more : work;
    }

    // A renderer draws most of them with a formula, but in a seamless layer they are paths. A stroke counts for all pixels in it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Work GetShape(in PictureContent content, in PictureCommand command, double pixel)
    {
        if (command.Kind == PictureCommandKind.Line)
        {
            return GetStroke(GetSizeOfShape(content, command), content.GetStroke(command.Stroke), pixel);
        }
        var (rect, size) = (content.GetRect(command.Shape), GetSizeOfShape(content, command));
        return command.Stroke == 0
            ? WorkPrices.GetFill(size, rect, pixel)
            : GetStroke(size, content.GetStroke(command.Stroke), pixel) + WorkPrices.GetArea(rect, pixel);
    }

    /// <summary>Gets how much there is of the outline of a rectangle, a rounded one, an ellipse or a line.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    public static PathSize GetSizeOfShape(in PictureContent content, in PictureCommand command)
    {
        if (command.Kind == PictureCommandKind.Line)
        {
            var (from, to) = content.GetLine(command.Shape);
            return new(1, 1, Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y)));
        }
        var rect = content.GetRect(command.Shape);
        return new(command.Kind == PictureCommandKind.Rect ? 4 : 8, 1, 2 * (rect.Width + rect.Height));
    }

    private static Work GetBackdrop(in PictureContent content, in PictureCommand command, ref double pixel)
    {
        var filter = content.GetBackdrop(command.Shape);
        pixel += WorkPrices.GetFilterPixel(content, filter);
        var work = WorkPrices.GetArea(content.GetRect(command.Shape), pixel);
        return work with { Things = work.Things + WorkPrices.Group + WorkPrices.GetFilterSteps(content, filter) };
    }

    /// <summary>Gets what a layer costs, without what is in it and without the pictures of its filter.</summary>
    /// <param name="content">What has the layer.</param>
    /// <param name="command">The command that draws the layer.</param>
    /// <returns>The price in the space of the layer.</returns>
    public static Work GetLayer(in PictureContent content, in PictureCommand command)
    {
        if (content.IsOnlyMoved(command))
        {
            return new(WorkPrices.Command, 0, 0);
        }
        ref readonly var layer = ref content.GetLayer(command);
        var work = WorkPrices.GetArea(RectF64.Union(layer.Bounds, content.GetOuterBounds(layer)), WorkPrices.GetLayerPixel(content, layer.Style));
        return work with { Things = work.Things + GetLayerAlone(content, layer.Style) };
    }

    /// <summary>Gets what a layer costs whatever its size, if it is not <see cref="PictureContent.IsOnlyMoved"/>.</summary>
    /// <param name="content">What has the layer.</param>
    /// <param name="style">How it is drawn.</param>
    public static double GetLayerAlone(in PictureContent content, in PictureLayerStyle style) => WorkPrices.Group + WorkPrices.GetFilterSteps(content, style.Filter);

    /// <summary>Gets what a clip costs, whatever is drawn in it.</summary>
    /// <param name="content">What has the clip.</param>
    /// <param name="clip">The clip.</param>
    /// <returns>The price in the space of the content.</returns>
    public static Work GetClip(in PictureContent content, in PictureClip clip)
    {
        if (clip.ShapeKind == PictureCommandKind.Paths)
        {
            var (sum, count) = (default(Work), content.GetPathCount(clip));
            for (var i = 0; i < count; i++)
            {
                var (path, _, transform) = content.GetPath(clip.Shape, i);
                sum += GetClipPath(path.Object!).Transform(transform);
            }
            return sum;
        }
        var work = clip.ShapeKind == PictureCommandKind.Path ? GetClipPath((GeometryPath)content.Objects[clip.Shape]) : new(WorkPrices.Command, 0, 0);
        return clip.Transform == 0 ? work : work.Transform(content.GetTransform(clip.Transform));
    }

    private static Work GetClipPath(GeometryPath path)
    {
        var size = path.GetSize();
        return new(WorkPrices.Command + size.EdgeCount * WorkPrices.Edge, size.Length * WorkPrices.EdgePixel, 0);
    }

    /// <summary>Gets how many shapes hide something of each pixel in a clip and in the ones around it. A rectangle that is not turned needs none.</summary>
    /// <param name="content">What has the clip.</param>
    /// <param name="index">The index of the clip, starting with 0.</param>
    /// <param name="shapes">The numbers of the clips before it.</param>
    public static byte GetClipShapes(in PictureContent content, int index, ReadOnlySpan<byte> shapes)
    {
        ref readonly var clip = ref content.Clips[index];
        var outer = clip.Parent == 0 ? 0 : shapes[clip.Parent - 1];
        var isRect = clip.Kind == PictureClipKind.None
            || (clip.Kind == PictureClipKind.Inside && clip.ShapeKind == PictureCommandKind.Rect && (clip.Transform == 0 || content.GetTransform(clip.Transform).IsAxisAligned));
        return (byte)Math.Min(MaxClipShapes, isRect ? outer : outer + 1);
    }
}
