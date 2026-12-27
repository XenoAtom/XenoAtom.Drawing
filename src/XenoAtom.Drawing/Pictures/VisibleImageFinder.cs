// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing;

/// <summary>Finds the images that a frame can show: all of them, or only those whose pixels can change or are not there yet, which have <see cref="ImageSource.IsLive"/>.</summary>
/// <remarks>
/// It uses the bounds of clips and shapes, so it can also find an image that lies just beside the pixels that are visible, but it never misses one. It has no
/// state and allocates nothing, so a visitor can begin another search. <see cref="LiveImageFinder"/> finds the live images that nobody can see too.
/// </remarks>
internal static class VisibleImageFinder
{
    /// <summary>How many commands a frame looks at, at most. Pictures can draw each other, so a small picture can have a huge number of them.</summary>
    public const int MaxVisits = 1 << 20;

    // As in BackdropArea: a thread can have too little stack.
    private const int MaxDepth = 128;

    /// <summary>Gives the images to a visitor, in the order in which they are drawn. The same one can come several times.</summary>
    /// <param name="content">What is drawn. What it draws of a picture image is this image, and not the ones in it.</param>
    /// <param name="matrix">Moves it to pixels.</param>
    /// <param name="visible">The pixels that can be seen.</param>
    /// <param name="visitor">What gets the images.</param>
    /// <param name="findsAll">Whether to find all images, or only the live ones.</param>
    /// <param name="visitsLeft">How many commands it may still look at, which begins with <see cref="MaxVisits"/>.</param>
    /// <returns><c>false</c> if this takes too long, or if the thread has too little stack. Then the visitor did not get all of them.</returns>
    public static bool TryFind(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, IVisibleImageVisitor visitor, bool findsAll, ref int visitsLeft)
        => TryFind(content, matrix, visible, visitor, findsAll, 0, ref visitsLeft);

    private static bool TryFind(in PictureContent content, in Matrix3x2F64 matrix, RectF64 visible, IVisibleImageVisitor visitor, bool findsAll, int depth, ref int visitsLeft)
    {
        if (!(findsAll ? content.HasImages : content.HasLiveImages) || visible.IsEmpty)
        {
            return true;
        }
        if (depth == MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return false;
        }
        foreach (ref readonly var command in content.Commands)
        {
            if (--visitsLeft < 0)
            {
                return false;
            }
            if (content.GetGraphWithPictures(command) is { } graph && !TryFindInFilter(content, command, graph, matrix, visible, visitor, findsAll, depth, ref visitsLeft))
            {
                return false;
            }
            if (command.Kind is PictureCommandKind.Picture or PictureCommandKind.Layer)
            {
                var transform = content.GetTransform(command.Transform) * matrix;
                var inner = content.GetVisible(command, matrix, visible);
                var isComplete = command.Kind == PictureCommandKind.Picture
                    ? TryFind(((Picture)content.Objects[command.Shape]).Content, transform, inner, visitor, findsAll, depth + 1, ref visitsLeft)
                    : TryFind(content.GetContent(content.GetLayer(command)), transform, GetVisibleInLayer(content, content.GetLayer(command), transform, inner), visitor, findsAll, depth + 1, ref visitsLeft);
                if (!isComplete)
                {
                    return false;
                }
            }
            else if (command.HasSource && FrameSlots.GetImage(content, command) is { } image && (findsAll || image.IsLive)
                && !RectF64.Intersect(content.GetBoundsInPixels(command, matrix), content.GetVisible(command, matrix, visible)).IsEmpty)
            {
                visitor.Visit(image, content, command, matrix);
            }
        }
        return true;
    }

    // The pictures that the steps of a filter draw are in the space of its layer.
    private static bool TryFindInFilter(
        in PictureContent content, in PictureCommand command, FilterGraph graph, in Matrix3x2F64 matrix, RectF64 visible, IVisibleImageVisitor visitor, bool findsAll, int depth, ref int visitsLeft)
    {
        var (transform, seen) = (content.GetTransform(command.Transform) * matrix, content.GetVisible(command, matrix, visible));
        if (command.Kind == PictureCommandKind.Layer)
        {
            seen = GetVisibleInLayer(content, content.GetLayer(command), transform, seen);
        }
        else
        {
            // A backdrop in one of the pictures can read all that is in the area of this one.
            var area = content.GetBoundsInPixels(command, matrix);
            seen = Inflate(FilterPlan.NeedsAll(graph, PictureEffects.None) ? area : RectF64.Intersect(seen, area), content.GetReachOfBackdrop(command, transform));
        }
        foreach (var picture in graph.Pictures)
        {
            if (!TryFind(picture.Content, transform, seen, visitor, findsAll, depth + 1, ref visitsLeft))
            {
                return false;
            }
        }
        return true;
    }

    // The filter of a layer brings the colors of what is beside the visible pixels into them. A region in it does not end what a backdrop reads.
    private static RectF64 GetVisibleInLayer(in PictureContent content, in PictureLayer layer, in Matrix3x2F64 transform, RectF64 visible)
    {
        var style = layer.Style;
        var needsAll = style.Filter.HasGraph && FilterPlan.NeedsAll(content.GetFilterGraph(style.Filter, out _), style.Effects);
        return Inflate(needsAll ? visible : RectF64.Intersect(visible, content.GetBoundsInPixels(layer, transform).Inflate(1)), content.GetReach(layer, transform));
    }

    private static RectF64 Inflate(RectF64 pixels, SizeF64 reach)
        => pixels.IsEmpty ? default : new(pixels.Left - reach.Width, pixels.Top - reach.Height, pixels.Right + reach.Width, pixels.Bottom + reach.Height);
}

/// <summary>Gets the images that <see cref="VisibleImageFinder"/> finds.</summary>
internal interface IVisibleImageVisitor
{
    /// <summary>Does something with an image that can be visible.</summary>
    /// <param name="image">The image. It can be a slot.</param>
    /// <param name="content">The picture or the layer that draws it.</param>
    /// <param name="command">The command that draws it, as an image or in a pattern.</param>
    /// <param name="matrix">Moves the picture to pixels. The command can have a matrix of its own before it.</param>
    void Visit(ImageSource image, in PictureContent content, in PictureCommand command, in Matrix3x2F64 matrix);
}
