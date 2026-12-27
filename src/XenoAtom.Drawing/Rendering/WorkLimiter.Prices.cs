// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

// What a command costs at its place on the target.
partial class WorkLimiter
{
    // At the edges of the window, the room around a small thing can be more than the thing. It never costs more than with all of it visible.
    private static double GetSmaller(double bound, double price) => bound < price ? bound : price; // The bound can be NaN

    // An infinite or NaN price never fits.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryPay(double price)
    {
        if (!(price <= _left))
        {
            return false;
        }
        _left -= price;
        return true;
    }

    // All commands of a block at once, if the whole block can be seen, or nothing of it. This is never less than what its commands cost one by one.
    private bool TryPayBlock(in PictureContent content, in WorkBlock block, int count, in Space space, ref int clipsPaid)
    {
        if (block.IsWalked)
        {
            return false;
        }
        // One pixel more than for a command, so that no rounding makes one of them visible
        var bounds = space.Matrix.TransformBounds(block.Bounds).Inflate(PictureContent.RoomOfGlyphs + Room + 1);
        if (RectF64.Intersect(bounds, space.Visible).IsEmpty)
        {
            return TryPay(count * WorkPrices.HiddenCommand) && TryPayClips(content, block.ClipCount, space, ref clipsPaid); // The clips can still be visible
        }
        if (!space.Visible.Contains(bounds) || !TryPay(block.Work.Transform(space.Matrix).Total))
        {
            return false;
        }
        clipsPaid = Math.Max(clipsPaid, block.ClipCount);
        return true;
    }

    // The first command that uses a clip pays for it, and for all before it.
    private bool TryPayClips(in PictureContent content, int count, in Space space, ref int paid)
    {
        while (paid < count)
        {
            ref readonly var clip = ref content.Clips[paid];
            if (!TryPay(GetPriceOfClip(content, clip, space)))
            {
                return false;
            }
            paid++;
        }
        return true;
    }

    private double GetPriceOfClip(in PictureContent content, in PictureClip clip, in Space space)
    {
        var bounds = clip.Bounds.IsFinite ? space.Matrix.TransformBounds(clip.Bounds).Inflate(Room) : space.Visible;
        var seen = RectF64.Intersect(bounds, space.Visible);
        if (seen.IsEmpty)
        {
            return WorkPrices.HiddenCommand;
        }
        var price = CommandWork.GetClip(content, clip).Transform(space.Matrix).Total;
        if (price <= _small || (clip.ShapeKind != PictureCommandKind.Path && clip.ShapeKind != PictureCommandKind.Paths))
        {
            return price;
        }

        // The bounds have been cut by the clips around it, but not its path
        var (sum, count) = (0.0, content.GetPathCount(clip));
        for (var i = 0; i < count; i++)
        {
            var (path, _, transform) = clip.ShapeKind == PictureCommandKind.Paths
                ? content.GetPath(clip.Shape, i)
                : (content.GetPath(clip.ShapeKind, clip.Shape), clip.FillRule, content.GetTransform(clip.Transform));
            var size = path.Object!.GetSize();
            var matrix = transform * space.Matrix;
            sum += WorkPrices.Command + size.EdgeCount * WorkPrices.Edge + GetVisibleLength(path.Object, size, matrix, Work.GetScale(matrix), space.Visible).Pixels * WorkPrices.EdgePixel;
        }
        return GetSmaller(price, sum);
    }

    // A command that has nothing in it that could be cut.
    private bool TryPayShape(in PictureContent content, in PictureCommand command, int clipShapes, in Space space)
    {
        var matrix = command.Transform == 0 ? space.Matrix : content.Transforms[command.Transform - 1] * space.Matrix;
        var visible = command.Clip == 0 ? space.Visible : content.GetVisible(command, space.Matrix, space.Visible);
        var bounds = matrix.TransformBounds(command.HasGlyphs ? content.GetGlyphBounds(command) : content.GetBoundsOfShape(command)).Inflate(PictureContent.RoomOfGlyphs + Room);
        var isComplete = visible.Contains(bounds);
        var seen = isComplete ? bounds : RectF64.Intersect(bounds, visible);
        if (seen.IsEmpty)
        {
            return TryPay(WorkPrices.HiddenCommand);
        }
        return TryPay(GetPrice(content, command, matrix, clipShapes, seen, isComplete)) && (!command.HasSource || TryPayImage(content, command));
    }

