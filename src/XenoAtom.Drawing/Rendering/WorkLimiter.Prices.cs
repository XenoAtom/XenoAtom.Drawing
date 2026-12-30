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

    // All commands of a block at once, if nobody can see any of them: this is exactly what they cost one by one. For an estimate also if the whole block can be seen,
    // which is never less than what they cost.
    private bool TryPayBlock(in PictureContent content, in WorkBlock block, ReadOnlySpan<PictureCommand> commands, in Space space, ref int clipsPaid)
    {
        // One pixel more than for a command, so that no rounding makes one of them visible
        var bounds = space.Matrix.TransformBounds(block.Bounds).Inflate(PictureContent.RoomOfGlyphs + Room + 1);
        if (block.HasPlace && !IsNear(bounds, space.Visible))
        {
            return TryPayHidden(content, commands, block.ClipCount, space, ref clipsPaid);
        }
        if (!_isEstimate || block.IsWalked || !space.Visible.Contains(bounds) || !TryPay(block.Work.Transform(space.Matrix).Total))
        {
            return false;
        }
        clipsPaid = Math.Max(clipsPaid, block.ClipCount);
        return true;
    }

    // Commands that nobody sees. Their clips can still be visible.
    private bool TryPayHidden(in PictureContent content, ReadOnlySpan<PictureCommand> commands, int clipCount, in Space space, ref int clipsPaid)
    {
        if (clipCount <= clipsPaid)
        {
            // No bit is lost if a whole number is subtracted several times, so this has the same result as one command after the other
            return TryPay(commands.Length * WorkPrices.HiddenCommand);
        }
        var before = (_left, clipsPaid);
        foreach (ref readonly var command in commands)
        {
            if ((command.Clip > clipsPaid && !TryPayClips(content, command.Clip, space, ref clipsPaid)) || !TryPay(WorkPrices.HiddenCommand))
            {
                (_left, clipsPaid) = before; // Then the walk finds the one that does not fit
                return false;
            }
        }
        return true;
    }

    // The first command that uses a clip pays for it, and for all before it.
    private bool TryPayClips(in PictureContent content, int count, in Space space, ref int paid)
    {
        while (paid < count)
        {
            if (paid % WorkBlocks.Length == 0)
            {
                Cancellation?.Check();
            }
            ref readonly var clip = ref content.Clips[paid];
            if (!TryPayClip(content, clip, space))
            {
                return false;
            }
            paid++;
        }
        return true;
    }

    // Everything pays before anybody looks at it: first its paths, and then their edges.
    private bool TryPayClip(in PictureContent content, in PictureClip clip, in Space space)
    {
        if (clip.Bounds.IsEmpty)
        {
            return TryPay(WorkPrices.HiddenCommand);
        }

        // What hides its inside has no end, but it has no effect if the inside cannot be seen. For the others, the bounds are the part in the clips around it. A renderer
        // turns the shape without them, and then it can be where this part is not.
        var isWhole = clip.Kind == PictureClipKind.Outside || (clip.Kind == PictureClipKind.Inside && !space.Matrix.IsAxisAligned);
        var place = isWhole && clip.ShapeKind != PictureCommandKind.Paths
            ? content.GetTransform(clip.Transform).TransformBounds(clip.ShapeKind == PictureCommandKind.Path ? ((GeometryPath)content.Objects[clip.Shape]).Bounds : content.GetRect(clip.Shape))
            : clip.Bounds;
        var seen = place.IsFinite ? RectF64.Intersect(space.Matrix.TransformBounds(place).Inflate(Room), space.Visible) : space.Visible;
        if (seen.IsEmpty)
        {
            return TryPay(WorkPrices.HiddenCommand);
        }
        var (isPath, count) = (clip.ShapeKind is PictureCommandKind.Path or PictureCommandKind.Paths, clip.ShapeKind == PictureCommandKind.Paths ? content.GetPathCount(clip) : 1);
        var paths = count * WorkPrices.Command;
        if (!TryPay(paths))
        {
            return false;
        }
        var work = CommandWork.GetClip(content, clip).Transform(space.Matrix);
        if (!TryPay(work.Things - paths))
        {
            return false;
        }
        var rest = work.Lengths + work.Areas;
        if (rest <= _small)
        {
            return TryPay(rest);
        }
        if (!isPath)
        {
            // No shape without a dent has a longer outline in a rectangle than the rectangle
            return TryPay(GetSmaller(rest, (seen.Width + seen.Height) * (clip.HasEdges ? 2 * WorkPrices.EdgePixel : WorkPrices.SidePixel)));
        }

        // The bounds have been cut by the clips around it, but not its path
        var sum = 0.0;
        for (var i = 0; i < count; i++)
        {
            var (path, _, transform) = clip.ShapeKind == PictureCommandKind.Paths
                ? content.GetPath(clip.Shape, i)
                : (content.GetPath(clip.ShapeKind, clip.Shape), clip.FillRule, content.GetTransform(clip.Transform));
            var matrix = transform * space.Matrix;
            sum += GetVisibleLength(path.Object!, path.Object!.GetSize(), matrix, Work.GetScale(matrix), space.Visible).Pixels * WorkPrices.EdgePixel;
        }
        return TryPay(GetSmaller(rest, sum));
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
        return TryPayCommand(content, command, matrix, clipShapes, space, seen, isComplete) && (!command.HasSource || TryPayImage(content, command, matrix));
    }

    // What a command costs without other pictures in it and without the pixels of an image. It pays for the look at its edges or glyphs first, so also if the rest
    // does not fit: a picture around this one then pays for the look too.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryPayCommand(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, int clipShapes, in Space space, RectF64 seen, bool isComplete)
    {
        if (command.Stroke != 0 && content.GetStroke(command.Stroke).Dashes.Length is > CommandWork.MaxFreeDashes and var length && !TryPay(length * WorkPrices.DashLength))
        {
            return false;
        }
        var look = CommandWork.GetLook(content, command);
        if (look > 0)
        {
            Cancellation?.Check(); // A path or a run can have millions of points
        }
        if (look > 0 && (!TryPay(look) || (command.Kind == PictureCommandKind.Glyphs && !GlyphWork.TryRead(Unsafe.As<GlyphRun>(content.Objects[command.Shape]), matrix, _left))))
        {
            return false;
        }
        var work = CommandWork.Get(content, command, clipShapes, out var pixel);
        var price = CommandWork.MoveToContent(content, command, work, pixel).Transform(space.Matrix).Total;
        if (price > _small && !(isComplete && double.IsFinite(price)))
        {
            price = GetSmaller(price, GetVisiblePrice(content, command, matrix, space.Target, seen, pixel));
        }
        if (!TryPay(price - look))
        {
            return false;
        }
        if (_hasBackdrops)
        {
            // The picture of a backdrop is there, whatever its filter has cost
            if (command.Kind == PictureCommandKind.Glyphs)
            {
                PaintGlyphs(Unsafe.As<GlyphRun>(content.Objects[command.Shape]), matrix, seen, isComplete, price);
                return true;
            }
            Paint(seen, command.Kind is PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer ? WorkPrices.GetShapePixel(command.Kind) : pixel, price);
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private double GetVisiblePrice(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix, RectF64 target, RectF64 seen, double pixel)
    {
        var things = WorkPrices.Command + (command.HasSource && !command.IsImage ? WorkPrices.GetPaint(content.GetSource(command)) : 0);
        var area = WorkPrices.GetArea(seen, pixel).Total;
        switch (command.Kind)
        {
            case PictureCommandKind.Glyphs:
                return things + GetPriceOfGlyphs((GlyphRun)content.Objects[command.Shape], matrix, seen, pixel);
            case PictureCommandKind.Path:
                var path = (GeometryPath)content.Objects[command.Shape];
                return things + GetPriceOfOutline(content, command, path, path.GetSize(), matrix, seen, pixel);
            case PictureCommandKind.Backdrop or PictureCommandKind.BackdropOfLayer:
                var reach = content.GetReachOfBackdrop(command, matrix, blurQuality: null);
                var read = RectF64.Intersect(seen.Inflate(new InsetsF64(reach.Width, reach.Height)), target);
                return things + WorkPrices.Group + WorkPrices.GetFilterSteps(content, content.GetBackdrop(command.Shape)) + WorkPrices.GetArea(read, pixel).Total;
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
        (double Pixels, double Length, double Pieces) visible;
        if (path is not null)
        {
            visible = GetVisibleLength(path, size, matrix, scale, window);
        }
        else
        {
            // Nothing in a rectangle is longer than its sides, if it has no dent. In the other space, it can be longer by the smallest scale.
            var aroundWindow = 2 * (window.Width + window.Height);
            visible = (Math.Min(size.Length * scale, aroundWindow), Math.Min(size.Length, aroundWindow * scale / Math.Abs(matrix.Determinant)), size.EdgeCount);
        }
        return command.Stroke == 0
            ? pixel + size.EdgeCount * WorkPrices.Edge + visible.Pixels * WorkPrices.EdgePixel + (around + seen.Width * seen.Height) * pixel
            : WorkPrices.GetVisibleStroke(size, content.GetStroke(command.Stroke), scale, visible, seen, pixel);
    }

    // The lines of a path that can be seen, whose edges somebody has paid for. For many short ones, the edges cost more than the pixels, so they need no second look.
    private (double Pixels, double Length, double Pieces) GetVisibleLength(GeometryPath path, in PathSize size, in Matrix3x2F64 matrix, double scale, RectF64 window)
    {
        const double shortEdge = 4;
        var length = size.Length * scale;
        return length <= size.EdgeCount * shortEdge || length * WorkPrices.EdgePixel <= _small || !window.IsFinite
            ? (length, size.Length, size.ContourCount)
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
        return (run.Count - count) * WorkPrices.HiddenGlyph + count * glyph + (GlyphWork.TryGetRead(run, out var more) ? more.Transform(matrix).Total : 0);
    }

    // Gets the page of a plane with perspective, which is as large in both renderers, and what it costs to draw it and to show it. It is 0 if nobody can see it.
    private (Space Page, double Price) GetPage(in PictureLayer layer, double? scale, in Matrix4x4F64 matrix, in Space around)
    {
        Span<PointF64> corners = stackalloc PointF64[PlaneMath.MaxClippedVertices];
        var target = RectF64.Intersect(around.Target, new(-1e9, -1e9, 1e9, 1e9));
        if (!PlaneMath.TryPlanPage(layer.Bounds, layer.ClipReach, matrix, scale, target, PlaneMath.DefaultMaxSide, PlaneMath.MaxPagePixels, corners, out var count, out var plan)
            || PlaneMath.ComputePolygonBounds(corners[..count]) is var bounds && !IsNear(bounds, around.Visible))
        {
            return default;
        }
        var seen = RectF64.Intersect(bounds, around.Visible);
        var all = new RectF64(0, 0, plan.PageWidth, plan.PageHeight);
        return (new(plan.ContentToPage, all, all), GetPriceOfPage((double)plan.PageWidth * plan.PageHeight, seen));
    }

    // The same for a plane of a space without perspective. Its page has the pixels of the target, and starts at a multiple of 16 of them.
    private (Space Page, double Price) GetFlatPage(RectF64 bounds, in Matrix3x2F64 matrix, in Space around)
    {
        if (!IsNear(bounds, around.Visible))
        {
            return default;
        }
        var seen = RectF64.Intersect(bounds, around.Visible);
        return (around with { Matrix = matrix, Visible = seen.IsEmpty ? around.Visible : seen.Inflate(RestOfCell) }, GetPriceOfPage(Math.Min((seen.Width + 16) * (seen.Height + 16), PlaneMath.MaxPagePixels), seen));
    }

    private double GetPriceOfPage(double pixels, RectF64 seen)
    {
        if (_hasBackdrops)
        {
            Paint(seen, WorkPrices.ShownPlanePixel, double.PositiveInfinity);
        }
        return WorkPrices.GetPage(pixels, seen);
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

    // An image is read once in a frame, whatever draws it. With another limit for its headroom, its colors are found again.
    private bool TryPayImage(in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix)
    {
        if (FrameSlots.GetImage(content, command) is not { } source || _slots!.GetDrawn(source, needsAllPixels: false) is not { } image)
        {
            return true; // A gradient, or a slot that shows nothing
        }
        var pattern = command.IsImage ? null : (ImagePattern)content.GetSource(command);
        if (pattern is not null && WorkPrices.GetPart(pattern) is > 0 and var priceOfPart && _patterns.Add((pattern, _payer)) && !TryPay(priceOfPart))
        {
            _patterns.Remove((pattern, _payer));
            return false;
        }
        var price = WorkPrices.GetImage(image);
        var key = (image.Id, WorkPrices.GetHeadroom(content, command, image), _payer);
        if (WorkPrices.GetPixelCount(image.Size) > WorkPrices.MaxPixelsOfWholeImage && image is not (PictureImage or WritableBitmap))
        {
            // The part is in the space of the slot, which can have another size
            var all = new RectF64(PointF64.Zero, source.Size);
            var part = pattern?.Part ?? (command.Kind == PictureCommandKind.Image ? content.GetImageRects(command.Shape).Source : all);
            var (scaleX, scaleY) = ((double)image.Size.Width / source.Size.Width, (double)image.Size.Height / source.Size.Height);
            if (!TryPay(Math.Min(price, WorkPrices.GetPlace(image) + WorkPrices.GetPartOfImage(part.Width * scaleX, part.Height * scaleY, WorkPrices.GetPixelOf(image)))))
            {
                return false;
            }
            var isSmaller = command.Kind != PictureCommandKind.Image || IsSmaller(part, content.GetImageRects(command.Shape).Destination, scaleX, scaleY, matrix);
            if (WorkPrices.GetWhole(image, isSmaller) is not (> 0 and var whole) || !_images.Add(key) || TryPay(whole))
            {
                return true;
            }
            _images.Remove(key);
            return false;
        }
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

    // Whether a part of an image is drawn with fewer pixels than it has, in any direction
    private static bool IsSmaller(RectF64 part, RectF64 place, double scaleX, double scaleY, in Matrix3x2F64 matrix)
    {
        const double almostOne = 0.99;
        var smallest = Math.Abs(matrix.Determinant) / Work.GetScale(matrix) * Math.Min(place.Width / (part.Width * scaleX), place.Height / (part.Height * scaleY));
        return !(smallest >= almostOne);
    }

    // An image is drawn as a whole, before the frame.
    private bool TryPayPicture(PictureImage image)
    {
        var (matrix, all) = (image.GetMatrix(image.PixelSize), new RectF64(0, 0, image.PixelSize.Width, image.PixelSize.Height));
        if (!TryPay(PictureWork.GetLook(image.Picture, Cancellation)))
        {
            return false;
        }
        if (TryPay(GetWork(image.Picture).Total.Transform(matrix).Total))
        {
            return true;
        }
        PictureLayers? overlay = null;
        return WalkAlone(image.Picture.Content, -1, new(matrix, all, all), Modes.Pays, ref overlay).Reason != Reasons.Limit;
    }
}
