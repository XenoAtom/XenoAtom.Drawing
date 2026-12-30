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

    /// <summary>Gets whether a command draws a shape, a path, glyphs or an image, as most do. Their price is found without a call.</summary>
    /// <param name="command">The command.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsShape(in PictureCommand command) => command.Kind is <= PictureCommandKind.Path or PictureCommandKind.Glyphs or PictureCommandKind.Image or PictureCommandKind.ImageInParts;

    /// <summary>Gets what a command costs that neither is a layer nor has other commands in it.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    /// <param name="clipShapes">How many shapes its clip has: see <see cref="GetClipShapes"/>.</param>
    /// <param name="pixel">Gets the price of a pixel of it.</param>
    /// <returns>The price in the space of the command. The pixels of an image are not in it, nor the pictures of a filter.</returns>
    public static Work Get(in PictureContent content, in PictureCommand command, int clipShapes, out double pixel)
        => IsShape(command) ? GetShape(content, command, clipShapes, out pixel) : GetOther(content, command, clipShapes, out pixel);

    /// <summary>Gets what a command costs in the space of its content. A picture keeps this price, and a frame begins with the same one.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    /// <param name="work">The price in the space of the command.</param>
    /// <param name="pixel">The price of a pixel of it, or 0 if the clip does not matter.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work MoveToContent(in PictureContent content, in PictureCommand command, Work work, double pixel)
    {
        if (command.Transform != 0)
        {
            work = work.Transform(content.Transforms[command.Transform - 1]);
        }

        // Each glyph can fill the whole clip, and a backdrop also reads what is around it
        if (command.Clip != 0 && pixel > 0 && command.Kind is not (PictureCommandKind.Glyphs or PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer)
            && content.GetClip(command.Clip).Bounds is { IsFinite: true } clip)
        {
            work = work with { Areas = Math.Min(work.Areas, clip.Width * clip.Height * pixel) };
        }
        return work;
    }

    /// <summary>
    /// Gets what it costs to see how much of a command is visible: a look at each of its edges or glyphs. It is a part of its price, and a frame pays it before the look.
    /// </summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double GetLook(in PictureContent content, in PictureCommand command) => command.Kind switch
    {
        PictureCommandKind.Path => Unsafe.As<GeometryPath>(content.Objects[command.Shape]).GetSize().EdgeCount * WorkPrices.Edge,
        PictureCommandKind.Glyphs => Unsafe.As<GlyphRun>(content.Objects[command.Shape]).Count * WorkPrices.HiddenGlyph,
        _ => 0,
    };

    /// <summary>The same for a command that <see cref="IsShape"/>.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    /// <param name="clipShapes">How many shapes its clip has.</param>
    /// <param name="pixel">Gets the price of a pixel of it.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Work GetShape(in PictureContent content, in PictureCommand command, int clipShapes, out double pixel)
    {
        var kind = command.Kind;
        var isRect = kind is PictureCommandKind.Rect or PictureCommandKind.Image or PictureCommandKind.ImageInParts;
        var (things, one) = (WorkPrices.Command, WorkPrices.GetShapePixel(kind) + clipShapes * WorkPrices.ClipPixel);
        if (command.HasSource)
        {
            var (onceOfSource, pixelOfSource) = GetSource(content, command);
            things += onceOfSource;
            one += pixelOfSource;
        }
        pixel = one;
        Work work;
        if (kind == PictureCommandKind.Glyphs)
        {
            var run = Unsafe.As<GlyphRun>(content.Objects[command.Shape]);
            var (count, size) = ((double)run.Count, run.Size);
            work = new(count * WorkPrices.Glyph, count * size * WorkPrices.GlyphPixel, count * size * size * one);
            work = GlyphWork.TryGet(run, out var more) ? work + more : work;
            return new(things + work.Things, work.Lengths, work.Areas);
        }

        PathSize outline;
        double width, height;
        if (kind == PictureCommandKind.Path)
        {
            var path = Unsafe.As<GeometryPath>(content.Objects[command.Shape]);
            outline = path.GetSize();
            (width, height) = (path.Bounds.Width, path.Bounds.Height);
        }
        else
        {
            var numbers = content.Numbers.Slice(command.Shape, 4);
            (width, height) = (numbers[2] - numbers[0], numbers[3] - numbers[1]);
            outline = GetSizeOfShape(kind, width, height);
        }
        if (command.Stroke == 0)
        {
            work = isRect ? WorkPrices.GetArea(width, height, one) : WorkPrices.GetFill(outline, width, height, one);
            return new(things + work.Things, work.Lengths, work.Areas);
        }
        ref readonly var stroke = ref content.GetStroke(command.Stroke);
        work = stroke.Dashes.IsEmpty ? WorkPrices.GetStroke(outline, stroke, one, 0) : GetDashes(outline, stroke, one);
        work = kind is PictureCommandKind.Path or PictureCommandKind.Line ? work : work + WorkPrices.GetArea(width, height, one); // It counts for all pixels in it
        return new(things + work.Things, work.Lengths, work.Areas);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Work GetDashes(PathSize size, in Stroke stroke, double pixel)
        => stroke.Dashes.Length > MaxFreeDashes ? Work.Endless : WorkPrices.GetStroke(size, stroke, pixel, WorkPrices.GetDashCount(stroke, size.Length, size.ContourCount, size.ContourCount));

    // What a source costs once, and for each pixel.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (double Once, double Pixel) GetSource(in PictureContent content, in PictureCommand command)
    {
        if (command.IsImage)
        {
            return (0, WorkPrices.GetImagePixel(command.Filter));
        }
        var source = content.GetSource(command);
        return (WorkPrices.GetPaint(source), WorkPrices.GetPaintPixel(source));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Work GetOther(in PictureContent content, in PictureCommand command, int clipShapes, out double pixel)
    {
        pixel = WorkPrices.GetShapePixel(command.Kind) + clipShapes * WorkPrices.ClipPixel;
        var work = command.Kind switch
        {
            PictureCommandKind.Shadow => WorkPrices.GetArea(content.GetRect(command.Shape), pixel),
            PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer => GetBackdrop(content, command, ref pixel),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Kind, "A finished picture has no such command, or it has others in it."),
        };
        return work with { Things = work.Things + WorkPrices.Command };
    }

    /// <summary>Gets how much there is of the outline of a rectangle, a rounded one, an ellipse or a line.</summary>
    /// <param name="content">What has the command.</param>
    /// <param name="command">The command.</param>
    public static PathSize GetSizeOfShape(in PictureContent content, in PictureCommand command)
    {
        var bounds = content.GetRect(command.Shape);
        return GetSizeOfShape(command.Kind, bounds.Width, bounds.Height);
    }

    // The numbers of a line are its two ends, so its width and its height can be negative.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PathSize GetSizeOfShape(PictureCommandKind kind, double width, double height) => kind == PictureCommandKind.Line
        ? new(1, 1, Math.Sqrt(width * width + height * height))
        : new(kind == PictureCommandKind.Rect ? 4 : 8, 1, 2 * (width + height));

    private static Work GetBackdrop(in PictureContent content, in PictureCommand command, ref double pixel)
    {
        var filter = content.GetBackdrop(command.Shape);
        pixel += WorkPrices.GetFilterPixel(content, filter);
        var reach = content.GetReachOfBackdrop(command, Matrix3x2F64.Identity, blurQuality: null);
        var work = WorkPrices.GetArea(content.GetRect(command.Shape).Inflate(new InsetsF64(reach.Width, reach.Height)), pixel);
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
        if (layer.Style.BlendMode.ReachesOut())
        {
            return Work.Endless; // It changes all pixels in the clip around it, and only a frame knows how many these are
        }
        var work = WorkPrices.GetArea(RectF64.Union(layer.Bounds, content.GetOuterBounds(layer)), WorkPrices.GetLayerPixel(content, layer.Style));
        return work with { Things = work.Things + GetLayerAlone(content, layer.Style) };
    }

    /// <summary>Gets what a layer costs whatever its size, if it is not <see cref="PictureContent.IsOnlyMoved(in PictureCommand)"/>.</summary>
    /// <param name="content">What has the layer.</param>
    /// <param name="style">How it is drawn.</param>
    public static double GetLayerAlone(in PictureContent content, in PictureLayerStyle style) => WorkPrices.Group + WorkPrices.GetFilterSteps(content, style.Filter);

    /// <summary>Gets what a clip costs, whatever is drawn in it.</summary>
    /// <param name="content">What has the clip.</param>
    /// <param name="clip">The clip.</param>
    /// <returns>The price in the space of the content.</returns>
    public static Work GetClip(in PictureContent content, in PictureClip clip)
    {
        if (clip.Bounds.IsEmpty)
        {
            return new(WorkPrices.Command, 0, 0); // Nobody looks at its shape
        }
        if (clip.ShapeKind == PictureCommandKind.Paths)
        {
            var (sum, count) = (default(Work), content.GetPathCount(clip));
            for (var i = 0; i < count; i++)
            {
                var (path, _, transform) = content.GetPath(clip.Shape, i);
                sum += GetOutlineOfClip(path.Object!.GetSize()).Transform(transform);
            }
            return sum;
        }
        if (!clip.HasEdges)
        {
            return new(WorkPrices.Command, clip.Kind == PictureClipKind.None || !clip.Bounds.IsFinite ? 0 : (clip.Bounds.Width + clip.Bounds.Height) * WorkPrices.SidePixel, 0);
        }
        var work = GetOutlineOfClip(clip.ShapeKind == PictureCommandKind.Path
            ? ((GeometryPath)content.Objects[clip.Shape]).GetSize()
            : content.GetRect(clip.Shape) is var shape ? GetSizeOfShape(clip.ShapeKind, shape.Width, shape.Height) : default);
        return clip.Transform == 0 ? work : work.Transform(content.GetTransform(clip.Transform));
    }

    private static Work GetOutlineOfClip(PathSize size) => new(WorkPrices.Command + size.EdgeCount * WorkPrices.Edge, size.Length * WorkPrices.EdgePixel, 0);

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