    // Gets what a command costs without other pictures in it and without the pixels of an image.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private double GetPrice(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clipShapes, RectF64 seen, bool isComplete)
    {
        if (command.Stroke != 0 && content.GetStroke(command.Stroke).Dashes.Length is > CommandWork.MaxFreeDashes and var length && !TryPay(length * WorkPrices.DashLength))
        {
            return double.PositiveInfinity;
        }
        var work = CommandWork.Get(content, command, clipShapes, out var pixel).Transform(matrix);
        var price = work.Total;
        return price <= _small || (isComplete && double.IsFinite(price)) ? price : GetSmaller(price, GetVisiblePrice(content, command, matrix, seen, pixel));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private double GetVisiblePrice(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, RectF64 seen, double pixel)
    {
        var things = WorkPrices.Command + (command.HasSource && !command.IsImage ? WorkPrices.GetPaint(content.GetSource(command)) : 0);
        var area = seen.Width * seen.Height * pixel;
        switch (command.Kind)
        {
            case PictureCommandKind.Glyphs:
                return things + GetPriceOfGlyphs((GlyphRun)content.Objects[command.Shape], matrix, seen, pixel);
            case PictureCommandKind.Path:
                var path = (GeometryPath)content.Objects[command.Shape];
                return things + GetPriceOfOutline(content, command, path, path.GetSize(), matrix, seen, pixel);
            case PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                var reach = (SizeF64)content.GetReachOfBackdrop(command, matrix);
                var filter = content.GetBackdrop(command.Shape);
                return things + WorkPrices.Group + WorkPrices.GetFilterSteps(content, filter) + (seen.Width + 2 * reach.Width) * (seen.Height + 2 * reach.Height) * pixel;
            case PictureCommandKind.Image or PictureCommandKind.ImageInParts or PictureCommandKind.Shadow:
            case PictureCommandKind.Rect when command.Stroke == 0:
                return things + area;
            default:
                var price = GetPriceOfOutline(content, command, null, CommandWork.GetSizeOfShape(content, command), matrix, seen, pixel);
                return things + price + (command.Stroke == 0 ? 0 : area); // A renderer looks at the pixels in the stroke too
        }
    }

    // A path, or a shape without a dent that has none.
    private double GetPriceOfOutline(in PictureContent content, in PictureCommand command, GeometryPath? path, in PathSize size, in Matrix3x2F64 matrix, RectF64 seen, double pixel)
    {
        var (scale, around) = (Work.GetScale(matrix), 2 * (seen.Width + seen.Height));
        var window = seen;
        if (command.Stroke != 0)
        {
            window = window.Inflate(content.GetStroke(command.Stroke).GetReach(hasCorners: true) * scale);
        }
        (double Pixels, double Length) visible;
        if (path is not null)
        {
            visible = GetVisibleLength(path, size, matrix, scale, window);
        }
        else
        {
            // Nothing in a rectangle is longer than its sides, if it has no dent. In the other space, it can be longer by the smallest scale.
            var aroundWindow = 2 * (window.Width + window.Height);
            visible = (Math.Min(size.Length * scale, aroundWindow), Math.Min(size.Length, aroundWindow * scale / Math.Abs(matrix.Determinant)));
        }
        return command.Stroke == 0
            ? pixel + size.EdgeCount * WorkPrices.Edge + visible.Pixels * WorkPrices.EdgePixel + (around + seen.Width * seen.Height) * pixel
            : WorkPrices.GetVisibleStroke(size, content.GetStroke(command.Stroke), scale, visible, seen, pixel);
    }

    // The lines of a path that can be seen. For many short ones, the edges cost more than the pixels, so they need no second look. If there are too many, nobody looks.
    private (double Pixels, double Length) GetVisibleLength(GeometryPath path, in PathSize size, in Matrix3x2F64 matrix, double scale, RectF64 window)
    {
        const double shortEdge = 4;
        if (size.EdgeCount * WorkPrices.Edge > _left)
        {
            return (double.PositiveInfinity, double.PositiveInfinity);
        }
        var length = size.Length * scale;
        return length <= size.EdgeCount * shortEdge || length * WorkPrices.EdgePixel <= _small || !window.IsFinite
            ? (length, size.Length)
            : PathData.GetVisibleLength(path.Verbs, path.Points, matrix, window);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double GetPriceOfGlyphs(GlyphRun run, in Matrix3x2F64 matrix, RectF64 seen, double pixel)
    {
        var (scale, count) = (Work.GetScale(matrix), 0);
        var window = seen.Inflate(run.ReachOfGlyphs * run.Size * scale + Room);
        foreach (var position in run.Positions)
        {
            count += window.Contains(matrix.Transform(position)) ? 1 : 0;
        }
        var size = run.Size * scale;
        var glyph = WorkPrices.Glyph + Math.Min(size, seen.Width + seen.Height) * WorkPrices.GlyphPixel + Math.Min(size * size, seen.Width * seen.Height) * pixel;
        return run.Count * WorkPrices.HiddenGlyph + count * glyph + (GlyphWork.TryGet(run, out var more) ? more.Transform(matrix).Total : 0);
    }

    // Gets the page of a plane with perspective, which is as large in both renderers, and what it costs to draw it and to show it. It is 0 if nobody can see it.
    private static (Space Page, double Price) GetPage(in PictureLayer layer, in PlaneOptions options, in Matrix4x4F64 matrix, in Space around)
    {
        Span<PointF64> corners = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        var target = RectF64.Intersect(around.Target, new(-1e9, -1e9, 1e9, 1e9));
        if (!PlaneMath.TryPlanPage(layer.Bounds, layer.ClipReach, matrix, options, target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, corners, out var count, out var plan)
            || RectF64.Intersect(PlaneMath.ComputePolygonBounds(corners[..count]), around.Visible) is not { IsEmpty: false } seen)
        {
            return default;
        }
        var all = new RectF64(0, 0, plan.PageWidth, plan.PageHeight);
        return (new(plan.ContentToPage, all, all), WorkPrices.GetPage((double)plan.PageWidth * plan.PageHeight, seen));
    }

    // The same for a plane of a space without perspective. Its page has the pixels of the target, and starts at a multiple of 16 of them.
    private static (Space Page, double Price) GetFlatPage(RectF64 bounds, in Matrix3x2F64 matrix, in Space around)
    {
        var seen = RectF64.Intersect(bounds, around.Visible);
        return seen.IsEmpty ? default : (around with { Matrix = matrix, Visible = seen }, WorkPrices.GetPage(Math.Min((seen.Width + 16) * (seen.Height + 16), PlaneMath.MaxPagePixels), seen));
    }

    // What a space costs besides its planes. It sorts them, and cuts the ones that cross into pieces. A group of them is a layer, and looks at all clips of the space.
    private bool TryPayGroupsOfSpace(in PictureContent planes, int count, in Space space, double pixels)
    {
        var pairs = count * (count - 1.0) / 2;
        var pieces = count + Math.Min(pairs + pairs * (count - 2) / 3, PlaneSpace.MaxPieces); // The others cut a plane along lines, and also where two lines cross
        var groups = Math.Min(count, PlaneSpace.MaxSplitPlanes) / 2;
        if (!TryPay(pieces * WorkPrices.PlanePiece + groups * (WorkPrices.Group + pixels)))
        {
            return false;
        }
        var (before, clipsPaid) = (_left, 0);
        return TryPayClips(planes, planes.Clips.Length, space, ref clipsPaid) && TryPay((before - _left) * groups);
    }

    // The pixels of an image are read once in a frame, whatever draws them. With another limit for its headroom, its colors are found again.
    private bool TryPayImage(in PictureContent content, in PictureCommand command)
    {
        if (FrameSlots.GetImage(content, command) is not { } source || _slots!.GetDrawn(source, needsAllPixels: false) is not { } image)
        {
            return true; // A gradient, or a slot that shows nothing
        }
        var (pixels, pixel) = (WorkPrices.GetPixelCount(image.Size), WorkPrices.GetPixelOf(image));
        var price = pixels * pixel;
        if (image is not PictureImage && pixels > WorkPrices.MaxPixelsOfWholeImage)
        {
            var size = image.Size;
            var part = command.Kind == PictureCommandKind.Image ? content.GetImageRects(command.Shape).Source : new(0, 0, size.Width, size.Height);
            return TryPay(Math.Min(price, WorkPrices.GetArea(part, pixel).Total));
        }
        var key = (image.Id, WorkPrices.GetHeadroom(content, command, image), _payer);
        if (!_images.Add(key))
        {
            return true;
        }
        if (TryPay(price) && (image is not PictureImage picture || TryPayPicture(picture)))
        {
            return true;
        }
        _images.Remove(key); // The command is left out, so another one can still need it
        return false;
    }

    // An image is drawn as a whole, before the frame.
    private bool TryPayPicture(PictureImage image)
    {
        var (matrix, all) = (image.GetMatrix(image.PixelSize), new RectF64(0, 0, image.PixelSize.Width, image.PixelSize.Height));
        if (TryPay(PictureWork.Get(image.Picture).Total.Transform(matrix).Total))
        {
            return true;
        }
        PictureLayers? overlay = null;
        return Walk(image.Picture.Content, -1, new(matrix, all, all), Modes.Pays, ref overlay).Reason != Reasons.Limit;
    }
}
